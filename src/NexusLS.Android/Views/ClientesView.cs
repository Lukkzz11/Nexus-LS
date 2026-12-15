using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Views;

/// <summary>
/// Tela de Clientes com barra de limite de crediário (verde até 80%, âmbar 80-100%, vermelho acima de 100%),
/// busca, filtros (Todos, Devendo, Atacado) e botão "+ Novo" (Nome e Celular obrigatórios; E-mail/CPF opcionais).
/// </summary>
public sealed class ClientesView : ContentView
{
    private sealed record ClienteLinha(
        ClienteMobile Cliente,
        string Nome,
        string Subtitulo,
        string LimiteResumo,
        double ProgressoLimite,
        Color CorBarra,
        bool TemLimite);

    private readonly Func<Task> _aoNovoCliente;
    private readonly Func<ClienteMobile, Task> _aoTocarCliente;
    private string _filtro = "todos";

    private readonly Label _lblSub;
    private readonly Entry _entryBusca;
    private readonly HorizontalStackLayout _chips;
    private readonly CollectionView _lista;

    public ClientesView(Func<Task> aoNovoCliente, Func<ClienteMobile, Task> aoTocarCliente)
    {
        _aoNovoCliente = aoNovoCliente;
        _aoTocarCliente = aoTocarCliente;

        _lblSub = new Label { FontSize = 12, TextColor = TemaNexus.Leve };
        var btnNovo = new Button
        {
            Text = "+ Novo",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 9,
            FontSize = 12.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 36,
            Padding = new Thickness(14, 0),
            VerticalOptions = LayoutOptions.Center
        };
        btnNovo.Clicked += async (_, _) => await _aoNovoCliente();

        var cab = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        cab.Add(new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = "Clientes", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                _lblSub
            }
        }, 0, 0);
        cab.Add(btnNovo, 1, 0);

        _entryBusca = new Entry
        {
            Placeholder = "Buscar cliente por nome ou celular...",
            BackgroundColor = Colors.Transparent,
            TextColor = TemaNexus.Texto,
            PlaceholderColor = TemaNexus.Leve,
            FontSize = 14,
            HeightRequest = 44
        };
        _entryBusca.TextChanged += (_, _) => AtualizarLista();

        var buscaBox = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.BordaCampo,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(12, 0),
            Content = _entryBusca
        };

        _chips = new HorizontalStackLayout { Spacing = 6 };
        _lista = new CollectionView
        {
            SelectionMode = SelectionMode.Single,
            ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 8 },
            EmptyView = new Label
            {
                Text = "Nenhum cliente encontrado.",
                FontSize = 13,
                TextColor = TemaNexus.Leve,
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(16, 28)
            },
            ItemTemplate = CriarTemplate()
        };
        _lista.SelectionChanged += async (_, e) =>
        {
            if (e.CurrentSelection.FirstOrDefault() is not ClienteLinha l) return;
            _lista.SelectedItem = null;
            await _aoTocarCliente(l.Cliente);
        };

        var topo = new VerticalStackLayout
        {
            Padding = new Thickness(16, 12, 16, 8),
            Spacing = 10,
            Children = { cab, buscaBox, _chips }
        };

        var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
        grid.Add(topo, 0, 0);
        grid.Add(new ContentView { Padding = new Thickness(16, 0, 16, 8), Content = _lista }, 0, 1);

        Content = grid;
        Atualizar();
    }

    private static DataTemplate CriarTemplate() => new(() =>
    {
        var lblNome = new Label { FontSize = 14.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto };
        lblNome.SetBinding(Label.TextProperty, nameof(ClienteLinha.Nome));

        var lblSub = new Label { FontSize = 12, TextColor = TemaNexus.Leve };
        lblSub.SetBinding(Label.TextProperty, nameof(ClienteLinha.Subtitulo));

        var lblLim = new Label { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Suave };
        lblLim.SetBinding(Label.TextProperty, nameof(ClienteLinha.LimiteResumo));

        var bar = new ProgressBar { HeightRequest = 6, BackgroundColor = TemaNexus.Hover };
        bar.SetBinding(ProgressBar.ProgressProperty, nameof(ClienteLinha.ProgressoLimite));
        bar.SetBinding(ProgressBar.ProgressColorProperty, nameof(ClienteLinha.CorBarra));
        bar.SetBinding(ProgressBar.IsVisibleProperty, nameof(ClienteLinha.TemLimite));

        return new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Padding = new Thickness(14, 12),
            Content = new VerticalStackLayout { Spacing = 5, Children = { lblNome, lblSub, lblLim, bar } }
        };
    });

    public void Atualizar()
    {
        var dev = DadosLocais.Clientes.Count(c => c.SaldoDevedor > 0);
        _lblSub.Text = $"{DadosLocais.Clientes.Count} cliente(s) · {dev} com crediário em aberto";

        _chips.Children.Clear();
        foreach (var (k, t) in new[] { ("todos", "Todos"), ("devendo", "Devendo"), ("atacado", "Atacado") })
        {
            var ativo = k == _filtro;
            var btn = new Button
            {
                Text = t,
                BackgroundColor = ativo ? TemaNexus.Sel : TemaNexus.Painel,
                TextColor = ativo ? TemaNexus.Prim : TemaNexus.Suave,
                BorderColor = ativo ? TemaNexus.Prim : TemaNexus.BordaCampo,
                BorderWidth = 1,
                CornerRadius = 16,
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 32,
                Padding = new Thickness(12, 0)
            };
            var chave = k;
            btn.Clicked += (_, _) => { _filtro = chave; Atualizar(); };
            _chips.Children.Add(btn);
        }

        AtualizarLista();
    }

    private void AtualizarLista()
    {
        var q = (_entryBusca.Text ?? "").Trim();
        var lista = DadosLocais.Clientes
            .Where(c =>
            {
                if (_filtro == "devendo" && c.SaldoDevedor <= 0m) return false;
                if (_filtro == "atacado" && !c.AtacadoPadrao) return false;
                if (q.Length > 0 &&
                    !c.Nome.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !c.Telefone.Contains(q, StringComparison.OrdinalIgnoreCase))
                    return false;
                return true;
            })
            .Select(c =>
            {
                var temLim = c.LimiteCredito > 0m;
                var frac = temLim ? Math.Clamp((double)(c.SaldoDevedor / c.LimiteCredito), 0, 1) : 0;
                var cor = !temLim ? TemaNexus.Prim
                    : c.SaldoDevedor > c.LimiteCredito ? TemaNexus.Perigo
                    : frac >= 0.8 ? TemaNexus.Aviso : TemaNexus.Ok;
                var limTxt = temLim
                    ? $"Usado {DadosLocais.FormatarMoeda(c.SaldoDevedor)} · Limite {DadosLocais.FormatarMoeda(c.LimiteCredito)}"
                    : (c.SaldoDevedor > 0 ? $"Em aberto: {DadosLocais.FormatarMoeda(c.SaldoDevedor)} · Sem limite travado" : "Sem pendências");
                var sub = $"{(string.IsNullOrWhiteSpace(c.Telefone) ? "Sem celular" : c.Telefone)}{(c.AtacadoPadrao ? " · Atacado" : "")}";
                return new ClienteLinha(c, c.Nome, sub, limTxt, frac, cor, temLim);
            })
            .ToList();

        _lista.ItemsSource = lista;
    }
}
