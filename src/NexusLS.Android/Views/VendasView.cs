using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Views;

/// <summary>
/// Tela de Vendas e Caixa 100% virtualizada com CollectionView (zero travamento).
/// Tocar em qualquer venda mostra os itens, a mensagem padrão do Nexus e envia o PDF oficial.
/// </summary>
public sealed class VendasView : ContentView
{
    private sealed record VendaLinha(
        VendaMobile Venda,
        string Titulo,
        string Subtitulo,
        string ItensResumo,
        string TotalTexto,
        string IconeSvg);

    private readonly Action _aoNovaVenda;
    private readonly Func<VendaMobile, Task> _aoTocarVenda;
    private string _filtro = "Todas";

    private readonly Label _lblSub;
    private readonly FlexLayout _chipsStack;
    private readonly CollectionView _lista;
    private readonly Label _lblVazio;

    private static readonly string[] Filtros = ["Todas", "Pix", "Cartão crédito", "Cartão débito", "Dinheiro", "A prazo"];

    public VendasView(Action aoNovaVenda, Func<VendaMobile, Task> aoTocarVenda)
    {
        _aoNovaVenda = aoNovaVenda;
        _aoTocarVenda = aoTocarVenda;

        _lblSub = new Label { FontSize = 12, TextColor = TemaNexus.Leve };

        var btnNova = new Button
        {
            Text = "+ Nova",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto,
            BorderColor = TemaNexus.BordaCampo,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 36,
            Padding = new Thickness(12, 0),
            VerticalOptions = LayoutOptions.Center
        };
        btnNova.Clicked += (_, _) => _aoNovaVenda();

        var cabRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        cabRow.Add(new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = "Vendas e Caixa", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                _lblSub
            }
        }, 0, 0);
        cabRow.Add(btnNova, 1, 0);

        _chipsStack = new FlexLayout
        {
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row
        };

        _lblVazio = new Label
        {
            Text = "Toque em Ajustes → Firebase para receber as vendas da loja.",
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
            if (e.CurrentSelection.FirstOrDefault() is not VendaLinha linha) return;
            _lista.SelectedItem = null;
            await _aoTocarVenda(linha.Venda);
        };

        var topo = new VerticalStackLayout
        {
            Padding = new Thickness(16, 12, 16, 8),
            Spacing = 10,
            Children = { cabRow, _chipsStack }
        };

        var grid = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) }
        };
        grid.Add(topo, 0, 0);
        grid.Add(new ContentView { Padding = new Thickness(16, 0, 16, 8), Content = _lista }, 0, 1);

        Content = grid;
        Atualizar();
    }

    private static DataTemplate CriarTemplate() => new(() =>
    {
        var icoPath = new Microsoft.Maui.Controls.Shapes.Path
        {
            Stroke = new SolidColorBrush(TemaNexus.Prim),
            StrokeThickness = 1.9,
            StrokeLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Aspect = Stretch.Uniform,
            WidthRequest = 16,
            HeightRequest = 16,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        };

        var icoBox = new Border
        {
            WidthRequest = 34,
            HeightRequest = 34,
            BackgroundColor = TemaNexus.SelSuave,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 9 },
            VerticalOptions = LayoutOptions.Start,
            Margin = new Thickness(0, 2, 0, 0),
            Content = icoPath
        };

        var lblTit = new Label { FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, LineBreakMode = LineBreakMode.TailTruncation };
        lblTit.SetBinding(Label.TextProperty, nameof(VendaLinha.Titulo));

        var lblSub = new Label { FontSize = 12, TextColor = TemaNexus.Leve, LineBreakMode = LineBreakMode.TailTruncation };
        lblSub.SetBinding(Label.TextProperty, nameof(VendaLinha.Subtitulo));

        var lblItens = new Label { FontSize = 11.5, TextColor = TemaNexus.Suave, LineBreakMode = LineBreakMode.TailTruncation };
        lblItens.SetBinding(Label.TextProperty, nameof(VendaLinha.ItensResumo));

        var lblTot = new Label { FontSize = 14.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, HorizontalTextAlignment = TextAlignment.End };
        lblTot.SetBinding(Label.TextProperty, nameof(VendaLinha.TotalTexto));

        var lblPdf = new Label { Text = "PDF oficial →", FontSize = 11.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Prim, HorizontalTextAlignment = TextAlignment.End };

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
        row.Add(new VerticalStackLayout { Spacing = 2, Children = { lblTit, lblSub, lblItens } }, 1, 0);
        row.Add(new VerticalStackLayout { Spacing = 4, HorizontalOptions = LayoutOptions.End, Children = { lblTot, lblPdf } }, 2, 0);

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
            if (card.BindingContext is not VendaLinha linha) return;
            if (conversor.ConvertFromInvariantString(linha.IconeSvg) is Geometry g)
                icoPath.Data = g;
        };

        return card;
    });

    public void Atualizar()
    {
        var hoje = DadosLocais.Periodos["hoje"];
        _lblSub.Text = $"{hoje.QuantidadeVendas} vendas hoje · {DadosLocais.FormatarMoeda(hoje.Faturamento)}";

        _chipsStack.Children.Clear();
        foreach (var f in Filtros)
        {
            var ativo = f == _filtro;
            var chip = new Button
            {
                Text = f == "Cartão crédito" ? "Crédito" : f == "Cartão débito" ? "Débito" : f,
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
            var fl = f;
            chip.Clicked += (_, _) => { _filtro = fl; Atualizar(); };
            _chipsStack.Children.Add(chip);
        }

        _lblVazio.Text = DadosLocais.UsandoDadosReais
            ? "Nenhuma venda encontrada nesse filtro."
            : "Toque em Ajustes → Firebase para receber as vendas da loja.";

        var filtradas = (_filtro == "Todas"
                ? DadosLocais.Vendas
                : DadosLocais.Vendas.Where(v => v.FormaPagamento == _filtro))
            .Select(v => new VendaLinha(
                v,
                $"#{v.Id} · {v.Cliente}",
                $"{v.FormaPagamento} · {v.DataHora:dd/MM} às {v.Hora} · {v.Origem}",
                string.Join(", ", v.Itens.Select(i => $"{i.Quantidade}x {i.Nome}")),
                DadosLocais.FormatarMoeda(v.Total),
                IconesNexus.ParaPagamento(v.FormaPagamento)))
            .ToList();

        _lista.ItemsSource = filtradas;
    }
}
