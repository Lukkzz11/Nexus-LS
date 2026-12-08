using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NexusLS.App.Aparencia;
using NexusLS.Core.Metas;
using NexusLS.Core.Services;

namespace NexusLS.App.Views;

/// <summary>
/// Resumo do dia (8.4): ao fechar o caixa, quatro telas curtas uma depois da outra (como "stories"). Clicar avança,
/// Esc fecha; sozinho avança a cada 4 s. Mostra o total contando, o campeão, a hora de pico e a comparação com a
/// semana passada.
/// </summary>
public sealed class ResumoDoDiaWindow : Window
{
    public static readonly TimeSpan TempoPorTela = TimeSpan.FromSeconds(4);

    private static readonly Color Fundo = Color.FromRgb(0x0F, 0x27, 0x47);
    private readonly ResumoDoDia _r;
    private readonly IReadOnlyList<string> _telas;
    private readonly Grid _palco = new();
    private readonly StackPanel _barras = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 16, 18, 0), VerticalAlignment = VerticalAlignment.Top };
    private readonly List<ProgressBar> _progresso = new();
    private readonly DispatcherTimer _tempo = new() { Interval = TempoPorTela };
    private readonly Func<int, Task<ImageSource?>>? _foto;
    private int _atual = -1;

    public int TelaAtual => _atual;
    public int TotalDeTelas => _telas.Count;

    public ResumoDoDiaWindow(ResumoDoDia resumo, Func<int, Task<ImageSource?>>? foto = null)
    {
        _r = resumo;
        _telas = resumo.Telas();
        _foto = foto;
        Title = "Resumo do dia";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Width = 380;
        Height = 620;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var cartao = new Border { CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(Fundo), ClipToBounds = true, Margin = new Thickness(18),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 36, ShadowDepth = 10, Direction = 270, Opacity = 0.45 } };
        var raiz = new Grid();
        raiz.Children.Add(_palco);
        for (var i = 0; i < _telas.Count; i++)
        {
            var p = new ProgressBar { Minimum = 0, Maximum = 1, Height = 3, Width = (380 - 36 - 36 - 4.0 * (_telas.Count - 1)) / _telas.Count, Margin = new Thickness(0, 0, i < _telas.Count - 1 ? 4 : 0, 0),
                Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), BorderThickness = new Thickness(0) };
            _progresso.Add(p);
            _barras.Children.Add(p);
        }
        raiz.Children.Add(_barras);
        raiz.Children.Add(new TextBlock { Text = _r.Dia.ToString("dddd, d 'de' MMMM", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")), Foreground = new SolidColorBrush(Color.FromArgb(0xD9, 255, 255, 255)),
            FontSize = 12, Margin = new Thickness(18, 28, 18, 0), VerticalAlignment = VerticalAlignment.Top });
        cartao.Child = raiz;
        Content = cartao;

        MouseLeftButtonUp += (_, _) => Avancar();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Close(); }
            else if (e.Key is Key.Right or Key.Enter or Key.Space) { e.Handled = true; Avancar(); }
            else if (e.Key == Key.P) { e.Handled = true; SalvarPdf(); }
        };
        _tempo.Tick += (_, _) => Avancar();
        Loaded += (_, _) => { Focus(); Mostrar(0); };
        Closed += (_, _) => _tempo.Stop();
    }

    /// <summary>Vai para a tela seguinte; depois da última, fecha.</summary>
    public void Avancar()
    {
        if (_atual + 1 >= _telas.Count) { Close(); return; }
        Mostrar(_atual + 1);
    }

    private void Mostrar(int i)
    {
        _atual = i;
        _tempo.Stop();
        _tempo.Start();
        for (var k = 0; k < _progresso.Count; k++)
        {
            _progresso[k].BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
            _progresso[k].Value = k < i ? 1 : 0;
        }
        if (GerenciadorDeDesempenho.AnimacoesAtivas)
            _progresso[i].BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, new DoubleAnimation(0, 1, TempoPorTela));
        else _progresso[i].Value = 1;

        var tela = Montar(_telas[i]);
        _palco.Children.Clear();
        _palco.Children.Add(tela);
        if (GerenciadorDeDesempenho.AnimacoesAtivas)
        {
            tela.Opacity = 0;
            tela.RenderTransformOrigin = new Point(0.5, 0.5);
            var escala = new ScaleTransform(0.97, 0.97);
            tela.RenderTransform = escala;
            tela.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(350)));
            var a = new DoubleAnimation(0.97, 1, TimeSpan.FromMilliseconds(450)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            escala.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            escala.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
    }

    private static TextBlock T(string texto, double tamanho, bool negrito = false, double opacidade = 1, Brush? cor = null) => new()
    {
        Text = texto, FontSize = tamanho, FontWeight = negrito ? FontWeights.Bold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap,
        Foreground = cor ?? new SolidColorBrush(Colors.White), Opacity = opacidade, Margin = new Thickness(0, 4, 0, 0),
    };

    private FrameworkElement Montar(string qual)
    {
        var pilha = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(26, 56, 26, 26) };
        switch (qual)
        {
            case "total":
                pilha.Children.Add(T("Hoje você vendeu", 15, opacidade: 0.8));
                var valor = T(Dinheiro.Formatar(_r.TotalCentavos), 46, true);
                pilha.Children.Add(valor);
                pilha.Children.Add(T($"{_r.Vendas} {(_r.Vendas == 1 ? "venda" : "vendas")} · tíquete médio {Dinheiro.Formatar(_r.TicketMedioCentavos)}", 14, opacidade: 0.85));
                // O total conta de zero até o valor.
                if (GerenciadorDeDesempenho.AnimacoesAtivas && _r.TotalCentavos > 0 &&
                    Painel.Quadros(valor.Text, Dinheiro.Formatar(0), TimeSpan.FromMilliseconds(900)) is { } contagem)
                    valor.BeginAnimation(TextBlock.TextProperty, contagem);
                break;
            case "campeao":
                pilha.Children.Add(T("O campeão do dia", 15, opacidade: 0.8));
                var foto = new Image { Height = 150, Width = 150, Stretch = Stretch.UniformToFill, Margin = new Thickness(0, 14, 0, 6), HorizontalAlignment = HorizontalAlignment.Left };
                var moldura = new Border { CornerRadius = new CornerRadius(14), ClipToBounds = true, Width = 150, Height = 150, HorizontalAlignment = HorizontalAlignment.Left,
                    Background = new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255)), Child = foto, Margin = new Thickness(0, 14, 0, 6) };
                foto.Margin = new Thickness(0);
                pilha.Children.Add(moldura);
                if (_foto is not null && _r.CampeaoProdutoId is int id) _ = CarregarFotoAsync(foto, id);
                pilha.Children.Add(T(_r.CampeaoNome ?? "", 24, true));
                pilha.Children.Add(T($"{_r.CampeaoQuantidade} {(_r.CampeaoQuantidade == 1 ? "unidade" : "unidades")} · {Dinheiro.Formatar(_r.CampeaoCentavos)}", 14, opacidade: 0.85));
                break;
            case "pico":
                pilha.Children.Add(T("A loja encheu às", 15, opacidade: 0.8));
                pilha.Children.Add(T($"{_r.HoraDePico}h", 54, true));
                pilha.Children.Add(MontarHoras());
                break;
            default:
                pilha.Children.Add(T("Comparado com a semana passada", 15, opacidade: 0.8));
                if (_r.VariacaoPercentual is int v)
                {
                    pilha.Children.Add(T($"{(v >= 0 ? "↑" : "↓")} {Math.Abs(v)}%", 54, true, cor: new SolidColorBrush(v >= 0 ? Color.FromRgb(0x4A, 0xDE, 0x80) : Color.FromRgb(0xF8, 0x71, 0x71))));
                    pilha.Children.Add(T($"{Dinheiro.Formatar(_r.TotalCentavos)} contra {Dinheiro.Formatar(_r.TotalSemanaPassadaCentavos)}", 14, opacidade: 0.85));
                }
                if (_r.TemMeta)
                    pilha.Children.Add(T(_r.MetaBatida ? "✓ Meta do dia batida" : "Meta do dia não batida", 15, true, cor: new SolidColorBrush(_r.MetaBatida ? Color.FromRgb(0x4A, 0xDE, 0x80) : Color.FromArgb(0xCC, 255, 255, 255))));
                break;
        }
        return pilha;
    }

    private async Task CarregarFotoAsync(Image alvo, int produtoId)
    {
        try { alvo.Source = await _foto!(produtoId); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha("foto do campeão do dia", ex); }
    }

    private FrameworkElement MontarHoras()
    {
        var grade = new Grid { Height = 90, Margin = new Thickness(0, 14, 0, 0) };
        var maior = Math.Max(1, _r.PorHora.Max());
        for (var h = 8; h <= 20; h++) grade.ColumnDefinitions.Add(new ColumnDefinition());
        for (var h = 8; h <= 20; h++)
        {
            var alt = 6 + 80.0 * _r.PorHora[h] / maior;
            var barra = new Border { Height = alt, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(1.5, 0, 1.5, 0), CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(h == _r.HoraDePico ? Colors.White : Color.FromArgb(0x59, 255, 255, 255)) };
            Grid.SetColumn(barra, h - 8);
            grade.Children.Add(barra);
        }
        return grade;
    }

    /// <summary>Tecla P: guarda o resumo em uma folha de PDF.</summary>
    private async void SalvarPdf()
    {
        try
        {
            _tempo.Stop();
            var dialogo = new Microsoft.Win32.SaveFileDialog { FileName = NexusLS.Core.Pdf.DocumentosPdf.NomeResumoDoDia(_r.Dia), DefaultExt = ".pdf", Filter = "Documento PDF|*.pdf" };
            if (dialogo.ShowDialog(this) != true) return;
            var loja = await App.Servicos.Configuracao.ObterAsync();
            var bytes = NexusLS.Core.Pdf.PdfsDoNexus.Padrao is { } pdfs ? await pdfs.ResumoDoDiaAsync(_r.Dia, loja) : NexusLS.Core.Pdf.DocumentosPdf.ResumoDoDiaPdf(_r, loja);
            await System.IO.File.WriteAllBytesAsync(dialogo.FileName, bytes);
            NexusLS.Core.Pdf.DocumentosPdf.Registrar(System.IO.Path.GetFileName(dialogo.FileName), bytes);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Falha("resumo do dia em PDF", ex);
        }
    }

    /// <summary>Abre o resumo por cima da janela dona (para ao fechar o caixa).</summary>
    public static void Abrir(Window? dono, ResumoDoDia resumo, Func<int, Task<ImageSource?>>? foto = null)
    {
        if (resumo.Telas().Count == 0) return;
        var janela = new ResumoDoDiaWindow(resumo, foto);
        if (dono is { IsLoaded: true }) janela.Owner = dono; else janela.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        janela.ShowDialog();
    }
}
