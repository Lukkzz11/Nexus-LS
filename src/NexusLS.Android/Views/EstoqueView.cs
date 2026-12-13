using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Views;

/// <summary>
/// Tela de Estoque 100% virtualizada com CollectionView (RecyclerView nativo no Android).
/// Roda lisa a 120 fps mesmo com centenas ou milhares de produtos vindos do Firebase.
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
        Color SituacaoFundo);

    private readonly Func<ProdutoMobile, Task> _aoTocarProduto;
    private string _filtro = "todos";

    private readonly Label _lblSub;
    private readonly SearchBar _busca;
    private readonly FlexLayout _chipsStack;
    private readonly CollectionView _lista;
    private readonly Label _lblVazio;

    private static readonly (string Chave, string Titulo)[] Filtros =
    [
        ("todos", "Todos"),
        ("atencao", "Atenção"),
        ("esgotado", "Esgotados"),
        ("baixo", "Acabando"),
        ("semtam", "Tam. zerado")
    ];

    public EstoqueView(Func<ProdutoMobile, Task> aoTocarProduto)
    {
        _aoTocarProduto = aoTocarProduto;
        _lblSub = new Label { FontSize = 12, TextColor = TemaNexus.Leve };

        _busca = new SearchBar
        {
            Placeholder = "Nome, referência ou código...",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto,
            PlaceholderColor = TemaNexus.Leve
        };
        _busca.TextChanged += (_, _) => AtualizarLista();

        var buscaBorder = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.BordaCampo,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(2, 0),
            Content = _busca
        };

        _chipsStack = new FlexLayout
        {
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row
        };

        _lblVazio = new Label
        {
            Text = "Conecte ao Firebase em Ajustes para carregar o estoque.",
            FontSize = 13,
            TextColor = TemaNexus.Leve,
            HorizontalTextAlignment = TextAlignment.Center,
            Margin = new Thickness(16, 28)
        };

        _lista = new CollectionView
        {
            SelectionMode = SelectionMode.Single,
            ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 8 },
            EmptyView = _lblVazio,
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
            Spacing = 10,
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 2,
                    Children =
                    {
                        new Label { Text = "Estoque da loja", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                        _lblSub
                    }
                },
                buscaBorder,
                _chipsStack
            }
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

    private static DataTemplate CriarTemplate() => new(() =>
    {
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
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10
        };
        row.Add(new VerticalStackLayout { Spacing = 2, Children = { lblNome, lblSub, lblGrade } }, 0, 0);
        row.Add(new VerticalStackLayout { Spacing = 4, HorizontalOptions = LayoutOptions.End, Children = { lblPreco, seloSit } }, 1, 0);

        return new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(14, 11),
            Content = row
        };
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

        _chipsStack.Children.Clear();
        foreach (var (chave, titulo) in Filtros)
        {
            var ativo = chave == _filtro;
            var chip = new Button
            {
                Text = titulo,
                BackgroundColor = ativo ? TemaNexus.Sel : TemaNexus.Painel,
                TextColor = ativo ? TemaNexus.Prim : TemaNexus.Suave,
                BorderColor = ativo ? TemaNexus.Prim : TemaNexus.BordaCampo,
                BorderWidth = 1,
                CornerRadius = 16,
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 32,
                Padding = new Thickness(11, 0),
                Margin = new Thickness(0, 0, 6, 6)
            };
            var c = chave;
            chip.Clicked += (_, _) => { _filtro = c; Atualizar(); };
            _chipsStack.Children.Add(chip);
        }

        AtualizarLista();
    }

    private void AtualizarLista()
    {
        var termo = (_busca.Text ?? "").Trim();
        _lblVazio.Text = DadosLocais.UsandoDadosReais
            ? "Nenhum produto encontrado nesse filtro."
            : "Toque em Ajustes → Firebase para carregar o estoque da loja.";

        var itens = DadosLocais.Produtos
            .Where(p =>
            {
                var e = p.EstoqueTotal;
                var sit = p.ObterSituacao();
                if (_filtro == "atencao" && !sit.PrecisaAtencao) return false;
                if (_filtro == "esgotado" && e > 0) return false;
                if (_filtro == "baixo" && !(e > 0 && e < p.EstoqueMinimo)) return false;
                if (_filtro == "semtam" && !(e > 0 && p.Grade.Values.Any(q => q <= 0))) return false;
                if (termo.Length > 0 &&
                    !p.Nome.Contains(termo, StringComparison.OrdinalIgnoreCase) &&
                    !p.Referencia.Contains(termo, StringComparison.OrdinalIgnoreCase) &&
                    !p.CodigoBarras.Contains(termo, StringComparison.OrdinalIgnoreCase))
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
                var gradeTxt = string.Join(" · ", p.Grade.Select(kv => $"{kv.Key}: {kv.Value}"));
                return new ProdutoLinha(
                    p,
                    p.Nome,
                    $"Ref. {p.Referencia} · {p.Categoria} · {p.EstoqueTotal} un.",
                    gradeTxt,
                    DadosLocais.FormatarMoeda(p.PrecoVenda),
                    sitTxt,
                    fg,
                    bg);
            })
            .ToList();

        _lista.ItemsSource = itens;
    }
}
