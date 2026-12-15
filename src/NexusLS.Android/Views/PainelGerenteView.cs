using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;
using NexusLS.Android.Servicos;

namespace NexusLS.Android.Views;

/// <summary>
/// Tela inicial própria do Gerente (Seções 6 e 7 de ESTRUTURA_TELAS_NEXUS_MOBILE.md):
/// - "Aguardando sua aprovação" (desconto, sangria, cancelamento) com animação de deslizar ao decidir
/// - "Reservas de clientes"
/// - "Meta da loja no mês" com barra animada
/// - "Equipe agora" com botão para fechar o caixa de um operador.
/// </summary>
public sealed class PainelGerenteView : ContentView
{
    private sealed record PedidoAprovacao(string Id, string Titulo, string Detalhe, string Tipo);

    private readonly Action<string> _mostrarToast;
    private readonly List<PedidoAprovacao> _pedidos =
    [
        new("ap-1", "Desconto de 18% · Operador de caixa", "Venda de R$ 420,00 → R$ 344,40 (acima do limite de 10%)", "Desconto"),
        new("ap-2", "Sangria de caixa · R$ 300,00", "Retirada solicitada no caixa da manhã para pagamento de frete", "Sangria")
    ];

    private readonly Label _lblContadorAprov;
    private readonly VerticalStackLayout _listaAprov;
    private readonly VerticalStackLayout _listaReservas;
    private readonly Label _lblMetaValor;
    private readonly Label _lblMetaPerc;
    private readonly BoxView _barraMeta;
    private readonly VerticalStackLayout _listaEquipe;

    public PainelGerenteView(Action<string> mostrarToast)
    {
        _mostrarToast = mostrarToast;

        _lblContadorAprov = new Label { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Aviso };
        _listaAprov = new VerticalStackLayout { Spacing = 10 };

        _listaReservas = new VerticalStackLayout { Spacing = 8 };

        _lblMetaValor = new Label { FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto };
        _lblMetaPerc = new Label { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Prim };
        _barraMeta = new BoxView { HeightRequest = 8, CornerRadius = 4, Color = TemaNexus.Prim, HorizontalOptions = LayoutOptions.Start, WidthRequest = 80 };

        var cardMeta = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Padding = 16,
            Content = new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    new Grid
                    {
                        ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                        Children =
                        {
                            new Label { Text = "META DA LOJA NO MÊS", FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve },
                        }
                    },
                    new Grid
                    {
                        ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                        Children = { _lblMetaValor, _lblMetaPerc }
                    },
                    new Border
                    {
                        HeightRequest = 8,
                        BackgroundColor = TemaNexus.Cab,
                        StrokeThickness = 0,
                        StrokeShape = new RoundRectangle { CornerRadius = 4 },
                        Content = _barraMeta
                    }
                }
            }
        };
        Grid.SetColumn(_lblMetaPerc, 1);

        _listaEquipe = new VerticalStackLayout { Spacing = 8 };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(16, 14, 16, 36),
                Spacing = 14,
                Children =
                {
                    new HorizontalStackLayout
                    {
                        Spacing = 8,
                        Children =
                        {
                            new Label { Text = "Painel do Gerente", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, VerticalOptions = LayoutOptions.Center },
                            TemaNexus.CriarSelo("Gerente", "info")
                        }
                    },
                    _lblContadorAprov,
                    _listaAprov,
                    cardMeta,
                    new Label { Text = "RESERVAS DE CLIENTES", FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve, Margin = new Thickness(2, 4, 0, -4) },
                    _listaReservas,
                    new Label { Text = "EQUIPE AGORA", FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve, Margin = new Thickness(2, 4, 0, -4) },
                    _listaEquipe
                }
            }
        };

        Atualizar();
    }

    public void Atualizar()
    {
        // 1. Aprovações
        _lblContadorAprov.Text = _pedidos.Count == 0
            ? "Tudo em dia · nenhum pedido aguardando aprovação"
            : $"AGUARDANDO SUA APROVAÇÃO ({_pedidos.Count})";
        _lblContadorAprov.TextColor = _pedidos.Count == 0 ? TemaNexus.Ok : TemaNexus.Aviso;

        _listaAprov.Children.Clear();
        foreach (var ped in _pedidos)
        {
            Border? card = null;
            var btnRecusar = new Button
            {
                Text = "Recusar",
                BackgroundColor = TemaNexus.Painel,
                TextColor = TemaNexus.Perigo,
                BorderColor = TemaNexus.BordaCampo,
                BorderWidth = 1,
                CornerRadius = 9,
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 38
            };
            var btnAprovar = new Button
            {
                Text = "Aprovar ✓",
                BackgroundColor = TemaNexus.Ok,
                TextColor = Colors.White,
                CornerRadius = 9,
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 38
            };

            var p = ped;
            btnRecusar.Clicked += async (_, _) => await DecidirPedidoAsync(p, card!, aprovado: false);
            btnAprovar.Clicked += async (_, _) => await DecidirPedidoAsync(p, card!, aprovado: true);

            var botoes = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
                ColumnSpacing = 8
            };
            botoes.Add(btnRecusar, 0, 0);
            botoes.Add(btnAprovar, 1, 0);

            card = new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                Padding = 14,
                Content = new VerticalStackLayout
                {
                    Spacing = 8,
                    Children =
                    {
                        new HorizontalStackLayout
                        {
                            Spacing = 8,
                            Children =
                            {
                                TemaNexus.CriarSelo(ped.Tipo, "warn"),
                                new Label { Text = ped.Titulo, FontSize = 13.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.TailTruncation }
                            }
                        },
                        new Label { Text = ped.Detalhe, FontSize = 12.5, TextColor = TemaNexus.Suave },
                        botoes
                    }
                }
            };
            _listaAprov.Add(card);
        }

        // 2. Meta da loja
        var inicioMes = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var totalMes = DadosLocais.Vendas.Where(v => v.DataHora.Date >= inicioMes).Sum(v => v.Total);
        var meta = Math.Max(1m, AjustesApp.MetaMensal);
        var perc = Math.Min(100, (int)Math.Round(totalMes / meta * 100m));
        _lblMetaValor.Text = AjustesApp.OcultarValores ? "R$ •••••" : $"{DadosLocais.FormatarMoeda(totalMes)} de {DadosLocais.FormatarMoeda(meta)}";
        _lblMetaPerc.Text = $"{perc}%";
        _barraMeta.WidthRequest = Math.Max(14, perc * 2.8);
        _ = AnimacoesNexus.AnimarBarraAsync(_barraMeta);

        // 3. Reservas de clientes
        _listaReservas.Children.Clear();
        var reservas = ServicoPerfisFirebase.Reservas;
        if (reservas.Count == 0)
        {
            _listaReservas.Add(new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                Padding = 14,
                Content = new Label { Text = "Nenhuma reserva pendente de cliente no momento.", FontSize = 12.5, TextColor = TemaNexus.Leve }
            });
        }
        else
        {
            foreach (var r in reservas.Take(5))
            {
                _listaReservas.Add(new Border
                {
                    BackgroundColor = TemaNexus.Painel,
                    Stroke = TemaNexus.Borda,
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 14 },
                    Padding = 13,
                    Content = new VerticalStackLayout
                    {
                        Spacing = 3,
                        Children =
                        {
                            new Label { Text = $"{r.ClienteNome} · {r.ProdutoNome} (Tam {r.Tamanho})", FontSize = 13.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                            new Label { Text = $"{DadosLocais.FormatarMoeda(r.Preco)} · {r.DataHora:dd/MM HH:mm}", FontSize = 12, TextColor = TemaNexus.Leve }
                        }
                    }
                });
            }
        }

        // 4. Equipe agora (com opção de fechar caixa do operador)
        _listaEquipe.Children.Clear();
        var operadores = ServicoPerfisFirebase.Funcionarios
            .Where(f => !f.Suspenso)
            .Take(5)
            .ToList();

        if (operadores.Count == 0)
            operadores.Add(new FuncionarioMobile("demo-op", "Rose (Caixa)", "", "", "", PerfilApp.OperadorDeCaixa, PermissoesAppHelper.PadraoDoPerfil(PerfilApp.OperadorDeCaixa)));

        foreach (var func in operadores)
        {
            var btnFecharCaixa = new Button
            {
                Text = "Fechar caixa",
                IsVisible = func.Perfil == PerfilApp.OperadorDeCaixa || func.Permissoes.HasFlag(PermissaoApp.Caixa),
                BackgroundColor = TemaNexus.SelSuave,
                TextColor = TemaNexus.Prim,
                CornerRadius = 8,
                FontSize = 11.5,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 32,
                Padding = new Thickness(10, 0)
            };
            var fNome = func.Nome;
            btnFecharCaixa.Clicked += (_, _) => _mostrarToast($"Fechamento de caixa de {fNome} registrado pelo Gerente!");

            var row = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                ColumnSpacing = 10
            };
            row.Add(new VerticalStackLayout
            {
                Spacing = 2,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label { Text = func.Nome, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                    new Label { Text = PermissoesAppHelper.NomePerfil(func.Perfil), FontSize = 12, TextColor = TemaNexus.Leve }
                }
            }, 0, 0);
            row.Add(btnFecharCaixa, 1, 0);

            _listaEquipe.Add(new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(14, 11),
                Content = row
            });
        }
    }

    private async Task DecidirPedidoAsync(PedidoAprovacao pedido, Border card, bool aprovado)
    {
        if (!AnimacoesNexus.ReduzirMovimento)
        {
            await Task.WhenAll(
                card.TranslateToAsync(aprovado ? 260 : -260, 0, 220, Easing.CubicIn),
                card.FadeToAsync(0, 200));
        }

        _pedidos.Remove(pedido);
        Atualizar();
        _mostrarToast(aprovado ? $"Aprovado: {pedido.Titulo}" : $"Recusado: {pedido.Titulo}");
    }
}
