using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.Views;

/// <summary>
/// A lista de peças com defeito, vista pelo Estoque: o que está separado, o que o defeito é e o destino de cada peça
/// (consertada volta ao estoque, foi ao fornecedor ou descartada). Também separa uma peça do estoque que está com defeito.
/// </summary>
public sealed class DefeitosEstoqueWindow : Window
{
    private sealed record Linha(PecaDefeito Peca)
    {
        public string Codigo => TrocaService.CodigoDeDefeito(Peca.Id);
        public string Data => Peca.CriadoEm.ToString("dd/MM/yyyy");
        public string Produto => Peca.NomeProduto;
        public string Tamanho => Peca.Tamanho == Tamanhos.SemTamanho ? "—" : Peca.Tamanho;
        public int Quantidade => Peca.Quantidade;
        public string Defeito => Peca.Defeito;
        public string Origem => Peca.VendaId > 0 ? $"Troca (venda {Peca.VendaId})" : "Estoque";
        public string Situacao => TrocaService.Nome(Peca.Situacao);
        public bool Aguardando => Peca.Situacao == SituacaoDefeito.Aguardando;
    }

    private readonly TrocaService _trocas;
    private readonly ProdutoService _produtos;
    private readonly Produto? _produto;
    private readonly DataGrid _grade = new()
    {
        AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single, CanUserAddRows = false,
        HeadersVisibility = DataGridHeadersVisibility.Column, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, RowHeight = 34, BorderThickness = new Thickness(0)
    };
    private readonly CheckBox _soAguardando = new() { Content = "Só as que esperam destino", IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _resumo = new() { Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _aviso = new() { Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap, Opacity = .85 };
    private readonly ComboBox _tamanhos = new() { MinWidth = 110, MinHeight = 32, Margin = new Thickness(0, 0, 8, 0) };
    private readonly TextBox _quantidade = new() { Width = 56, Text = "1", Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(6), ToolTip = "Quantas peças" };
    private readonly TextBox _defeito = new() { MinWidth = 260, Padding = new Thickness(6), ToolTip = "O que está com defeito (ex.: costura aberta, mancha)" };

    public DefeitosEstoqueWindow(TrocaService trocas, ProdutoService produtos, Produto? produto)
    {
        _trocas = trocas; _produtos = produtos; _produto = produto;
        Title = "Peças com defeito";
        Width = 920; Height = 640; MinWidth = 680; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        if (Application.Current.TryFindResource("CorFundo") is Brush fundo) Background = fundo;
        if (Application.Current.TryFindResource("CorTexto") is Brush texto) Foreground = texto;

        Button Botao(string rotulo, RoutedEventHandler clique, string dica, string estilo = "BotaoSecundario")
        {
            var b = new Button { Content = rotulo, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 6), ToolTip = dica };
            if (Application.Current.TryFindResource(estilo) is Style s) b.Style = s;
            b.Click += clique;
            return b;
        }

        _grade.Columns.Add(Coluna("Código", nameof(Linha.Codigo), 70));
        _grade.Columns.Add(Coluna("Data", nameof(Linha.Data), 90));
        _grade.Columns.Add(Coluna("Produto", nameof(Linha.Produto), 0, 2));
        _grade.Columns.Add(Coluna("Tam.", nameof(Linha.Tamanho), 56));
        _grade.Columns.Add(Coluna("Qtd.", nameof(Linha.Quantidade), 46));
        _grade.Columns.Add(Coluna("Defeito", nameof(Linha.Defeito), 0, 2));
        _grade.Columns.Add(Coluna("Origem", nameof(Linha.Origem), 120));
        _grade.Columns.Add(Coluna("Situação", nameof(Linha.Situacao), 170));

        var destino = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        destino.Children.Add(Botao("Consertada: volta ao estoque", async (_, _) => await ResolverAsync(SituacaoDefeito.Consertada), "A peça foi consertada e volta a ser vendida.", "BotaoPrimario"));
        destino.Children.Add(Botao("Foi ao fornecedor", async (_, _) => await ResolverAsync(SituacaoDefeito.DevolvidaAoFornecedor), "A peça foi devolvida ao fornecedor."));
        destino.Children.Add(Botao("Descartada", async (_, _) => await ResolverAsync(SituacaoDefeito.Descartada), "A peça foi jogada fora."));
        destino.Children.Add(Botao("Fechar", (_, _) => Close(), "Fecha esta caixa."));

        var raiz = new DockPanel { Margin = new Thickness(16) };
        var topo = new StackPanel();
        topo.Children.Add(_resumo);
        topo.Children.Add(_soAguardando);
        topo.Children[1].SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 0, 8));
        DockPanel.SetDock(topo, Dock.Top);

        var baixo = new StackPanel();
        baixo.Children.Add(destino);
        baixo.Children.Add(MontarRegistro(Botao));
        baixo.Children.Add(_aviso);
        DockPanel.SetDock(baixo, Dock.Bottom);

        raiz.Children.Add(topo);
        raiz.Children.Add(baixo);
        raiz.Children.Add(_grade);
        Content = raiz;

        _soAguardando.Click += async (_, _) => await CarregarAsync();
        Loaded += async (_, _) => { await CarregarTamanhosAsync(); await CarregarAsync(); };
    }

    private static DataGridTextColumn Coluna(string titulo, string campo, double largura, double estrela = 0) => new()
    {
        Header = titulo,
        Binding = new Binding(campo) { Mode = BindingMode.OneWay },
        Width = estrela > 0 ? new DataGridLength(estrela, DataGridLengthUnitType.Star) : new DataGridLength(largura)
    };

    /// <summary>A faixa "Separar do estoque": para o produto que estava escolhido na lista do Estoque.</summary>
    private UIElement MontarRegistro(Func<string, RoutedEventHandler, string, string, Button> botao)
    {
        var caixa = new Border { Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(12), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
        if (Application.Current.TryFindResource("CorBorda") is Brush borda) caixa.BorderBrush = borda;
        var pilha = new StackPanel();
        pilha.Children.Add(new TextBlock
        {
            Text = _produto is null ? "Separar uma peça do estoque: escolha antes um produto na lista do Estoque e abra esta tela de novo."
                                    : $"Separar do estoque uma peça com defeito de \"{_produto.Nome}\"",
            FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
        });
        if (_produto is not null)
        {
            var linha = new WrapPanel();
            linha.Children.Add(_tamanhos);
            linha.Children.Add(_quantidade);
            linha.Children.Add(_defeito);
            linha.Children.Add(botao("Separar com defeito", async (_, _) => await RegistrarAsync(), "Tira a peça do estoque e põe na lista de defeitos.", "BotaoSecundario"));
            _defeito.Margin = new Thickness(0, 0, 8, 6);
            pilha.Children.Add(linha);
        }
        caixa.Child = pilha;
        return caixa;
    }

    private async Task CarregarTamanhosAsync()
    {
        if (_produto is null) return;
        var grade = await _produtos.ListarTamanhosAsync(_produto.Id);
        _tamanhos.ItemsSource = grade.Select(t => t.Tamanho).ToList();
        _tamanhos.SelectedItem = grade.FirstOrDefault(t => !t.EhSemTamanho && t.Estoque > 0)?.Tamanho ?? grade.FirstOrDefault()?.Tamanho;
    }

    private async Task CarregarAsync()
    {
        var todas = await _trocas.ListarDefeitosAsync();
        var aguardando = todas.Where(p => p.Situacao == SituacaoDefeito.Aguardando).ToList();
        var lista = _soAguardando.IsChecked == true ? aguardando : todas.ToList();
        _grade.ItemsSource = lista.Select(p => new Linha(p)).ToList();
        _resumo.Text = aguardando.Count == 0
            ? "Nenhuma peça com defeito esperando destino."
            : $"{aguardando.Sum(p => p.Quantidade)} peça(s) com defeito esperando destino ({aguardando.Count} registro(s)). Escolha a peça e diga o que foi feito com ela.";
    }

    private async Task ResolverAsync(SituacaoDefeito destino)
    {
        if (_grade.SelectedItem is not Linha { Aguardando: true } linha) { _aviso.Text = "Escolha, na lista, uma peça que ainda espera destino."; return; }
        try
        {
            await _trocas.ResolverDefeitoAsync(linha.Peca.Id, destino);
            _aviso.Text = destino == SituacaoDefeito.Consertada && linha.Peca.PodeVoltarAoEstoque
                ? $"{linha.Codigo}: peça consertada, voltou ao estoque."
                : $"{linha.Codigo}: {TrocaService.Nome(destino).ToLowerInvariant()}.";
            await CarregarAsync();
            await CarregarTamanhosAsync();
        }
        catch (RegraDeNegocioException ex) { _aviso.Text = ex.Message; }
    }

    private async Task RegistrarAsync()
    {
        if (_produto is null || _tamanhos.SelectedItem is not string tamanho) { _aviso.Text = "Escolha o tamanho da peça."; return; }
        if (!int.TryParse(_quantidade.Text, out var qtd)) { _aviso.Text = "Quantidade inválida."; return; }
        try
        {
            var peca = await _trocas.RegistrarDefeitoDoEstoqueAsync(_produto.Id, tamanho, qtd, _defeito.Text);
            _aviso.Text = $"{TrocaService.CodigoDeDefeito(peca.Id)}: {qtd} peça(s) saíram do estoque e estão na lista de defeitos.";
            _defeito.Clear();
            _quantidade.Text = "1";
            await CarregarAsync();
            await CarregarTamanhosAsync();
        }
        catch (RegraDeNegocioException ex) { _aviso.Text = ex.Message; }
    }
}
