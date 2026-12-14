using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Views;

/// <summary>
/// Tela de Ajustes redesenhada no padrão moderno do Nexus Hub:
/// - Cartão de Conta ERP no topo com status e ações limpas
/// - Linhas clicáveis com seta discreta (sem botões quadrados espremendo o texto)
/// - Dados de Pix/Loja/Operador compactos (edita sob demanda ao tocar, sem abrir teclado ao rolar)
/// </summary>
public sealed class AjustesView : ContentView
{
    private readonly Func<Task> _aoConectarErp;
    private readonly Func<Task> _aoSincronizarAgora;
    private readonly Action _aoTestarDigital;
    private readonly Func<Task> _aoProcurarAtualizacao;
    private readonly Func<string, string, string, Task<string?>> _aoEditarTexto;

    private readonly Border _contaIcone;
    private readonly Label _lblContaStatus;
    private readonly Label _lblContaSub;
    private readonly Border _seloConta;
    private readonly Label _lblSeloConta;
    private readonly Grid _acoesConectado;
    private readonly Button _btnEntrarPrincipal;

    private readonly Label _lblValorPix;
    private readonly Label _lblValorCidade;
    private readonly Label _lblValorOperador;

    private readonly Border _seloUpdate;
    private readonly Label _lblSeloUpdate;

    public AjustesView(
        Func<Task> aoConectarErp,
        Func<Task> aoSincronizarAgora,
        Action aoTestarDigital,
        Func<Task> aoProcurarAtualizacao,
        Func<string, string, string, Task<string?>> aoEditarTexto)
    {
        _aoConectarErp = aoConectarErp;
        _aoSincronizarAgora = aoSincronizarAgora;
        _aoTestarDigital = aoTestarDigital;
        _aoProcurarAtualizacao = aoProcurarAtualizacao;
        _aoEditarTexto = aoEditarTexto;

        // ==================== 1. CARTÃO DA CONTA ERP ====================
        _contaIcone = IconesNexus.CriarEmblema(IconesNexus.Nuvem, TemaNexus.Prim, TemaNexus.SelSuave, TemaNexus.Sel, caixa: 44, icone: 21, raio: 12);
        _lblContaStatus = new Label { FontSize = 15.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, LineBreakMode = LineBreakMode.TailTruncation };
        _lblContaSub = new Label { FontSize = 12, TextColor = TemaNexus.Leve, LineBreakMode = LineBreakMode.TailTruncation };

        _lblSeloConta = new Label { FontSize = 11, FontAttributes = FontAttributes.Bold };
        _seloConta = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 99 },
            Padding = new Thickness(9, 3),
            VerticalOptions = LayoutOptions.Start,
            Content = _lblSeloConta
        };

        var contaTopo = new Grid
        {
            Padding = new Thickness(16, 15),
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 12
        };
        contaTopo.Add(_contaIcone, 0, 0);
        contaTopo.Add(new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children = { _lblContaStatus, _lblContaSub }
        }, 1, 0);
        contaTopo.Add(_seloConta, 2, 0);

        var btnSync = new Button
        {
            Text = "Sincronizar",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 9,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 40
        };
        btnSync.Clicked += async (_, _) =>
        {
            await TemaNexus.AnimarToqueAsync(btnSync);
            await _aoSincronizarAgora();
        };

        var btnTrocar = new Button
        {
            Text = "Trocar conta",
            BackgroundColor = TemaNexus.Cab,
            TextColor = TemaNexus.Texto,
            BorderColor = TemaNexus.BordaCampo,
            BorderWidth = 1,
            CornerRadius = 9,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 40
        };
        btnTrocar.Clicked += async (_, _) =>
        {
            await TemaNexus.AnimarToqueAsync(btnTrocar);
            await _aoConectarErp();
        };

        _acoesConectado = new Grid
        {
            Padding = new Thickness(14, 12),
            ColumnSpacing = 10,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }
        };
        _acoesConectado.Add(btnSync, 0, 0);
        _acoesConectado.Add(btnTrocar, 1, 0);

        _btnEntrarPrincipal = new Button
        {
            Text = "Entrar no ERP da loja",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 9,
            FontSize = 13.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 42,
            Margin = new Thickness(14, 12)
        };
        _btnEntrarPrincipal.Clicked += async (_, _) =>
        {
            await TemaNexus.AnimarToqueAsync(_btnEntrarPrincipal);
            await _aoConectarErp();
        };

        var cardConta = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            Content = new VerticalStackLayout
            {
                Spacing = 0,
                Children =
                {
                    contaTopo,
                    new BoxView { HeightRequest = 1, Color = TemaNexus.Borda },
                    _acoesConectado,
                    _btnEntrarPrincipal
                }
            }
        };

        // ==================== 2. SEGURANÇA E AVISOS ====================
        var swDigital = new Switch { IsToggled = AjustesApp.ExigirDigital, OnColor = TemaNexus.Prim, VerticalOptions = LayoutOptions.Center };
        swDigital.Toggled += (_, e) => AjustesApp.ExigirDigital = e.Value;

        var swNotif = new Switch { IsToggled = AjustesApp.NotificarVendas, OnColor = TemaNexus.Prim, VerticalOptions = LayoutOptions.Center };
        swNotif.Toggled += (_, e) => AjustesApp.NotificarVendas = e.Value;

        var swTemaEscuro = new Switch { IsToggled = AjustesApp.TemaEscuro, OnColor = TemaNexus.Prim, VerticalOptions = LayoutOptions.Center };
        swTemaEscuro.Toggled += (_, e) =>
        {
            if (AjustesApp.TemaEscuro == e.Value) return;
            AjustesApp.TemaEscuro = e.Value;
            App.AplicarTemaERecarregar();
        };

        var grupoSeguranca = CriarGrupo("SEGURANÇA E APARÊNCIA",
            CriarLinhaSwitch(
                IconesNexus.CriarEmblema(IconesNexus.Digital, TemaNexus.Prim, TemaNexus.SelSuave, TemaNexus.Sel),
                "Pedir digital ao abrir",
                "Exige biometria ou senha do celular",
                swDigital),
            CriarLinhaAcao(
                IconesNexus.CriarEmblema(IconesNexus.Cadeado, TemaNexus.Suave, TemaNexus.Cab, TemaNexus.Borda),
                "Testar bloqueio agora",
                "Ver como a tela de digital aparece",
                null,
                () => { _aoTestarDigital(); return Task.CompletedTask; }),
            CriarLinhaSwitch(
                IconesNexus.CriarEmblema(IconesNexus.Sino, TemaNexus.Suave, TemaNexus.Cab, TemaNexus.Borda),
                "Avisar nova venda",
                "Notifica quando sair venda no Nexus PC",
                swNotif),
            CriarLinhaSwitch(
                IconesNexus.CriarEmblema(IconesNexus.Lua, TemaNexus.Suave, TemaNexus.Cab, TemaNexus.Borda),
                "Tema escuro",
                "Visual sóbrio do Nexus Hub à noite",
                swTemaEscuro));

        // ==================== 3. PIX E VENDA NO CELULAR ====================
        _lblValorPix = CriarLabelValor();
        _lblValorCidade = CriarLabelValor();
        _lblValorOperador = CriarLabelValor();

        var grupoLoja = CriarGrupo("PIX E VENDA NO CELULAR",
            CriarLinhaAcao(
                IconesNexus.CriarEmblema(IconesNexus.Pix, TemaNexus.Prim, TemaNexus.SelSuave, TemaNexus.Sel),
                "Chave Pix da loja",
                "CPF sem pontos, e-mail ou chave aleatória",
                _lblValorPix,
                async () =>
                {
                    var novo = await _aoEditarTexto("Chave Pix da loja", "Digite o CPF (só números), e-mail ou chave Pix:", AjustesApp.ChavePix);
                    if (novo is not null) { AjustesApp.ChavePix = novo; AtualizarValoresLoja(); }
                }),
            CriarLinhaAcao(
                IconesNexus.CriarEmblema(IconesNexus.Inicio, TemaNexus.Suave, TemaNexus.Cab, TemaNexus.Borda),
                "Cidade no QR do Pix",
                "Aparece para o cliente ao pagar com Pix",
                _lblValorCidade,
                async () =>
                {
                    var novo = await _aoEditarTexto("Cidade da loja", "Cidade que aparece no QR Code do Pix:", AjustesApp.CidadeLoja);
                    if (novo is not null) { AjustesApp.CidadeLoja = novo; AtualizarValoresLoja(); }
                }),
            CriarLinhaAcao(
                IconesNexus.CriarEmblema(IconesNexus.Etiqueta, TemaNexus.Suave, TemaNexus.Cab, TemaNexus.Borda),
                "Nome do operador",
                "Identifica quem registrou a venda no celular",
                _lblValorOperador,
                async () =>
                {
                    var novo = await _aoEditarTexto("Nome do operador", "Nome de quem vende por este celular:", AjustesApp.Operador);
                    if (novo is not null) { AjustesApp.Operador = novo; AtualizarValoresLoja(); }
                }));

        // ==================== 4. APLICATIVO ====================
        _lblSeloUpdate = new Label
        {
            Text = $"v{AppInfo.Current.VersionString}",
            FontSize = 11.5,
            FontAttributes = FontAttributes.Bold,
            TextColor = TemaNexus.Leve
        };
        _seloUpdate = new Border
        {
            BackgroundColor = TemaNexus.Cab,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 99 },
            Padding = new Thickness(9, 3),
            VerticalOptions = LayoutOptions.Center,
            Content = _lblSeloUpdate
        };

        var grupoApp = CriarGrupo("APLICATIVO",
            CriarLinhaAcao(
                IconesNexus.CriarEmblema(IconesNexus.Baixar, TemaNexus.Prim, TemaNexus.SelSuave, TemaNexus.Sel),
                "Atualização do Nexus Mobile",
                "Verificar e instalar versão nova pelo GitHub",
                _seloUpdate,
                _aoProcurarAtualizacao));

        var rodape = new Label
        {
            Text = $"Nexus Mobile v{AppInfo.Current.VersionString} · Life Surf",
            FontSize = 11.5,
            TextColor = TemaNexus.Leve,
            HorizontalTextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 6, 0, 8)
        };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(16, 14, 16, 24),
                Spacing = 14,
                Children =
                {
                    new VerticalStackLayout
                    {
                        Spacing = 2,
                        Children =
                        {
                            new Label { Text = "Ajustes", FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                            new Label { Text = "Conta da loja, segurança, Pix e atualizações", FontSize = 12.5, TextColor = TemaNexus.Leve }
                        }
                    },
                    cardConta,
                    grupoSeguranca,
                    grupoLoja,
                    grupoApp,
                    rodape
                }
            }
        };

        Atualizar();
    }

    public void MarcarAtualizacaoDisponivel(string versaoNova)
    {
        _lblSeloUpdate.Text = $"v{versaoNova}";
        _lblSeloUpdate.TextColor = Colors.White;
        _seloUpdate.BackgroundColor = TemaNexus.Prim;
        _seloUpdate.Stroke = Colors.Transparent;
    }

    public void Atualizar()
    {
        if (NuvemDaLoja.Entrou)
        {
            _contaIcone.BackgroundColor = TemaNexus.OkSuave;
            _contaIcone.Stroke = Colors.Transparent;
            if (_contaIcone.Content is Microsoft.Maui.Controls.Shapes.Path p) p.Stroke = new SolidColorBrush(TemaNexus.Ok);

            _lblContaStatus.Text = "ERP PDV Life";
            var hora = DadosLocais.UltimaSincronizacao?.ToString("HH:mm") ?? "agora";
            _lblContaSub.Text = $"{NuvemDaLoja.Email} · {hora}";
            _lblSeloConta.Text = "Ativo";
            _lblSeloConta.TextColor = TemaNexus.Ok;
            _seloConta.BackgroundColor = TemaNexus.OkSuave;
            _acoesConectado.IsVisible = true;
            _btnEntrarPrincipal.IsVisible = false;
        }
        else
        {
            _contaIcone.BackgroundColor = TemaNexus.SelSuave;
            _contaIcone.Stroke = TemaNexus.Sel;
            if (_contaIcone.Content is Microsoft.Maui.Controls.Shapes.Path p) p.Stroke = new SolidColorBrush(TemaNexus.Prim);

            _lblContaStatus.Text = "Conta da loja";
            _lblContaSub.Text = "Entre para sincronizar vendas e estoque";
            _lblSeloConta.Text = "Off";
            _lblSeloConta.TextColor = TemaNexus.Aviso;
            _seloConta.BackgroundColor = TemaNexus.AvisoSuave;
            _acoesConectado.IsVisible = false;
            _btnEntrarPrincipal.IsVisible = true;
        }

        AtualizarValoresLoja();
    }

    private void AtualizarValoresLoja()
    {
        _lblValorPix.Text = string.IsNullOrWhiteSpace(AjustesApp.ChavePix) ? "Definir" : AjustesApp.ChavePix;
        _lblValorCidade.Text = string.IsNullOrWhiteSpace(AjustesApp.CidadeLoja) ? "Brasil" : AjustesApp.CidadeLoja;
        _lblValorOperador.Text = string.IsNullOrWhiteSpace(AjustesApp.Operador) ? "Celular" : AjustesApp.Operador;
    }

    private static Label CriarLabelValor() => new()
    {
        FontSize = 12.5,
        FontAttributes = FontAttributes.Bold,
        TextColor = TemaNexus.Prim,
        HorizontalTextAlignment = TextAlignment.End,
        VerticalOptions = LayoutOptions.Center,
        LineBreakMode = LineBreakMode.TailTruncation,
        MaximumWidthRequest = 118
    };

    private static Grid CriarLinhaSwitch(View icone, string titulo, string sub, Switch sw)
    {
        var g = new Grid
        {
            Padding = new Thickness(14, 13),
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 12
        };
        g.Add(icone, 0, 0);
        g.Add(new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = titulo, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                new Label { Text = sub, FontSize = 12, TextColor = TemaNexus.Leve }
            }
        }, 1, 0);
        g.Add(sw, 2, 0);
        return g;
    }

    private static Grid CriarLinhaAcao(View icone, string titulo, string sub, View? detalheDireita, Func<Task> aoTocar)
    {
        var direita = new HorizontalStackLayout
        {
            Spacing = 6,
            VerticalOptions = LayoutOptions.Center
        };
        if (detalheDireita is not null) direita.Children.Add(detalheDireita);
        direita.Children.Add(new Label
        {
            Text = "›",
            FontSize = 20,
            FontAttributes = FontAttributes.Bold,
            TextColor = TemaNexus.Leve,
            VerticalOptions = LayoutOptions.Center,
            Margin = new Thickness(0, -2, 0, 0)
        });

        var g = new Grid
        {
            Padding = new Thickness(14, 13),
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 12
        };
        g.Add(icone, 0, 0);
        g.Add(new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = titulo, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                new Label { Text = sub, FontSize = 12, TextColor = TemaNexus.Leve }
            }
        }, 1, 0);
        g.Add(direita, 2, 0);

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            await TemaNexus.AnimarToqueAsync(g);
            await aoTocar();
        };
        g.GestureRecognizers.Add(tap);
        return g;
    }

    private static VerticalStackLayout CriarGrupo(string titulo, params View[] linhas)
    {
        var cardStack = new VerticalStackLayout { Spacing = 0 };
        for (int i = 0; i < linhas.Length; i++)
        {
            if (i > 0)
                cardStack.Children.Add(new BoxView { HeightRequest = 1, Color = TemaNexus.Borda, Margin = new Thickness(60, 0, 0, 0) });
            cardStack.Children.Add(linhas[i]);
        }

        return new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                new Label
                {
                    Text = titulo,
                    FontSize = 11.5,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = TemaNexus.Leve,
                    Margin = new Thickness(4, 0, 0, 0)
                },
                new Border
                {
                    BackgroundColor = TemaNexus.Painel,
                    Stroke = TemaNexus.Borda,
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 14 },
                    Content = cardStack
                }
            }
        };
    }
}
