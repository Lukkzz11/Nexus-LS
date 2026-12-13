using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Views;

/// <summary>
/// Tela de Ajustes / Configurações do Nexus Mobile:
/// Conta ERP PDV Life (Firebase), Bloqueio por digital, Notificações e Atualização.
/// </summary>
public sealed class AjustesView : ContentView
{
    private readonly Func<Task> _aoConectarErp;
    private readonly Func<Task> _aoSincronizarAgora;
    private readonly Action _aoTestarDigital;
    private readonly Func<Task> _aoProcurarAtualizacao;

    private readonly Label _lblContaStatus;
    private readonly Label _lblContaSub;

    public AjustesView(
        Func<Task> aoConectarErp,
        Func<Task> aoSincronizarAgora,
        Action aoTestarDigital,
        Func<Task> aoProcurarAtualizacao)
    {
        _aoConectarErp = aoConectarErp;
        _aoSincronizarAgora = aoSincronizarAgora;
        _aoTestarDigital = aoTestarDigital;
        _aoProcurarAtualizacao = aoProcurarAtualizacao;

        _lblContaStatus = new Label { FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto };
        _lblContaSub = new Label { FontSize = 12, TextColor = TemaNexus.Leve };

        var btnConta = CriarBotaoSecundario("Entrar / Trocar");
        btnConta.Clicked += async (_, _) => await _aoConectarErp();

        var btnSync = CriarBotaoSecundario("Sincronizar");
        btnSync.Clicked += async (_, _) => await _aoSincronizarAgora();

        var swDigital = new Switch { IsToggled = AjustesApp.ExigirDigital, OnColor = TemaNexus.Prim };
        swDigital.Toggled += (_, e) => AjustesApp.ExigirDigital = e.Value;

        var btnTestarDig = CriarBotaoSecundario("Testar");
        btnTestarDig.Clicked += (_, _) => _aoTestarDigital();

        var swNotif = new Switch { IsToggled = AjustesApp.NotificarVendas, OnColor = TemaNexus.Prim };
        swNotif.Toggled += (_, e) => AjustesApp.NotificarVendas = e.Value;

        var entryChavePix = new Entry
        {
            Text = AjustesApp.ChavePix,
            Placeholder = "CPF (só números), e-mail ou chave aleatória",
            BackgroundColor = TemaNexus.Cab,
            TextColor = TemaNexus.Texto,
            PlaceholderColor = TemaNexus.Leve,
            FontSize = 13.5,
            HeightRequest = 40
        };
        entryChavePix.TextChanged += (_, e) => AjustesApp.ChavePix = e.NewTextValue ?? "";

        var entryCidade = new Entry
        {
            Text = AjustesApp.CidadeLoja,
            Placeholder = "Cidade da loja (vai no QR do Pix)",
            BackgroundColor = TemaNexus.Cab,
            TextColor = TemaNexus.Texto,
            PlaceholderColor = TemaNexus.Leve,
            FontSize = 13.5,
            HeightRequest = 40
        };
        entryCidade.TextChanged += (_, e) => AjustesApp.CidadeLoja = e.NewTextValue ?? "Brasil";

        var entryOperador = new Entry
        {
            Text = AjustesApp.Operador,
            Placeholder = "Nome de quem vende no celular",
            BackgroundColor = TemaNexus.Cab,
            TextColor = TemaNexus.Texto,
            PlaceholderColor = TemaNexus.Leve,
            FontSize = 13.5,
            HeightRequest = 40
        };
        entryOperador.TextChanged += (_, e) => AjustesApp.Operador = e.NewTextValue ?? "Celular";

        var btnUpdate = CriarBotaoSecundario("Procurar");
        btnUpdate.Clicked += async (_, _) => await _aoProcurarAtualizacao();

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(16, 12, 16, 24),
                Spacing = 14,
                Children =
                {
                    new VerticalStackLayout
                    {
                        Spacing = 2,
                        Children =
                        {
                            new Label { Text = "Ajustes", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                            new Label { Text = "Segurança, conta do ERP, notificações e atualizações", FontSize = 12, TextColor = TemaNexus.Leve }
                        }
                    },

                    CriarGrupo("Conta do ERP PDV Life (Firebase)",
                        CriarLinha(
                            IconesNexus.CriarEmblema(IconesNexus.Nuvem, TemaNexus.Ok, TemaNexus.OkSuave),
                            _lblContaStatus, _lblContaSub, btnConta),
                        CriarLinha(
                            IconesNexus.CriarEmblema(IconesNexus.Sincronizar, TemaNexus.Suave, TemaNexus.Cab, TemaNexus.Borda),
                            new Label { Text = "Sincronizar agora", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                            new Label { Text = "Puxa vendas e estoque do ERP (somente leitura)", FontSize = 12, TextColor = TemaNexus.Leve },
                            btnSync)),

                    CriarGrupo("Segurança",
                        CriarLinha(
                            IconesNexus.CriarEmblema(IconesNexus.Digital, TemaNexus.Prim, TemaNexus.SelSuave, TemaNexus.Sel),
                            new Label { Text = "Pedir digital ao abrir", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                            new Label { Text = "Exige digital ou senha do aparelho sempre que entrar", FontSize = 12, TextColor = TemaNexus.Leve },
                            swDigital),
                        CriarLinha(
                            IconesNexus.CriarEmblema(IconesNexus.Cadeado, TemaNexus.Suave, TemaNexus.Cab, TemaNexus.Borda),
                            new Label { Text = "Testar bloqueio agora", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                            new Label { Text = "Bloqueia o app para testar sua digital", FontSize = 12, TextColor = TemaNexus.Leve },
                            btnTestarDig)),

                    CriarGrupo("Notificações",
                        CriarLinha(
                            IconesNexus.CriarEmblema(IconesNexus.Sino, TemaNexus.Suave, TemaNexus.Cab, TemaNexus.Borda),
                            new Label { Text = "Avisar nova venda", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                            new Label { Text = "Mostra notificação quando sair venda no Nexus PC", FontSize = 12, TextColor = TemaNexus.Leve },
                            swNotif)),

                    CriarGrupo("Pix e Venda no celular",
                        CriarCampoLinha("Chave Pix da loja (CPF sem pontos ou outra chave)", entryChavePix),
                        CriarCampoLinha("Cidade da loja (aparece no QR do Pix)", entryCidade),
                        CriarCampoLinha("Nome do operador", entryOperador)),

                    CriarGrupo("Atualização do aplicativo",
                        CriarLinha(
                            IconesNexus.CriarEmblema(IconesNexus.Baixar, TemaNexus.Prim, TemaNexus.SelSuave, TemaNexus.Sel),
                            new Label { Text = $"Nexus Mobile v{AppInfo.Current.VersionString}", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                            new Label { Text = "Atualização direta pelo GitHub", FontSize = 12, TextColor = TemaNexus.Leve },
                            btnUpdate))
                }
            }
        };

        Atualizar();
    }

    public void Atualizar()
    {
        if (NuvemDaLoja.Entrou)
        {
            _lblContaStatus.Text = "Conectado ao ERP PDV Life";
            var hora = DadosLocais.UltimaSincronizacao?.ToString("HH:mm") ?? "agora";
            _lblContaSub.Text = $"{NuvemDaLoja.Email} · atualizado {hora}";
        }
        else
        {
            _lblContaStatus.Text = "Não conectado";
            _lblContaSub.Text = "Toque em Entrar para conectar com seu e-mail e senha do ERP";
        }
    }

    private static Button CriarBotaoSecundario(string texto) => new()
    {
        Text = texto,
        BackgroundColor = TemaNexus.Cab,
        TextColor = TemaNexus.Texto,
        BorderColor = TemaNexus.BordaCampo,
        BorderWidth = 1,
        CornerRadius = 8,
        FontSize = 12.5,
        FontAttributes = FontAttributes.Bold,
        HeightRequest = 36,
        Padding = new Thickness(12, 0),
        VerticalOptions = LayoutOptions.Center
    };

    private static VerticalStackLayout CriarCampoLinha(string rotulo, Entry campo) => new()
    {
        Padding = new Thickness(14, 10),
        Spacing = 4,
        Children =
        {
            new Label { Text = rotulo, FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Suave },
            new Border
            {
                BackgroundColor = TemaNexus.Cab,
                Stroke = TemaNexus.BordaCampo,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 8 },
                Padding = new Thickness(10, 0),
                Content = campo
            }
        }
    };

    private static Grid CriarLinha(View icone, Label titulo, Label sub, View acao)
    {
        var g = new Grid
        {
            Padding = new Thickness(14, 12),
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 12
        };
        g.Add(icone, 0, 0);
        g.Add(new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center, Children = { titulo, sub } }, 1, 0);
        g.Add(acao, 2, 0);
        return g;
    }

    private static Border CriarGrupo(string titulo, params View[] linhas)
    {
        var stack = new VerticalStackLayout { Spacing = 0 };
        stack.Children.Add(new Border
        {
            BackgroundColor = TemaNexus.Cab,
            StrokeThickness = 0,
            Padding = new Thickness(14, 8),
            Content = new Label { Text = titulo, FontSize = 11.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Leve }
        });

        for (int i = 0; i < linhas.Length; i++)
        {
            stack.Children.Add(new BoxView { HeightRequest = 1, Color = TemaNexus.Borda });
            stack.Children.Add(linhas[i]);
        }

        return new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Content = stack
        };
    }
}
