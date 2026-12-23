using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.App;

namespace NexusLS.App.Views;

/// <summary>
/// Editar as peças de uma compra (aberta pela ficha do cliente): quantidade, tamanho, preço, tirar ou incluir peça.
/// Ao salvar, o estoque, o total e a conta a prazo acompanham (regras em <see cref="VendaService.EditarItensAsync"/>).
/// </summary>
public sealed class EditarCompraWindow : Window
{
    private sealed class Linha
    {
        public int ProdutoId;
        public string Nome = "";
        public ComboBox Tamanho = new();
        public TextBox Quantidade = new();
        public TextBox Preco = new();
    }

    private readonly ContainerDeServicos _servicos;
    private readonly int _vendaId;
    private readonly List<Linha> _linhas = new();
    private readonly StackPanel _painel = new();
    private readonly TextBox _total = new() { Width = 130, FontSize = 18, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _antes = new() { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    /// <summary>O operador digitou o valor total: ele vale no lugar da soma das peças.</summary>
    private bool _totalDigitado;
    private bool _escrevendoTotal;
    private readonly TextBlock _aviso = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBox _busca = new() { Width = 180 };
    private readonly ComboBox _achados = new() { Width = 220, Margin = new Thickness(8, 0, 0, 0), DisplayMemberPath = "Nome" };
    private Venda? _venda;

    private static object R(string chave) => Application.Current.FindResource(chave);
    private static Style Estilo(string chave) => (Style)Application.Current.FindResource(chave);

    private EditarCompraWindow(ContainerDeServicos servicos, int vendaId)
    {
        _servicos = servicos;
        _vendaId = vendaId;
        Title = $"Editar compra #{vendaId}";
        Width = 760; Height = 620; MinWidth = 640; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)R("CorFundo");
        Foreground = (Brush)R("CorTexto");

        var incluir = new Button { Content = "Incluir peça", Style = Estilo("BotaoSecundario"), Margin = new Thickness(8, 0, 0, 0) };
        incluir.Click += async (_, _) => await IncluirAsync();
        var buscar = new Button { Content = "Buscar", Style = Estilo("BotaoSecundario"), Margin = new Thickness(8, 0, 0, 0) };
        buscar.Click += async (_, _) => _achados.ItemsSource = await _servicos.Produtos.BuscarAsync(_busca.Text);
        _busca.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) _achados.ItemsSource = await _servicos.Produtos.BuscarAsync(_busca.Text); };

        var salvar = new Button { Content = "Salvar alterações", Style = Estilo("BotaoPrimario"), Margin = new Thickness(0, 0, 8, 0) };
        salvar.Click += async (_, _) => await SalvarAsync();
        var cancelar = new Button { Content = "Cancelar", Style = Estilo("BotaoSecundario") };
        cancelar.Click += (_, _) => { DialogResult = false; };

        var raiz = new Grid { Margin = new Thickness(20) };
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        raiz.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        raiz.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var topo = new StackPanel();
        topo.Children.Add(new TextBlock { Text = Title, Style = Estilo("TituloTela"), Margin = new Thickness(0, 0, 0, 6) });
        topo.Children.Add(new TextBlock
        {
            Text = "Mude o que foi comprado. Ao salvar, o estoque é ajustado (peça que sobrou volta, peça a mais sai) e o total da venda é refeito.",
            TextWrapping = TextWrapping.Wrap, Foreground = (Brush)R("CorTextoSuave"), Margin = new Thickness(0, 0, 0, 10)
        });
        raiz.Children.Add(topo);

        var meio = new StackPanel();
        meio.Children.Add(new Border { Style = Estilo("Painel"), Child = _painel, Margin = new Thickness(0, 0, 0, 10) });
        var linhaIncluir = new WrapPanel { Orientation = Orientation.Horizontal };
        linhaIncluir.Children.Add(new TextBlock { Text = "Incluir peça:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        linhaIncluir.Children.Add(_busca); linhaIncluir.Children.Add(buscar); linhaIncluir.Children.Add(_achados); linhaIncluir.Children.Add(incluir);
        meio.Children.Add(linhaIncluir);
        meio.Children.Add(_aviso);
        var rolagem = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = meio };
        Grid.SetRow(rolagem, 1);
        raiz.Children.Add(rolagem);

        var rodape = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = false };
        var botoes = new StackPanel { Orientation = Orientation.Horizontal };
        botoes.Children.Add(salvar); botoes.Children.Add(cancelar);
        DockPanel.SetDock(botoes, Dock.Right);
        rodape.Children.Add(botoes);
        var rotuloTotal = new TextBlock { Text = "Valor total da compra: R$", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        System.Windows.Automation.AutomationProperties.SetName(_total, "Valor total da compra");
        _total.TextChanged += (_, _) => { if (!_escrevendoTotal) _totalDigitado = true; };
        _antes.Foreground = (Brush)R("CorTextoSuave");
        rodape.Children.Add(rotuloTotal);
        rodape.Children.Add(_total);
        rodape.Children.Add(_antes);
        Grid.SetRow(rodape, 2);
        raiz.Children.Add(rodape);
        Content = raiz;

        Loaded += async (_, _) => await CarregarAsync();
    }

    /// <summary>Abre a janela; devolve verdadeiro se a compra foi alterada.</summary>
    public static bool Abrir(Window? dono, ContainerDeServicos servicos, int vendaId)
        => new EditarCompraWindow(servicos, vendaId) { Owner = dono }.ShowDialog() == true;

    private async Task CarregarAsync()
    {
        _venda = await _servicos.Vendas.ObterAsync(_vendaId);
        if (_venda is null) { MessageBox.Show(this, "Venda não encontrada."); DialogResult = false; return; }
        foreach (var i in _venda.Itens)
            await AdicionarLinhaAsync(i.ProdutoId, i.NomeProduto, i.Tamanho, i.Quantidade, i.PrecoUnitarioCentavos);
        Redesenhar();
        // Valor já acertado à mão antes (diferente da soma das peças): mantém.
        _antes.Text = $"antes: {Dinheiro.Formatar(_venda.TotalCentavos)}";
        _escrevendoTotal = true;
        _total.Text = Dinheiro.FormatarParaEdicao(_venda.TotalCentavos);
        _escrevendoTotal = false;
    }

    private async Task AdicionarLinhaAsync(int produtoId, string nome, string tamanho, int quantidade, long preco)
    {
        var l = new Linha { ProdutoId = produtoId, Nome = nome };
        var tamanhos = (await _servicos.Produtos.ListarTamanhosAsync(produtoId)).Select(t => t.Tamanho).ToList();
        if (!tamanhos.Contains(tamanho)) tamanhos.Add(tamanho);
        l.Tamanho.ItemsSource = tamanhos; l.Tamanho.SelectedItem = tamanho; l.Tamanho.Width = 130;
        l.Quantidade.Text = quantidade.ToString(); l.Quantidade.Width = 60;
        l.Preco.Text = Dinheiro.FormatarParaEdicao(preco); l.Preco.Width = 90;
        l.Quantidade.TextChanged += (_, _) => AtualizarTotal();
        l.Preco.TextChanged += (_, _) => AtualizarTotal();
        _linhas.Add(l);
    }

    private async Task IncluirAsync()
    {
        if (_achados.SelectedItem is not Produto p) { _aviso.Text = "Busque e escolha a peça para incluir."; return; }
        await AdicionarLinhaAsync(p.Id, p.Nome, Tamanhos.SemTamanho, 1, p.PrecoVendaCentavos);
        _aviso.Text = "";
        Redesenhar();
    }

    private void Redesenhar()
    {
        _painel.Children.Clear();
        foreach (var l in _linhas.ToList())
        {
            var linha = new DockPanel { Margin = new Thickness(0, 4, 0, 4), LastChildFill = true };
            var tirar = new Button { Content = "Tirar", Style = Estilo("BotaoFantasma"), Margin = new Thickness(8, 0, 0, 0) };
            tirar.Click += (_, _) => { _linhas.Remove(l); Redesenhar(); };
            DockPanel.SetDock(tirar, Dock.Right);
            linha.Children.Add(tirar);
            foreach (var (rotulo, caixa) in new (string, FrameworkElement)[] { ("Preço", l.Preco), ("Qtd", l.Quantidade), ("Tamanho", l.Tamanho) })
            {
                var pilha = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
                pilha.Children.Add(new TextBlock { Text = rotulo, FontSize = 11, Foreground = (Brush)R("CorTextoSuave") });
                pilha.Children.Add(caixa);
                DockPanel.SetDock(pilha, Dock.Right);
                linha.Children.Add(pilha);
            }
            linha.Children.Add(new TextBlock { Text = l.Nome, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            _painel.Children.Add(linha);
        }
        AtualizarTotal();
    }

    private List<ItemEditado>? Montar()
    {
        var lista = new List<ItemEditado>();
        foreach (var l in _linhas)
        {
            if (!int.TryParse(l.Quantidade.Text.Trim(), out var q) || q <= 0) { _aviso.Text = $"Quantidade inválida em \"{l.Nome}\"."; return null; }
            if (!Dinheiro.TentarConverter(l.Preco.Text, out var preco) || preco < 0) { _aviso.Text = $"Preço inválido em \"{l.Nome}\"."; return null; }
            lista.Add(new ItemEditado(l.ProdutoId, l.Tamanho.SelectedItem as string ?? Tamanhos.SemTamanho, q, preco));
        }
        return lista;
    }

    private void AtualizarTotal()
    {
        if (_venda is null) return;
        long sub = 0;
        foreach (var l in _linhas)
            if (int.TryParse(l.Quantidade.Text.Trim(), out var q) && Dinheiro.TentarConverter(l.Preco.Text, out var p)) sub += q * p;
        var total = sub - Math.Min(_venda.DescontoCentavos, sub) + _venda.AcrescimoCentavos;
        // Mexeu numa peça: o total volta a acompanhar a soma.
        _escrevendoTotal = true;
        _total.Text = Dinheiro.FormatarParaEdicao(total);
        _escrevendoTotal = false;
        _totalDigitado = false;
    }

    private async Task SalvarAsync()
    {
        var itens = Montar();
        if (itens is null) return;
        long? final = null;
        if (_totalDigitado)
        {
            if (!Dinheiro.TentarConverter(_total.Text, out var v) || v < 0) { _aviso.Text = "Valor total inválido."; return; }
            final = v;
        }
        try
        {
            await _servicos.Vendas.EditarItensAsync(_vendaId, itens, final);
            DialogResult = true;
        }
        catch (RegraDeNegocioException ex) { _aviso.Foreground = (Brush)R("CorPerigo"); _aviso.Text = ex.Message; }
    }
}
