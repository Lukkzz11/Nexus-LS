using System.Windows;
using System.Windows.Controls;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.Views;

/// <summary>Ficha de um comprovante: nome, pasta, data, valor, a que se liga e observação.</summary>
public sealed class ComprovanteFichaWindow : Window
{
    private readonly ComprovanteService _servico;
    private readonly Comprovante _c;
    private readonly TextBox _nome = new() { MinHeight = 34 }, _valor = new() { MinHeight = 34 }, _ligadoTexto = new() { MinHeight = 34 }, _obs = new() { MinHeight = 64, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true };
    private readonly ComboBox _pasta = new() { MinHeight = 34 }, _ligadoTipo = new() { MinHeight = 34 };
    private readonly DatePicker _data = new() { MinHeight = 34 };
    private readonly TextBlock _erro = new() { Foreground = System.Windows.Media.Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    public bool Alterou { get; private set; }

    public ComprovanteFichaWindow(ComprovanteService servico, Comprovante comprovante, IReadOnlyList<string> pastas, Func<Task> abrir)
    {
        _servico = servico; _c = comprovante;
        Title = "Comprovante";
        Width = 520; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        SetResourceReference(BackgroundProperty, "CorFundo");
        SetResourceReference(ForegroundProperty, "CorTexto");

        _nome.Text = comprovante.Nome;
        foreach (var p in pastas) _pasta.Items.Add(p);
        if (!_pasta.Items.Contains(comprovante.Categoria)) _pasta.Items.Add(comprovante.Categoria);
        _pasta.SelectedItem = comprovante.Categoria;
        _data.SelectedDate = comprovante.Data;
        _valor.Text = comprovante.ValorCentavos is { } v ? Dinheiro.FormatarParaEdicao(v) : "";
        _ligadoTipo.Items.Add("(nada)");
        foreach (var l in ComprovanteService.Ligacoes) _ligadoTipo.Items.Add(l);
        _ligadoTipo.SelectedItem = comprovante.LigadoTipo is { Length: > 0 } t && _ligadoTipo.Items.Contains(t) ? t : "(nada)";
        _ligadoTexto.Text = comprovante.LigadoTexto ?? "";
        _obs.Text = comprovante.Observacao ?? "";

        StackPanel Campo(string rotulo, UIElement controle)
        {
            var r = new TextBlock { Text = rotulo, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 4), Opacity = 0.75 };
            return new StackPanel { Children = { r, controle } };
        }
        var linha = new Grid();
        linha.ColumnDefinitions.Add(new ColumnDefinition()); linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) }); linha.ColumnDefinitions.Add(new ColumnDefinition());
        var cData = Campo("Data", _data); var cValor = Campo("Valor (opcional)", _valor); Grid.SetColumn(cValor, 2);
        linha.Children.Add(cData); linha.Children.Add(cValor);
        var ligar = new Grid();
        ligar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) }); ligar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) }); ligar.ColumnDefinitions.Add(new ColumnDefinition());
        var cTipo = Campo("Ligar a", _ligadoTipo); var cTexto = Campo("Qual? (ex.: Compra 142, Rogério)", _ligadoTexto); Grid.SetColumn(cTexto, 2);
        ligar.Children.Add(cTipo); ligar.Children.Add(cTexto);

        var abrirBtn = new Button { Content = $"Abrir {comprovante.Extensao}", Padding = new Thickness(14, 7, 14, 7) };
        abrirBtn.SetResourceReference(StyleProperty, "BotaoSecundario");
        abrirBtn.Click += async (_, _) => await abrir();
        var cancelar = new Button { Content = "Fechar", IsCancel = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(8, 0, 0, 0) };
        cancelar.SetResourceReference(StyleProperty, "BotaoSecundario");
        var salvar = new Button { Content = "Salvar", IsDefault = true, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(8, 0, 0, 0) };
        salvar.SetResourceReference(StyleProperty, "BotaoPrimario");
        salvar.Click += async (_, _) => await SalvarAsync();
        var rodape = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
        var dir = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancelar, salvar } };
        DockPanel.SetDock(dir, Dock.Right);
        rodape.Children.Add(dir); rodape.Children.Add(abrirBtn);

        Content = new StackPanel
        {
            Margin = new Thickness(26, 22, 26, 20),
            Children =
            {
                new TextBlock { Text = $"{comprovante.ArquivoNome} · {comprovante.Tamanho / 1024} KB", Opacity = 0.65, FontSize = 12.5 },
                Campo("Nome", _nome), Campo("Pasta", _pasta), linha, ligar, Campo("Observação", _obs), _erro, rodape
            }
        };
    }

    private async Task SalvarAsync()
    {
        try
        {
            long? valor = null;
            if (!string.IsNullOrWhiteSpace(_valor.Text))
            {
                if (!Dinheiro.TentarConverter(_valor.Text, out var c)) throw new RegraDeNegocioException("O valor não parece um valor. Exemplo: 189,90");
                valor = c;
            }
            var tipo = _ligadoTipo.SelectedItem as string;
            await _servico.AtualizarAsync(_c.Id, _nome.Text, _pasta.SelectedItem as string ?? "Outros", _data.SelectedDate ?? DateTime.Today, valor,
                tipo is null or "(nada)" ? null : tipo, _ligadoTexto.Text, _obs.Text);
            Alterou = true;
            DialogResult = true;
        }
        catch (RegraDeNegocioException ex) { _erro.Text = ex.Message; }
    }
}
