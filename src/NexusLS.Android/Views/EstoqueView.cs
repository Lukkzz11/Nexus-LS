using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Views;

/// <summary>
/// Tela de Estoque 100% virtualizada com CollectionView (RecyclerView nativo no Android).
/// Inclui busca animada com leitor de código de barras, atalhos rápidos de categoria,
/// contador animado de resultados e ícones limpos no padrão Nexus.
/// </summary>
public sealed class EstoqueView : ContentView
{
    private sealed record ProdutoLinha(
        ProdutoMobile Produto,
        string Nome,
        string Subtitulo,
        string GradeResumo,
        string PrecoTexto,
        string SituacaoTexto,
        Color SituacaoCor,
        Color SituacaoFundo,
        string IconeSvg,
        Color IconeCor,
        Color IconeFundo);

    private readonly Func<ProdutoMobile, Task> _aoTocarProduto;
    private readonly Func<Task<string?>>? _aoLerCodigoBarras;
    private readonly Action? _aoAbrirContagem;
    private string _filtro = "todos";
    private string _categoriaSelecionada = "";
    private CancellationTokenSource? _buscaCts;

    private readonly Label _lblSub;
    private readonly Border _badgeContador;
    private readonly Label _lblContador;
    private readonly Border _buscaBorder;
    private readonly Microsoft.Maui.Controls.Shapes.Path _icoLupa;
    private readonly Entry _campoBusca;
    private readonly Button _btnLimpar;
    private readonly Border _btnScan;
    private readonly List<(string Chave, Button Botao)> _segBotoes = [];
    private readonly Button _btnCategoria;
    private readonly CollectionView _lista;
    private readonly Label _lblVazioTitulo;
    private readonly Label _lblVazioSub;
    private readonly Button _btnLimparVazio;

    private static readonly (string Chave, string Titulo)[] Filtros =
    [
        ("todos", "Todos"),
        ("atencao", "Atenção"),
        ("esgotado", "Zerados")
    ];

    public EstoqueView(Func<ProdutoMobile, Task> aoTocarProduto, Func<Task<string?>>? aoLerCodigoBarras = null, Action? aoAbrirContagem = null)
    {
        _aoTocarProduto = aoTocarProduto;
        _aoLerCodigoBarras = aoLerCodigoBarras;
        _aoAbrirContagem = aoAbrirContagem;

        _lblSub = new Label { FontSize = 12, TextColor = TemaNexus.Leve };

        _lblContador = new Label
        {
            Text = "0 itens",
            FontSize = 11.5,
            FontAttributes = FontAttributes.Bold,
            TextColor = TemaNexus.Prim
        };
        _badgeContador = new Border
        {
            BackgroundColor = TemaNexus.SelSuave,
            Stroke = TemaNexus.Sel,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 99 },
            Padding = new Thickness(10, 4),
            VerticalOptions = LayoutOptions.Center,
            Content = _lblContador
        };

        var btnContagem = new Button
        {
            Text = "Contagem",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto,
            BorderColor = TemaNexus.BordaCampo,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 11.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 30,
            Padding = new Thickness(9, 0),
            VerticalOptions = LayoutOptions.Center
        };
        btnContagem.Clicked += (_, _) => _aoAbrirContagem?.Invoke();

        var cabLinha = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 6
        };
        cabLinha.Add(new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = "Estoque da loja", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                _lblSub
            }
        }, 0, 0);
        cabLinha.Add(btnContagem, 1, 0);
        cabLinha.Add(_badgeContador, 2, 0);

        // Barra de busca animada no padrão Nexus
        _icoLupa = IconesNexus.Criar(IconesNexus.Lupa, TemaNexus.Leve, 18, 2.0);
        _campoBusca = new Entry
        {
            Placeholder = "Buscar produto, ref. ou código...",
            BackgroundColor = Colors.Transparent,
            TextColor = TemaNexus.Texto,
            PlaceholderColor = TemaNexus.Leve,
            FontSize = 14,
            ReturnType = ReturnType.Search,
            ClearButtonVisibility = ClearButtonVisibility.Never,
            VerticalOptions = LayoutOptions.Center
        };

        _btnLimpar = new Button
        {
            Text = "×",
            IsVisible = false,
            WidthRequest = 28,
            HeightRequest = 28,
            CornerRadius = 14,
            Padding = 0,
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            BackgroundColor = TemaNexus.Hover,
            TextColor = TemaNexus.Suave,
            VerticalOptions = LayoutOptions.Center
        };
        _btnLimpar.Clicked += (_, _) =>
        {
            _campoBusca.Text = "";
            AtualizarLista(animarContador: true);
        };

        _btnScan = new Border
        {
            WidthRequest = 34,
            HeightRequest = 34,
            BackgroundColor = TemaNexus.Cab,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 7 },
            VerticalOptions = LayoutOptions.Center,
            Content = IconesNexus.Criar(IconesNexus.CodigoBarras, TemaNexus.Suave, 17, 1.9)
        };
        var tapScan = new TapGestureRecognizer();
        tapScan.Tapped += async (_, _) => await LerCodigoBarrasAsync();
        _btnScan.GestureRecognizers.Add(tapScan);

        var buscaGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 8,
            HeightRequest = 46,
            Padding = new Thickness(12, 0, 6, 0)
        };
        buscaGrid.Add(_icoLupa, 0, 0);
        buscaGrid.Add(_campoBusca, 1, 0);
        buscaGrid.Add(_btnLimpar, 2, 0);
        buscaGrid.Add(_btnScan, 3, 0);

        _buscaBorder = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.BordaCampo,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Content = buscaGrid
        };

        _campoBusca.Focused += async (_, _) =>
        {
            _buscaBorder.Stroke = TemaNexus.Prim;
            _buscaBorder.StrokeThickness = 1.6;
            _icoLupa.Stroke = new SolidColorBrush(TemaNexus.Prim);
            await _icoLupa.ScaleToAsync(1.12, 140, Easing.CubicOut);
        };
        _campoBusca.Unfocused += async (_, _) =>
        {
            _buscaBorder.Stroke = TemaNexus.BordaCampo;
            _buscaBorder.StrokeThickness = 1;
            _icoLupa.Stroke = new SolidColorBrush(TemaNexus.Leve);
            await _icoLupa.ScaleToAsync(1.0, 140, Easing.CubicOut);
        };
        _campoBusca.TextChanged += (_, _) => AgendarBusca();

        // Controle limpo: [Todos | Atenção | Zerados] + botão único [Categoria ▾]
        var segGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            },
            ColumnSpacing = 3
        };
        for (int i = 0; i < Filtros.Length; i++)
        {
            var (chave, titulo) = Filtros[i];
            var btn = new Button
            {
                Text = titulo,
                BackgroundColor = chave == _filtro ? TemaNexus.Painel : Colors.Transparent,
                TextColor = chave == _filtro ? TemaNexus.Texto : TemaNexus.Suave,
                CornerRadius = 8,
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 34,
                Padding = 0
            };
            var c = chave;
            btn.Clicked += (_, _) => { _filtro = c; Atualizar(); };
            _segBotoes.Add((chave, btn));
            segGrid.Add(btn, i, 0);
        }

        var segBox = new Border
        {
            BackgroundColor = TemaNexus.Cab,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = 3,
            Content = segGrid
        };

        _btnCategoria = new Button
        {
            Text = "Categoria ▾",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto,
            BorderColor = TemaNexus.BordaCampo,
            BorderWidth = 1,
            CornerRadius = 10,
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 40,
            Padding = new Thickness(12, 0)
        };
        _btnCategoria.Clicked += async (_, _) => await EscolherCategoriaAsync();

        var linhaFiltros = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8
        };
        linhaFiltros.Add(segBox, 0, 0);
        linhaFiltros.Add(_btnCategoria, 1, 0);

        // Estado vazio com ícone no padrão Nexus
        _lblVazioTitulo = new Label
        {
            Text = "Nenhum produto encontrado",
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            TextColor = TemaNexus.Texto,
            HorizontalTextAlignment = TextAlignment.Center
        };
        _lblVazioSub = new Label
        {
            Text = "Toque em Ajustes → Firebase para carregar o estoque da loja.",
            FontSize = 12.5,
            TextColor = TemaNexus.Leve,
            HorizontalTextAlignment = TextAlignment.Center
        };
        _btnLimparVazio = new Button
        {
            Text = "Limpar busca",
            IsVisible = false,
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Prim,
            BorderColor = TemaNexus.Prim,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 12.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 36,
            Padding = new Thickness(16, 0),
            HorizontalOptions = LayoutOptions.Center
        };
        _btnLimparVazio.Clicked += (_, _) =>
        {
            _campoBusca.Text = "";
            _filtro = "todos";
            _categoriaSelecionada = "";
            Atualizar();
        };

        var vazioCard = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.BordaCampo,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Padding = new Thickness(20, 26),
            Margin = new Thickness(0, 12),
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                HorizontalOptions = LayoutOptions.Center,
                Children =
                {
                    IconesNexus.CriarEmblema(IconesNexus.Lupa, TemaNexus.Leve, TemaNexus.Cab, TemaNexus.Borda, caixa: 48, icone: 22, raio: 12),
                    _lblVazioTitulo,
                    _lblVazioSub,
                    _btnLimparVazio
                }
            }
        };

        _lista = new CollectionView
        {
            SelectionMode = SelectionMode.Single,
            ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 8 },
            EmptyView = vazioCard,
            ItemTemplate = CriarTemplate()
        };
        _lista.SelectionChanged += async (_, e) =>
        {
            if (e.CurrentSelection.FirstOrDefault() is not ProdutoLinha linha) return;
            _lista.SelectedItem = null;
            await _aoTocarProduto(linha.Produto);
        };

        var cab = new VerticalStackLayout
        {
            Padding = new Thickness(16, 12, 16, 8),
            Spacing = 9,
            Children = { cabLinha, _buscaBorder, linhaFiltros }
        };

        var grid = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) }
        };
        grid.Add(cab, 0, 0);
        grid.Add(new ContentView { Padding = new Thickness(16, 0, 16, 8), Content = _lista }, 0, 1);

        Content = grid;
        Atualizar();
    }

    private async Task LerCodigoBarrasAsync()
    {
        await TemaNexus.AnimarToqueAsync(_btnScan);
        if (_aoLerCodigoBarras is null) return;

        var codigo = await _aoLerCodigoBarras();
        if (string.IsNullOrWhiteSpace(codigo)) return;

        _campoBusca.Text = codigo.Trim();
        AtualizarLista(animarContador: true);
    }

    private async void AgendarBusca()
    {
        _btnLimpar.IsVisible = !string.IsNullOrEmpty(_campoBusca.Text);
        _buscaCts?.Cancel();
        _buscaCts = new CancellationTokenSource();
        var ct = _buscaCts.Token;
        try
        {
            await Task.Delay(90, ct);
            AtualizarLista(animarContador: true);
        }
        catch (TaskCanceledException) { }
    }

    private static DataTemplate CriarTemplate() => new(() =>
    {
        var icoPath = new Microsoft.Maui.Controls.Shapes.Path
        {
            StrokeThickness = 1.9,
            StrokeLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Aspect = Stretch.Uniform,
            WidthRequest = 18,
            HeightRequest = 18,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        };

        var icoBox = new Border
        {
            WidthRequest = 38,
            HeightRequest = 38,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            VerticalOptions = LayoutOptions.Start,
            Margin = new Thickness(0, 2, 0, 0),
            Content = icoPath
        };
        icoBox.SetBinding(Border.BackgroundColorProperty, nameof(ProdutoLinha.IconeFundo));

        var lblNome = new Label { FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, LineBreakMode = LineBreakMode.TailTruncation };
        lblNome.SetBinding(Label.TextProperty, nameof(ProdutoLinha.Nome));

        var lblSub = new Label { FontSize = 12, TextColor = TemaNexus.Leve, LineBreakMode = LineBreakMode.TailTruncation };
        lblSub.SetBinding(Label.TextProperty, nameof(ProdutoLinha.Subtitulo));

        var lblGrade = new Label { FontSize = 11.5, TextColor = TemaNexus.Suave, LineBreakMode = LineBreakMode.TailTruncation };
        lblGrade.SetBinding(Label.TextProperty, nameof(ProdutoLinha.GradeResumo));

        var lblPreco = new Label { FontSize = 14.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, HorizontalTextAlignment = TextAlignment.End };
        lblPreco.SetBinding(Label.TextProperty, nameof(ProdutoLinha.PrecoTexto));

        var lblSit = new Label { FontSize = 11, FontAttributes = FontAttributes.Bold };
        lblSit.SetBinding(Label.TextProperty, nameof(ProdutoLinha.SituacaoTexto));
        lblSit.SetBinding(Label.TextColorProperty, nameof(ProdutoLinha.SituacaoCor));

        var seloSit = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 6 },
            Padding = new Thickness(8, 2),
            HorizontalOptions = LayoutOptions.End,
            Content = lblSit
        };
        seloSit.SetBinding(Border.BackgroundColorProperty, nameof(ProdutoLinha.SituacaoFundo));

        var row = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 10
        };
        row.Add(icoBox, 0, 0);
        row.Add(new VerticalStackLayout { Spacing = 2, Children = { lblNome, lblSub, lblGrade } }, 1, 0);
        row.Add(new VerticalStackLayout { Spacing = 4, HorizontalOptions = LayoutOptions.End, Children = { lblPreco, seloSit } }, 2, 0);

        var card = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(12, 11),
            Content = row
        };

        var conversor = new PathGeometryConverter();
        card.BindingContextChanged += (_, _) =>
        {
            if (card.BindingContext is not ProdutoLinha linha) return;
            icoPath.Stroke = new SolidColorBrush(linha.IconeCor);
            if (conversor.ConvertFromInvariantString(linha.IconeSvg) is Geometry g)
                icoPath.Data = g;
        };

        return card;
    });

    public void AplicarFiltro(string chave)
    {
        _filtro = chave;
        Atualizar();
    }

    public void Atualizar()
    {
        var pecas = DadosLocais.Produtos.Sum(p => p.EstoqueTotal);
        var custo = DadosLocais.Produtos.Sum(p => p.EstoqueTotal * p.PrecoCusto);
        _lblSub.Text = DadosLocais.Produtos.Count > 0
            ? $"{DadosLocais.Produtos.Count} produtos · {pecas} peças · {DadosLocais.FormatarMoeda(custo)} a custo"
            : "Nenhum produto carregado";

        foreach (var (chave, btn) in _segBotoes)
        {
            var ativo = chave == _filtro;
            btn.BackgroundColor = ativo ? TemaNexus.Painel : Colors.Transparent;
            btn.TextColor = ativo ? TemaNexus.Texto : TemaNexus.Suave;
        }

        _btnCategoria.Text = string.IsNullOrWhiteSpace(_categoriaSelecionada) ? "Categoria ▾" : $"{_categoriaSelecionada} ▾";
        _btnCategoria.BorderColor = string.IsNullOrWhiteSpace(_categoriaSelecionada) ? TemaNexus.BordaCampo : TemaNexus.Prim;
        _btnCategoria.TextColor = string.IsNullOrWhiteSpace(_categoriaSelecionada) ? TemaNexus.Texto : TemaNexus.Prim;

        AtualizarLista(animarContador: false);
    }

    private async Task EscolherCategoriaAsync()
    {
        var page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page is null) return;

        var categorias = DadosLocais.Produtos
            .Select(p => p.Categoria?.Trim())
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c)
            .ToList();

        var opcoes = new List<string> { "Todas as categorias" };
        opcoes.AddRange(categorias!);

        var escolha = await page.DisplayActionSheetAsync("Filtrar por categoria", "Cancelar", null, opcoes.ToArray());
        if (string.IsNullOrWhiteSpace(escolha) || escolha == "Cancelar") return;

        _categoriaSelecionada = escolha == "Todas as categorias" ? "" : escolha;
        Atualizar();
    }

    private void AtualizarLista(bool animarContador)
    {
        var termo = (_campoBusca.Text ?? "").Trim();
        _btnLimpar.IsVisible = termo.Length > 0;

        var temFiltroOuBusca = termo.Length > 0 || _filtro != "todos" || !string.IsNullOrWhiteSpace(_categoriaSelecionada);
        _lblVazioTitulo.Text = DadosLocais.UsandoDadosReais || temFiltroOuBusca
            ? "Nenhum produto encontrado"
            : "Estoque ainda vazio";
        _lblVazioSub.Text = DadosLocais.UsandoDadosReais || temFiltroOuBusca
            ? (termo.Length > 0 ? $"Não achei nada para \"{termo}\". Tente outro nome ou limpe a busca." : "Nenhum produto nesse filtro.")
            : "Entre na conta da loja em Ajustes para carregar o estoque.";
        _btnLimparVazio.IsVisible = temFiltroOuBusca;

        var itens = DadosLocais.Produtos
            .Where(p =>
            {
                if (!string.IsNullOrWhiteSpace(_categoriaSelecionada) &&
                    !string.Equals(p.Categoria?.Trim(), _categoriaSelecionada, StringComparison.OrdinalIgnoreCase))
                    return false;
                var e = p.EstoqueTotal;
                var sit = p.ObterSituacao();
                if (_filtro == "atencao" && !sit.PrecisaAtencao) return false;
                if (_filtro == "esgotado" && e > 0) return false;
                if (_filtro == "baixo" && !(e > 0 && e < p.EstoqueMinimo)) return false;
                if (_filtro == "semtam" && !(e > 0 && p.Grade.Values.Any(q => q <= 0))) return false;
                if (termo.Length > 0 &&
                    !p.Nome.Contains(termo, StringComparison.OrdinalIgnoreCase) &&
                    !p.Referencia.Contains(termo, StringComparison.OrdinalIgnoreCase) &&
                    !p.CodigoBarras.Contains(termo, StringComparison.OrdinalIgnoreCase) &&
                    !p.Categoria.Contains(termo, StringComparison.OrdinalIgnoreCase))
                    return false;
                return true;
            })
            .Select(p =>
            {
                var (sitTxt, sitCor, _) = p.ObterSituacao();
                var (fg, bg) = sitCor switch
                {
                    "ok" => (TemaNexus.Ok, TemaNexus.OkSuave),
                    "aviso" => (TemaNexus.Aviso, TemaNexus.AvisoSuave),
                    "perigo" => (TemaNexus.Perigo, TemaNexus.PerigoSuave),
                    _ => (TemaNexus.Leve, TemaNexus.Hover)
                };
                var (icoCor, icoFundo) = sitCor switch
                {
                    "perigo" => (TemaNexus.Perigo, TemaNexus.PerigoSuave),
                    "aviso" => (TemaNexus.Aviso, TemaNexus.AvisoSuave),
                    _ => (TemaNexus.Prim, TemaNexus.SelSuave)
                };
                var gradeTxt = string.Join(" · ", p.Grade.Select(kv => $"{kv.Key}: {kv.Value}"));
                return new ProdutoLinha(
                    p,
                    p.Nome,
                    $"Ref. {p.Referencia} · {p.Categoria} · {p.EstoqueTotal} un.",
                    gradeTxt,
                    DadosLocais.FormatarMoeda(p.PrecoVenda),
                    sitTxt,
                    fg,
                    bg,
                    IconesNexus.ParaCategoria(p.Categoria),
                    icoCor,
                    icoFundo);
            })
            .ToList();

        _lista.ItemsSource = itens;
        _lblContador.Text = itens.Count == 1 ? "1 item" : $"{itens.Count} itens";

        if (animarContador)
            _ = AnimarBadgeContadorAsync();
    }

    private async Task AnimarBadgeContadorAsync()
    {
        await _badgeContador.ScaleToAsync(1.08, 100, Easing.CubicOut);
        await _badgeContador.ScaleToAsync(1.0, 140, Easing.SpringOut);
    }
}
