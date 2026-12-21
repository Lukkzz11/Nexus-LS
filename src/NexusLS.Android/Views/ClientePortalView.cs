using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;
using NexusLS.Android.Servicos;

namespace NexusLS.Android.Views;

/// <summary>
/// Portal completo do Cliente (Início com Limite + Pix · Catálogo com reserva · Compras com total já comprado + PDF).
/// Nunca exibe vendas da loja, estoque interno, custos nem caixa.
/// </summary>
public sealed class ClientePortalView : ContentView
{
    private readonly Func<decimal, Task> _aoPagarPix;
    private readonly Func<VendaMobile, Task> _aoAbrirPdfVenda;
    private readonly Action<string> _toast;

    private string _aba = "inicio"; // inicio | catalogo | compras
    private readonly VerticalStackLayout _corpo;

    public ClientePortalView(
        Func<decimal, Task> aoPagarPix,
        Func<VendaMobile, Task> aoAbrirPdfVenda,
        Action<string> toast)
    {
        _aoPagarPix = aoPagarPix;
        _aoAbrirPdfVenda = aoAbrirPdfVenda;
        _toast = toast;

        _corpo = new VerticalStackLayout
        {
            Padding = new Thickness(16, 14, 16, 26),
            Spacing = 14
        };

        Content = new ScrollView { Content = _corpo };
        Atualizar();
    }

    public void DefinirSecao(string secao)
    {
        _aba = secao;
        Atualizar();
    }

    public void Atualizar()
    {
        _corpo.Children.Clear();
        if (_aba == "catalogo") RenderizarCatalogo();
        else if (_aba == "compras") RenderizarCompras();
        else RenderizarInicio();
    }

    private List<VendaMobile> MinhasCompras()
    {
        var nome = SessaoUsuario.Nome;
        return DadosLocais.Vendas
            .Where(v => v.Cliente.Equals(nome, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private void RenderizarInicio()
    {
        var cli = SessaoUsuario.ClienteLogado;
        var limite = cli?.LimiteCredito ?? 0m;
        var usado = cli?.SaldoDevedor ?? 0m;
        var disponivel = limite > 0 ? Math.Max(0m, limite - usado) : 0m;
        var frac = limite > 0 ? Math.Clamp((double)(usado / limite), 0, 1) : 0;

        _corpo.Children.Add(new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = $"Olá, {SessaoUsuario.Nome}", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                new Label { Text = $"{DadosLocais.NomeLoja} · Portal do Cliente", FontSize = 12.5, TextColor = TemaNexus.Leve }
            }
        });

        // Cartão de Limite de Crediário (Navy)
        var cardLimite = new Border
        {
            BackgroundColor = TemaNexus.Navy,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 18 },
            Padding = new Thickness(18, 18),
            Content = new VerticalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    new Label { Text = "Limite disponível na loja", FontSize = 12.5, TextColor = Color.FromArgb("#CBD5E1") },
                    new Label
                    {
                        Text = limite > 0 ? DadosLocais.FormatarMoeda(disponivel) : "Consulte na loja",
                        FontSize = 31,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = Colors.White
                    },
                    new ProgressBar { Progress = frac, ProgressColor = Color.FromArgb("#388CE0"), BackgroundColor = Color.FromArgb("#263348"), HeightRequest = 7 },
                    new Grid
                    {
                        ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                        Children =
                        {
                            new Label { Text = $"Usado: {DadosLocais.FormatarMoeda(usado)}", FontSize = 12, TextColor = Color.FromArgb("#CBD5E1") },
                            new Label { Text = $"Limite: {DadosLocais.FormatarMoeda(limite)}", FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.End }
                        }
                    }
                }
            }
        };
        var gridLim = (Grid)((VerticalStackLayout)cardLimite.Content).Children[3];
        Grid.SetColumn(gridLim.Children[1] as BindableObject, 1);
        _corpo.Children.Add(cardLimite);

        if (usado > 0m)
        {
            var btnPagar = new Button
            {
                Text = $"Pagar {DadosLocais.FormatarMoeda(usado)} com Pix (QR Code)",
                BackgroundColor = TemaNexus.Prim,
                TextColor = Colors.White,
                CornerRadius = 11,
                FontSize = 14,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 46
            };
            btnPagar.Clicked += async (_, _) => await _aoPagarPix(usado);

            _corpo.Children.Add(new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(16, 14),
                Content = new VerticalStackLayout
                {
                    Spacing = 8,
                    Children =
                    {
                        new Label { Text = "Saldo em aberto no crediário", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                        new Label { Text = $"Valor atual em aberto: {DadosLocais.FormatarMoeda(usado)}", FontSize = 12.5, TextColor = TemaNexus.Suave },
                        btnPagar
                    }
                }
            });
        }
    }

    private void RenderizarCatalogo()
    {
        _corpo.Children.Add(new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = "Catálogo & Novidades", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                new Label { Text = "Tamanhos disponíveis em tempo real na loja", FontSize = 12.5, TextColor = TemaNexus.Leve }
            }
        });

        var disponiveis = DadosLocais.Produtos.Where(p => p.EstoqueTotal > 0).Take(30).ToList();
        if (disponiveis.Count == 0)
        {
            _corpo.Children.Add(new Label { Text = "Nenhum produto disponível no catálogo ainda.", FontSize = 13, TextColor = TemaNexus.Leve, HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(0, 24) });
            return;
        }

        foreach (var prod in disponiveis)
        {
            var tamsDisp = string.Join(" · ", prod.Grade.Where(kv => kv.Value > 0).Select(kv => kv.Key));
            var btnReservar = new Button
            {
                Text = "Reservar peça",
                BackgroundColor = TemaNexus.Ok,
                TextColor = Colors.White,
                CornerRadius = 9,
                FontSize = 12.5,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 38
            };
            var pLocal = prod;
            btnReservar.Clicked += async (_, _) =>
            {
                var tam = pLocal.Grade.FirstOrDefault(kv => kv.Value > 0).Key ?? "ÚN";
                ServicoPerfisFirebase.RegistrarReservaLocal(pLocal, tam);
                btnReservar.Text = "✓ Reservada!";
                await TemaNexus.AnimarToqueAsync(btnReservar);
                // A reserva ainda fica só neste celular (não sobe para o Firebase): não dizer que a loja recebeu.
                _toast($"Reserva de \"{pLocal.Nome}\" anotada neste celular. Mostre na loja ou chame no WhatsApp para confirmar.");
            };

            _corpo.Children.Add(new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(14, 12),
                Content = new VerticalStackLayout
                {
                    Spacing = 6,
                    Children =
                    {
                        new Label { Text = pLocal.Nome, FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                        new Label { Text = DadosLocais.FormatarMoeda(pLocal.PrecoVenda), FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Prim },
                        new Label { Text = string.IsNullOrEmpty(tamsDisp) ? "Disponível na loja" : $"Tamanhos disponíveis: {tamsDisp}", FontSize = 12, TextColor = TemaNexus.Suave },
                        btnReservar
                    }
                }
            });
        }
    }

    private void RenderizarCompras()
    {
        var compras = MinhasCompras();
        var totalComprado = compras.Sum(c => c.Total);
        var aPagar = SessaoUsuario.ClienteLogado?.SaldoDevedor ?? 0m;
        var jaPago = Math.Max(0m, totalComprado - aPagar);
        var ticket = compras.Count > 0 ? totalComprado / compras.Count : 0m;

        // Regra 4 do PEDIDO: topo com TOTAL JÁ COMPRADO (valor grande), nº compras, ticket médio, já pago e a pagar
        var cardResumo = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Padding = new Thickness(18, 16),
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    new Label { Text = "Total já comprado na loja", FontSize = 12.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve },
                    new Label { Text = DadosLocais.FormatarMoeda(totalComprado), FontSize = 31, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                    new Label { Text = $"{compras.Count} compra(s) · Ticket médio {DadosLocais.FormatarMoeda(ticket)}", FontSize = 12.5, TextColor = TemaNexus.Suave },
                    new BoxView { HeightRequest = 1, Color = TemaNexus.Borda },
                    new Grid
                    {
                        ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
                        Children =
                        {
                            new VerticalStackLayout
                            {
                                Children =
                                {
                                    new Label { Text = "Já pago", FontSize = 11.5, TextColor = TemaNexus.Leve },
                                    new Label { Text = DadosLocais.FormatarMoeda(jaPago), FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Ok }
                                }
                            },
                            new VerticalStackLayout
                            {
                                HorizontalOptions = LayoutOptions.End,
                                Children =
                                {
                                    new Label { Text = "A pagar", FontSize = 11.5, TextColor = TemaNexus.Leve, HorizontalTextAlignment = TextAlignment.End },
                                    new Label { Text = DadosLocais.FormatarMoeda(aPagar), FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = aPagar > 0 ? TemaNexus.Aviso : TemaNexus.Texto, HorizontalTextAlignment = TextAlignment.End }
                                }
                            }
                        }
                    }
                }
            }
        };
        var gPago = (Grid)((VerticalStackLayout)cardResumo.Content).Children[4];
        Grid.SetColumn(gPago.Children[1] as BindableObject, 1);

        _corpo.Children.Add(new Label { Text = "Minhas compras", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto });
        _corpo.Children.Add(cardResumo);

        if (compras.Count == 0)
        {
            _corpo.Children.Add(new Label { Text = "Nenhuma compra registrada no seu histórico ainda.", FontSize = 13, TextColor = TemaNexus.Leve, HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(0, 18) });
            return;
        }

        foreach (var v in compras)
        {
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            row.Add(new VerticalStackLayout
            {
                Spacing = 2,
                Children =
                {
                    new Label { Text = $"Compra #{v.Id} · {v.DataHora:dd/MM/yyyy}", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                    new Label { Text = $"{v.FormaPagamento} · {v.Itens.Sum(i => i.Quantidade)} peça(s)", FontSize = 12, TextColor = TemaNexus.Leve }
                }
            }, 0, 0);
            row.Add(new VerticalStackLayout
            {
                HorizontalOptions = LayoutOptions.End,
                Children =
                {
                    new Label { Text = DadosLocais.FormatarMoeda(v.Total), FontSize = 14.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, HorizontalTextAlignment = TextAlignment.End },
                    new Label { Text = "Ver PDF →", FontSize = 11.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Prim, HorizontalTextAlignment = TextAlignment.End }
                }
            }, 1, 0);

            var card = new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 12 },
                Padding = new Thickness(14, 12),
                Content = row
            };
            var vLocal = v;
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await _aoAbrirPdfVenda(vLocal);
            card.GestureRecognizers.Add(tap);
            _corpo.Children.Add(card);
        }
    }
}
