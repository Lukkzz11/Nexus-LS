using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Views;

public sealed class InicioView : ContentView
{
    private readonly Action<double> _aoRolar;
    private readonly Action<string, string?> _irParaAba;
    private readonly Action _aoNovaVenda;
    private readonly Func<VendaMobile, Task> _aoEnviarPdf;
    private readonly Action? _aoTocarAtualizacao;

    private string _periodoAtual = "hoje";
    private decimal _valorExibido;
    private CancellationTokenSource? _animCts;

    private readonly ScrollView _scroll;
    private readonly VerticalStackLayout _conteudo;
    private readonly Border _bannerUpdate;
    private readonly Label _lblBannerUpdateTitulo;
    private readonly Label _lblRotuloPeriodo;
    private readonly Label _lblFaturamento;
    private readonly Label _lblDelta;
    private readonly Label _lblContra;
    private readonly Label _lblTicket;
    private readonly Label _lblPecas;
    private readonly Label _lblVendasQtd;
    private readonly Label _lblSemanaTot;
    private readonly Label _lblCaixaSaldo;
    private readonly Label _lblPendEstoque;
    private readonly Grid _graficoGrid;
    private readonly VerticalStackLayout _ultimasVendasStack;
    private readonly Border _painelPrincipal;
    private readonly Border _segPill;
    private readonly List<Button> _segBtns = [];
    private readonly Border _cardMeta;
    private readonly Label _lblMetaTitulo;
    private readonly Label _lblMetaPerc;
    private readonly BoxView _barraMeta;

    public InicioView(
        Action<double> aoRolar,
        Action<string, string?> irParaAba,
        Action aoNovaVenda,
        Func<VendaMobile, Task> aoEnviarPdf,
        Action? aoTocarAtualizacao = null)
    {
        _aoRolar = aoRolar;
        _irParaAba = irParaAba;
        _aoNovaVenda = aoNovaVenda;
        _aoEnviarPdf = aoEnviarPdf;
        _aoTocarAtualizacao = aoTocarAtualizacao;

        _lblBannerUpdateTitulo = new Label
        {
            Text = "Nova versão disponível",
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            TextColor = TemaNexus.Texto
        };
        var bannerGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 10
        };
        bannerGrid.Add(IconesNexus.CriarEmblema(IconesNexus.Baixar, Colors.White, TemaNexus.Prim, caixa: 34, icone: 17, raio: 9), 0, 0);
        bannerGrid.Add(new VerticalStackLayout
        {
            Spacing = 1,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                _lblBannerUpdateTitulo,
                new Label { Text = "Toque para atualizar o Nexus Mobile", FontSize = 11.5, TextColor = TemaNexus.Suave }
            }
        }, 1, 0);
        bannerGrid.Add(new Border
        {
            BackgroundColor = TemaNexus.Prim,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 99 },
            Padding = new Thickness(10, 5),
            VerticalOptions = LayoutOptions.Center,
            Content = new Label { Text = "Atualizar", FontSize = 11.5, FontAttributes = FontAttributes.Bold, TextColor = Colors.White }
        }, 2, 0);

        _bannerUpdate = new Border
        {
            IsVisible = false,
            BackgroundColor = TemaNexus.SelSuave,
            Stroke = TemaNexus.Prim,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Padding = new Thickness(12, 10),
            Content = bannerGrid
        };
        var tapUpdate = new TapGestureRecognizer();
        tapUpdate.Tapped += async (_, _) =>
        {
            await TemaNexus.AnimarToqueAsync(_bannerUpdate);
            _aoTocarAtualizacao?.Invoke();
        };
        _bannerUpdate.GestureRecognizers.Add(tapUpdate);

        var hora = DateTime.Now.Hour;
        var saudacao = (hora < 12 ? "Bom dia" : hora < 18 ? "Boa tarde" : "Boa noite") + ", Lucas";
        var dataTxt = DateTime.Now.ToString("dddd, d 'de' MMMM", DadosLocais.CulturaBr);
        dataTxt = char.ToUpper(dataTxt[0]) + dataTxt[1..];

        // Seletor segmentado (Hoje / 7 dias / Este mês)
        var segGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            },
            Padding = 3,
            HeightRequest = 42
        };

        _segPill = new Border
        {
            BackgroundColor = TemaNexus.Prim,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 6 },
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill
        };
        segGrid.Add(_segPill, 0, 0);

        var opcoes = new (string Chave, string Titulo)[]
        {
            ("hoje", "Hoje"),
            ("semana", "7 dias"),
            ("mes", "Este mês")
        };

        for (int i = 0; i < opcoes.Length; i++)
        {
            var idx = i;
            var chave = opcoes[i].Chave;
            var btn = new Button
            {
                Text = opcoes[i].Titulo,
                BackgroundColor = Colors.Transparent,
                TextColor = i == 0 ? Colors.White : TemaNexus.Suave,
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                Padding = 0,
                HeightRequest = 36
            };
            btn.Clicked += async (_, _) => await SelecionarPeriodoAsync(chave, idx);
            _segBtns.Add(btn);
            segGrid.Add(btn, i, 0);
        }

        var segBorder = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Content = segGrid
        };

        // Painel único do Nexus Hub (Vendas + Sub-métricas + Gráfico + Caixa)
        _lblRotuloPeriodo = new Label { Text = "Vendas de hoje", FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve };
        _lblFaturamento = new Label { TextColor = TemaNexus.Texto };
        _lblDelta = new Label { FontSize = 12.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Ok };
        _lblContra = new Label { FontSize = 12.5, TextColor = TemaNexus.Leve };

        _lblTicket = new Label { FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto };
        _lblPecas = new Label { FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto };
        _lblVendasQtd = new Label { FontSize = 11.5, TextColor = TemaNexus.Leve };
        _lblSemanaTot = new Label { FontSize = 12, TextColor = TemaNexus.Leve, FontAttributes = FontAttributes.Bold };
        _lblCaixaSaldo = new Label { FontSize = 12, TextColor = TemaNexus.Leve };

        _graficoGrid = new Grid
        {
            HeightRequest = 86,
            ColumnSpacing = 8,
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            }
        };

        var subMetricas = new Grid
        {
            BackgroundColor = TemaNexus.Cab,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(1), new ColumnDefinition(GridLength.Star) }
        };
        subMetricas.Add(new VerticalStackLayout
        {
            Padding = new Thickness(16, 12),
            Spacing = 2,
            Children =
            {
                new Label { Text = "Ticket médio", FontSize = 11.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve },
                _lblTicket,
                new Label { Text = "valor médio por venda", FontSize = 11, TextColor = TemaNexus.Leve }
            }
        }, 0, 0);
        subMetricas.Add(new BoxView { Color = TemaNexus.Borda, WidthRequest = 1 }, 1, 0);
        subMetricas.Add(new VerticalStackLayout
        {
            Padding = new Thickness(16, 12),
            Spacing = 2,
            Children =
            {
                new Label { Text = "Peças vendidas", FontSize = 11.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve },
                _lblPecas,
                _lblVendasQtd
            }
        }, 2, 0);

        var btnAbrirCaixa = new Button
        {
            Text = "Abrir caixa",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto,
            BorderColor = TemaNexus.BordaCampo,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 12.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 38,
            Padding = new Thickness(14, 0),
            VerticalOptions = LayoutOptions.Center
        };
        btnAbrirCaixa.Clicked += (_, _) => _irParaAba("vendas", null);

        var caixaGrid = new Grid
        {
            Padding = new Thickness(16, 14),
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        caixaGrid.Add(new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                new Label { Text = "Caixa do dia", FontSize = 11.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve },
                new HorizontalStackLayout { Children = { TemaNexus.CriarSelo("Caixa aberto", "ok") } },
                _lblCaixaSaldo
            }
        }, 0, 0);
        caixaGrid.Add(btnAbrirCaixa, 1, 0);

        var graficoCab = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        graficoCab.Add(new Label { Text = "Últimos 7 dias", FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve }, 0, 0);
        graficoCab.Add(_lblSemanaTot, 1, 0);

        _painelPrincipal = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Content = new VerticalStackLayout
            {
                Spacing = 0,
                Children =
                {
                    new VerticalStackLayout
                    {
                        Padding = new Thickness(16, 16, 16, 14),
                        Spacing = 4,
                        Children =
                        {
                            _lblRotuloPeriodo,
                            _lblFaturamento,
                            new HorizontalStackLayout { Spacing = 8, Children = { _lblDelta, _lblContra } }
                        }
                    },
                    new BoxView { HeightRequest = 1, Color = TemaNexus.Borda },
                    subMetricas,
                    new BoxView { HeightRequest = 1, Color = TemaNexus.Borda },
                    new VerticalStackLayout
                    {
                        Padding = new Thickness(16, 14),
                        Spacing = 10,
                        Children = { graficoCab, _graficoGrid }
                    },
                    new BoxView { HeightRequest = 1, Color = TemaNexus.Borda },
                    caixaGrid
                }
            }
        };

        // Botão principal (Von Restorff + Lei de Fitts, azul Hub sólido)
        var btnNovaVenda = new Button
        {
            Text = "+ Nova venda rápida (e enviar PDF)",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            CornerRadius = 8,
            HeightRequest = 48
        };
        btnNovaVenda.Clicked += async (_, _) =>
        {
            await TemaNexus.AnimarToqueAsync(btnNovaVenda);
            _aoNovaVenda();
        };

        // Painel unificado "Atenção na loja" (sem dados fictícios)
        _lblPendEstoque = new Label { FontSize = 12, TextColor = TemaNexus.Suave };
        var painelAtencao = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Content = new VerticalStackLayout
            {
                Spacing = 0,
                Children =
                {
                    CriarLinhaPendencia("Estoque da loja", _lblPendEstoque, TemaNexus.Aviso, () => _irParaAba("estoque", "atencao")),
                    new BoxView { HeightRequest = 1, Color = TemaNexus.Borda },
                    CriarLinhaPendencia("Documentos e Relatórios",
                        new Label { Text = "Central de Documentos + PDFs oficiais do Nexus", FontSize = 12, TextColor = TemaNexus.Suave },
                        TemaNexus.Prim, () => _irParaAba("docs", null))
                }
            }
        };

        var cabUltimas = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        cabUltimas.Add(new Label { Text = "Últimas vendas", FontSize = 14.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, VerticalOptions = LayoutOptions.Center }, 0, 0);
        var btnVerTodas = new Button
        {
            Text = "Ver todas",
            BackgroundColor = Colors.Transparent,
            TextColor = TemaNexus.Prim,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            Padding = new Thickness(6, 0),
            HeightRequest = 32
        };
        btnVerTodas.Clicked += (_, _) => _irParaAba("vendas", null);
        cabUltimas.Add(btnVerTodas, 1, 0);

        _ultimasVendasStack = new VerticalStackLayout { Spacing = 8 };

        var saudacaoGrid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 8
        };
        saudacaoGrid.Add(new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = saudacao, FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                new Label { Text = dataTxt, FontSize = 12.5, TextColor = TemaNexus.Leve }
            }
        }, 0, 0);
        saudacaoGrid.Add(new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 6 },
            Padding = new Thickness(8, 3),
            VerticalOptions = LayoutOptions.Center,
            Content = new Label { Text = $"v{AppInfo.Current.VersionString}", FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve }
        }, 1, 0);

        _lblMetaTitulo = new Label { FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto };
        _lblMetaPerc = new Label { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Prim };
        _barraMeta = new BoxView { HeightRequest = 8, CornerRadius = 4, Color = TemaNexus.Prim, HorizontalOptions = LayoutOptions.Start, WidthRequest = 40 };

        var metaHeader = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        metaHeader.Add(_lblMetaTitulo, 0, 0);
        metaHeader.Add(_lblMetaPerc, 1, 0);

        _cardMeta = new Border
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
                    new Label { Text = "META DO MÊS", FontSize = 10.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve },
                    metaHeader,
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

        _conteudo = new VerticalStackLayout
        {
            Padding = new Thickness(16, 14, 16, 28),
            Spacing = 14,
            Children =
            {
                _bannerUpdate,
                saudacaoGrid,
                segBorder,
                _painelPrincipal,
                _cardMeta,
                btnNovaVenda,
                new Label { Text = "Atenção na loja", FontSize = 14.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, Margin = new Thickness(0, 2, 0, -4) },
                painelAtencao,
                cabUltimas,
                _ultimasVendasStack
            }
        };

        _scroll = new ScrollView { Content = _conteudo };
        _scroll.Scrolled += (_, e) => _aoRolar(e.ScrollY);
        Content = _scroll;

        Atualizar(animarNumero: false);
    }

    private static Grid CriarLinhaPendencia(string titulo, Label subtitulo, Color corSinal, Action aoTocar)
    {
        var row = new Grid
        {
            Padding = new Thickness(12, 11, 14, 11),
            ColumnDefinitions =
            {
                new ColumnDefinition(3),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 11
        };
        row.Add(new BoxView { Color = corSinal, WidthRequest = 3, CornerRadius = 2 }, 0, 0);
        row.Add(new VerticalStackLayout
        {
            Spacing = 2,
            Children =
            {
                new Label { Text = titulo, FontSize = 13.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                subtitulo
            }
        }, 1, 0);
        row.Add(new Label { Text = "→", FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve, VerticalOptions = LayoutOptions.Center }, 2, 0);

        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => aoTocar();
        row.GestureRecognizers.Add(tap);
        return row;
    }

    private async Task SelecionarPeriodoAsync(string chave, int indice)
    {
        if (_periodoAtual == chave) return;
        _periodoAtual = chave;

        for (int i = 0; i < _segBtns.Count; i++)
            _segBtns[i].TextColor = i == indice ? Colors.White : TemaNexus.Suave;

        // Move o pill com efeito elástico (<= 260 ms)
        var largura = _segPill.Width > 0 ? _segPill.Width : 108;
        _ = _segPill.TranslateToAsync(indice * largura, 0, 240, Easing.SpringOut);

        // Micro tela esqueleto (fade rápido) antes de rolar os números
        await _painelPrincipal.FadeToAsync(0.45, 110, Easing.CubicOut);
        Atualizar(animarNumero: true);
        await _painelPrincipal.FadeToAsync(1, 180, Easing.CubicOut);
    }

    public void Atualizar(bool animarNumero = true)
    {
        var d = DadosLocais.Periodos[_periodoAtual];
        _lblRotuloPeriodo.Text = d.Rotulo;

        if (animarNumero)
            _ = RolarFaturamentoAsync(d.Faturamento);
        else
        {
            _valorExibido = d.Faturamento;
            AplicarTextoFaturamento(d.Faturamento);
        }

        var varia = d.PeriodoAnterior > 0 ? ((d.Faturamento - d.PeriodoAnterior) / d.PeriodoAnterior) * 100m : 0m;
        _lblDelta.TextColor = varia >= 0 ? TemaNexus.Ok : TemaNexus.Perigo;
        _lblDelta.Text = $"{(varia >= 0 ? "▲" : "▼")} {Math.Abs(varia):0.0}%";
        _lblContra.Text = $"contra período anterior ({DadosLocais.FormatarMoeda(d.PeriodoAnterior)})";

        var ticket = d.QuantidadeVendas > 0 ? d.Faturamento / d.QuantidadeVendas : 0m;
        _lblTicket.Text = DadosLocais.FormatarMoeda(ticket);
        _lblPecas.Text = $"{d.Pecas} peças";
        _lblVendasQtd.Text = $"{d.QuantidadeVendas} vendas";
        _lblSemanaTot.Text = $"{DadosLocais.FormatarMoeda(d.TotalGrafico)} no período";
        _lblCaixaSaldo.Text = DadosLocais.UsandoDadosReais
            ? $"entradas hoje · {DadosLocais.FormatarMoeda(d.SaldoCaixa)}"
            : "conecte ao Firebase para carregar";

        // Gráfico de barras sóbrio
        _graficoGrid.Children.Clear();
        var maxV = Math.Max(1m, d.Barras.Max(b => b.Valor));
        for (int i = 0; i < d.Barras.Count && i < 7; i++)
        {
            var b = d.Barras[i];
            var altura = Math.Max(8, (double)(b.Valor / maxV) * 46.0);
            var curto = b.Valor >= 1000m ? $"{(b.Valor / 1000m):0.0}k" : $"{b.Valor:0}";

            var col = new VerticalStackLayout
            {
                VerticalOptions = LayoutOptions.End,
                HorizontalOptions = LayoutOptions.Fill,
                Spacing = 4,
                Children =
                {
                    new Label { Text = curto, FontSize = 9.5, TextColor = TemaNexus.Leve, HorizontalTextAlignment = TextAlignment.Center },
                    new BoxView
                    {
                        HeightRequest = altura,
                        CornerRadius = new CornerRadius(4, 4, 2, 2),
                        Color = b.Pico ? TemaNexus.Prim : TemaNexus.Sel
                    },
                    new Label
                    {
                        Text = b.Dia,
                        FontSize = 10.5,
                        FontAttributes = b.Pico ? FontAttributes.Bold : FontAttributes.None,
                        TextColor = b.Pico ? TemaNexus.Prim : TemaNexus.Leve,
                        HorizontalTextAlignment = TextAlignment.Center
                    }
                }
            };
            _graficoGrid.Add(col, i, 0);
        }

        // Meta do mês (só Administrador e Gerente)
        var mostrarMeta = SessaoUsuario.Tem(PermissaoApp.Relatorios);
        _cardMeta.IsVisible = mostrarMeta;
        if (mostrarMeta)
        {
            var inicioMes = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            var totalMes = DadosLocais.Vendas.Where(v => v.DataHora.Date >= inicioMes).Sum(v => v.Total);
            var meta = Math.Max(1m, AjustesApp.MetaMensal);
            var perc = Math.Min(100, (int)Math.Round(totalMes / meta * 100m));
            _lblMetaTitulo.Text = AjustesApp.OcultarValores
                ? "Valores ocultos"
                : $"{DadosLocais.FormatarMoeda(totalMes)} de {DadosLocais.FormatarMoeda(meta)}";
            _lblMetaPerc.Text = $"{perc}%";
            _barraMeta.WidthRequest = Math.Max(14, perc * 2.8);
            _ = AnimacoesNexus.AnimarBarraAsync(_barraMeta);
        }

        if (AjustesApp.OcultarValores)
        {
            _lblFaturamento.Text = "R$ •••••";
            _lblTicket.Text = "••••";
            _lblCaixaSaldo.Text = "Valores ocultos";
        }

        // Pendência de estoque
        if (!DadosLocais.UsandoDadosReais && DadosLocais.Produtos.Count == 0)
        {
            _lblPendEstoque.Text = "Conecte ao Firebase para carregar o estoque";
        }
        else
        {
            var nAtencao = DadosLocais.Produtos.Count(p => p.ObterSituacao().PrecisaAtencao);
            var nBaixo = DadosLocais.Produtos.Count(p => p.EstoqueTotal < p.EstoqueMinimo);
            _lblPendEstoque.Text = nAtencao > 0
                ? $"{nAtencao} produtos precisam de atenção · {nBaixo} acabando ou esgotados"
                : $"{DadosLocais.Produtos.Count} produtos em dia";
        }

        // Últimas 3 vendas
        _ultimasVendasStack.Children.Clear();
        if (DadosLocais.Vendas.Count == 0)
        {
            _ultimasVendasStack.Children.Add(new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(14, 16),
                Content = new Label
                {
                    Text = DadosLocais.UsandoDadosReais
                        ? "Nenhuma venda registrada ainda."
                        : "Toque em Firebase no topo direito para conectar e receber as vendas da loja.",
                    FontSize = 13,
                    TextColor = TemaNexus.Leve,
                    HorizontalTextAlignment = TextAlignment.Center
                }
            });
            return;
        }
        foreach (var v in DadosLocais.Vendas.Take(3))
        {
            var grid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Auto),
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto)
                },
                ColumnSpacing = 10
            };
            grid.Add(IconesNexus.CriarEmblema(IconesNexus.ParaPagamento(v.FormaPagamento), TemaNexus.Prim, TemaNexus.SelSuave, caixa: 34, icone: 16, raio: 9), 0, 0);
            grid.Add(new VerticalStackLayout
            {
                Spacing = 2,
                Children =
                {
                    new Label { Text = $"#{v.Id} · {v.Cliente}", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                    new Label { Text = $"{v.FormaPagamento} · {v.Hora} · {v.Origem}", FontSize = 12, TextColor = TemaNexus.Leve }
                }
            }, 1, 0);
            grid.Add(new VerticalStackLayout
            {
                Spacing = 2,
                HorizontalOptions = LayoutOptions.End,
                Children =
                {
                    new Label { Text = DadosLocais.FormatarMoeda(v.Total), FontSize = 14.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, HorizontalTextAlignment = TextAlignment.End },
                    new Label { Text = "Enviar PDF →", FontSize = 11.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Prim, HorizontalTextAlignment = TextAlignment.End }
                }
            }, 2, 0);

            var card = new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(14, 12),
                Content = grid
            };
            var tap = new TapGestureRecognizer();
            var vendaLocal = v;
            tap.Tapped += async (_, _) =>
            {
                await TemaNexus.AnimarToqueAsync(card);
                await _aoEnviarPdf(vendaLocal);
            };
            card.GestureRecognizers.Add(tap);
            _ultimasVendasStack.Children.Add(card);
        }
    }

    private void AplicarTextoFaturamento(decimal valor)
    {
        var texto = DadosLocais.FormatarMoeda(valor);
        var idx = texto.LastIndexOf(',');
        var fs = new FormattedString();
        if (idx > 0)
        {
            fs.Spans.Add(new Span { Text = texto[..idx], FontSize = 31, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto });
            fs.Spans.Add(new Span { Text = texto[idx..], FontSize = 19, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Suave });
        }
        else
        {
            fs.Spans.Add(new Span { Text = texto, FontSize = 31, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto });
        }
        _lblFaturamento.FormattedText = fs;
    }

    private async Task RolarFaturamentoAsync(decimal destino)
    {
        _animCts?.Cancel();
        _animCts = new CancellationTokenSource();
        var ct = _animCts.Token;

        var inicio = _valorExibido;
        const int passos = 14;
        for (int i = 1; i <= passos; i++)
        {
            if (ct.IsCancellationRequested) return;
            var p = (double)i / passos;
            var ease = 1.0 - Math.Pow(1.0 - p, 3);
            var atual = inicio + (decimal)((double)(destino - inicio) * ease);
            AplicarTextoFaturamento(atual);
            await Task.Delay(20, ct).ContinueWith(_ => { }, TaskScheduler.Default);
        }
        _valorExibido = destino;
        AplicarTextoFaturamento(destino);
    }

    public async void MostrarBannerAtualizacao(string versaoNova)
    {
        _lblBannerUpdateTitulo.Text = $"Nova versão disponível (v{versaoNova})";
        _bannerUpdate.Opacity = 0;
        _bannerUpdate.TranslationY = -8;
        _bannerUpdate.IsVisible = true;
        await Task.WhenAll(
            _bannerUpdate.FadeToAsync(1, 220, Easing.CubicOut),
            _bannerUpdate.TranslateToAsync(0, 0, 240, Easing.SpringOut));
    }

    public void VoltarAoTopo() => _ = _scroll.ScrollToAsync(0, 0, false);
}
