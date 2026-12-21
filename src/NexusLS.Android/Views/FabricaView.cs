using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;
using NexusLS.Android.Servicos;

namespace NexusLS.Android.Views;

/// <summary>
/// Tela do Funcionário da Fábrica (seção 15.10 / 16):
/// Hoje · Ordens (Corte → Costura → Acabamento → Pronta → Transferir para a loja) · Material · Perdas.
/// Nunca exibe faturamento nem custo da loja.
/// </summary>
public sealed class FabricaView : ContentView
{
    private static readonly string[] Etapas = ["Corte", "Costura", "Acabamento", "Pronta"];

    private readonly Func<string, string, string, Task<string?>> _prompt;
    private readonly Action<string> _toast;
    private readonly List<(string Descricao, string Motivo, DateTime Hora)> _perdas = [];

    private string _secao = "hoje";
    private readonly HorizontalStackLayout _tabs;
    private readonly VerticalStackLayout _corpo;

    public FabricaView(Func<string, string, string, Task<string?>> prompt, Action<string> toast)
    {
        _prompt = prompt;
        _toast = toast;

        _tabs = new HorizontalStackLayout { Spacing = 6 };
        _corpo = new VerticalStackLayout { Spacing = 10 };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(16, 14, 16, 26),
                Spacing = 14,
                Children =
                {
                    new VerticalStackLayout
                    {
                        Spacing = 2,
                        Children =
                        {
                            new Label { Text = "Fábrica · Produção", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                            new Label { Text = "Ordens de corte/costura, materiais e perdas", FontSize = 12.5, TextColor = TemaNexus.Leve }
                        }
                    },
                    _tabs,
                    _corpo
                }
            }
        };

        Atualizar();
    }

    public void IrParaSecao(string secao)
    {
        _secao = secao;
        Atualizar();
    }

    public void Atualizar()
    {
        _tabs.Children.Clear();
        foreach (var (k, t) in new[] { ("hoje", "Hoje"), ("ordens", "Ordens"), ("material", "Material"), ("perdas", "Perdas") })
        {
            var ativo = k == _secao;
            var b = new Button
            {
                Text = t,
                BackgroundColor = ativo ? TemaNexus.Sel : TemaNexus.Painel,
                TextColor = ativo ? TemaNexus.Prim : TemaNexus.Suave,
                BorderColor = ativo ? TemaNexus.Prim : TemaNexus.BordaCampo,
                BorderWidth = 1,
                CornerRadius = 16,
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 34,
                Padding = new Thickness(12, 0)
            };
            var sec = k;
            b.Clicked += (_, _) => { _secao = sec; Atualizar(); };
            _tabs.Children.Add(b);
        }

        _corpo.Children.Clear();
        if (_secao == "hoje") RenderizarHoje();
        else if (_secao == "ordens") RenderizarOrdens();
        else if (_secao == "material") RenderizarMaterial();
        else RenderizarPerdas();
    }

    private void RenderizarHoje()
    {
        var ordens = ServicoPerfisFirebase.OrdensFabrica;
        var ativas = ordens.Where(o => !o.Transferida).ToList();
        var totalPecas = ativas.Sum(o => o.Quantidade);
        var corte = ativas.Where(o => o.EtapaIndex == 0).Sum(o => o.Quantidade);
        var costura = ativas.Where(o => o.EtapaIndex == 1).Sum(o => o.Quantidade);
        var acab = ativas.Where(o => o.EtapaIndex >= 2).Sum(o => o.Quantidade);

        _corpo.Add(new Border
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
                    new HorizontalStackLayout
                    {
                        Spacing = 8,
                        Children =
                        {
                            new Label { Text = "PRODUÇÃO EM ANDAMENTO", FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve, VerticalOptions = LayoutOptions.Center },
                            TemaNexus.CriarSelo("Fábrica", "warn")
                        }
                    },
                    new Label { Text = $"{totalPecas} peças no chão da fábrica", FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                    new Label { Text = $"{ativas.Count} ordens ativas · Corte: {corte} · Costura: {costura} · Acabamento: {acab}", FontSize = 12.5, TextColor = TemaNexus.Suave }
                }
            }
        });

        _corpo.Add(new Border
        {
            BackgroundColor = TemaNexus.AvisoSuave,
            Stroke = TemaNexus.Aviso,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Padding = new Thickness(14, 10),
            Content = new Label { Text = "Atenção: 1 material abaixo do mínimo (Tecido Tactel Preto).", FontSize = 12.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Aviso }
        });

        _corpo.Add(new Label { Text = "PARA TERMINAR PRIMEIRO", FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve, Margin = new Thickness(2, 6, 0, -2) });

        foreach (var op in ativas.OrderByDescending(o => o.EtapaIndex).Take(3))
        {
            var etapaNome = Etapas[Math.Clamp(op.EtapaIndex, 0, Etapas.Length - 1)];
            var card = new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                Padding = 14,
                Content = new VerticalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        new Grid
                        {
                            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                            Children =
                            {
                                new Label { Text = $"{op.Codigo} · {op.ProdutoNome}", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                            }
                        },
                        new Label { Text = $"{op.Quantidade} peças · Etapa atual: {etapaNome} · {op.Responsavel}", FontSize = 12, TextColor = TemaNexus.Leve }
                    }
                }
            };
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => { _secao = "ordens"; Atualizar(); };
            card.GestureRecognizers.Add(tap);
            _corpo.Add(card);
        }
    }

    private void RenderizarOrdens()
    {
        if (ServicoPerfisFirebase.OrdensFabrica.Count == 0)
        {
            _corpo.Add(new Label
            {
                Text = "Nenhuma ordem de produção ainda. As ordens da fábrica ainda não vêm do Firebase para o celular.",
                TextColor = TemaNexus.Suave,
                FontSize = 13,
                Margin = new Thickness(4, 8)
            });
            return;
        }
        for (int i = 0; i < ServicoPerfisFirebase.OrdensFabrica.Count; i++)
        {
            var idx = i;
            var o = ServicoPerfisFirebase.OrdensFabrica[i];
            var etapaNome = o.Transferida ? "Transferida para a loja ✓" : Etapas[Math.Clamp(o.EtapaIndex, 0, Etapas.Length - 1)];
            var prog = o.Transferida ? 1.0 : (o.EtapaIndex + 1) / 4.0;

            var btnAvancar = new Button
            {
                Text = o.Transferida ? "Já enviada para a loja ✓" : (o.EtapaIndex >= 3 ? "Transferir para a loja →" : $"Avançar para {Etapas[o.EtapaIndex + 1]} →"),
                IsEnabled = !o.Transferida,
                BackgroundColor = o.Transferida ? TemaNexus.OkSuave : (o.EtapaIndex >= 3 ? TemaNexus.Ok : TemaNexus.Prim),
                TextColor = o.Transferida ? TemaNexus.Ok : Colors.White,
                CornerRadius = 9,
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 40
            };
            btnAvancar.Clicked += async (_, _) =>
            {
                await TemaNexus.AnimarToqueAsync(btnAvancar);
                var atual = ServicoPerfisFirebase.OrdensFabrica[idx];
                if (atual.EtapaIndex < 3)
                {
                    ServicoPerfisFirebase.OrdensFabrica[idx] = atual with { EtapaIndex = atual.EtapaIndex + 1 };
                    _toast($"{atual.Codigo} avançou para {Etapas[atual.EtapaIndex + 1]}!");
                }
                else
                {
                    ServicoPerfisFirebase.OrdensFabrica[idx] = atual with { Transferida = true };
                    _toast($"{atual.Codigo} transferida para o estoque da loja!");
                }
                Atualizar();
            };

            _corpo.Children.Add(new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(14, 13),
                Content = new VerticalStackLayout
                {
                    Spacing = 8,
                    Children =
                    {
                        new Label { Text = $"{o.Codigo} · {o.ProdutoNome}", FontSize = 14.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                        new Label { Text = $"Etapa: {etapaNome}", FontSize = 12.5, FontAttributes = FontAttributes.Bold, TextColor = o.Transferida ? TemaNexus.Ok : TemaNexus.Prim },
                        new ProgressBar { Progress = prog, ProgressColor = o.Transferida ? TemaNexus.Ok : TemaNexus.Prim, BackgroundColor = TemaNexus.Hover, HeightRequest = 7 },
                        btnAvancar
                    }
                }
            });
        }
    }

    private void RenderizarMaterial()
    {
        var materiais = new (string Nome, string Qtd, string Sit)[]
        {
            ("Malha Algodão 30.1 Branca", "42 kg (mín. 30 kg)", "ok"),
            ("Tactel Boardshort Azul", "14 m (mín. 20 m)", "aviso"),
            ("Moletom Felpado Preto", "38 kg (mín. 25 kg)", "ok"),
            ("Etiquetas Bordadas Life Surf", "180 un. (mín. 300 un.)", "perigo")
        };

        foreach (var (nome, qtd, sit) in materiais)
        {
            var g = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            g.Add(new VerticalStackLayout
            {
                Spacing = 2,
                Children =
                {
                    new Label { Text = nome, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                    new Label { Text = qtd, FontSize = 12, TextColor = TemaNexus.Leve }
                }
            }, 0, 0);
            g.Add(TemaNexus.CriarSelo(sit == "ok" ? "Ok" : sit == "aviso" ? "Acabando" : "Crítico", sit), 1, 0);

            _corpo.Children.Add(new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 12 },
                Padding = new Thickness(14, 12),
                Content = g
            });
        }
    }

    private void RenderizarPerdas()
    {
        var btnReg = new Button
        {
            Text = "+ Registrar perda de produção",
            BackgroundColor = TemaNexus.Aviso,
            TextColor = Colors.White,
            CornerRadius = 10,
            FontSize = 13.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 44
        };
        btnReg.Clicked += async (_, _) =>
        {
            var desc = await _prompt("Registrar perda", "Qual peça ou material foi perdido?", "");
            if (string.IsNullOrWhiteSpace(desc)) return;
            var mot = await _prompt("Motivo da perda", "Motivo (ex.: defeito de costura, mancha):", "Defeito de costura");
            _perdas.Insert(0, (desc.Trim(), string.IsNullOrWhiteSpace(mot) ? "Sem motivo" : mot.Trim(), DateTime.Now));
            Atualizar();
            _toast("Perda registrada!");
        };
        _corpo.Children.Add(btnReg);

        if (_perdas.Count == 0)
        {
            _corpo.Children.Add(new Label { Text = "Nenhuma perda registrada hoje.", FontSize = 13, TextColor = TemaNexus.Leve, HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(0, 18) });
            return;
        }

        foreach (var (desc, mot, hora) in _perdas)
        {
            _corpo.Children.Add(new Border
            {
                BackgroundColor = TemaNexus.AvisoSuave,
                Stroke = TemaNexus.Aviso,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(14, 10),
                Content = new VerticalStackLayout
                {
                    Spacing = 2,
                    Children =
                    {
                        new Label { Text = desc, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                        new Label { Text = $"{mot} · {hora:HH:mm}", FontSize = 12, TextColor = TemaNexus.Suave }
                    }
                }
            });
        }
    }
}
