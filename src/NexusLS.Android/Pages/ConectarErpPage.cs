using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;
using NexusLS.Android.Servicos;
using NexusLS.Core.Importacao.Erp;
using NexusLS.Core.Sincronizacao.Operacional;

namespace NexusLS.Android.Pages;

/// <summary>
/// Tela limpa de entrada no ERP PDV Life (padrão Nexus Hub).
/// Mostra apenas E-mail, Senha e o botão Entrar dentro de um painel branco limpo;
/// Projeto, Empresa e chave vêm preenchidos com os padrões do GuardaErp e ficam escondidos
/// no bloco recolhido "Avançado". A senha nunca é guardada no celular.
/// </summary>
public sealed class ConectarErpPage : ContentPage
{
    private readonly TaskCompletionSource<bool> _tcs = new();
    public Task<bool> Conectou => _tcs.Task;

    public ConectarErpPage()
    {
        Shell.SetNavBarIsVisible(this, false);
        Title = "Entrar na loja";
        BackgroundColor = TemaNexus.Fundo;

        var pareado = NuvemDaLoja.Pareamento;
        var projetoInicial = !string.IsNullOrWhiteSpace(pareado?.ProjectId) ? pareado.ProjectId : GuardaErp.ProjetoDoErp;
        var empresaInicial = !string.IsNullOrWhiteSpace(pareado?.LojaId) ? pareado.LojaId : GuardaErp.EmpresaPadrao;
        var chaveInicial = !string.IsNullOrWhiteSpace(pareado?.ApiKey) ? pareado.ApiKey : GuardaErp.ChaveApiPadrao;

        var logo = new Border
        {
            WidthRequest = 56,
            HeightRequest = 56,
            BackgroundColor = TemaNexus.Navy,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            HorizontalOptions = LayoutOptions.Center,
            Content = new Label
            {
                Text = "N",
                FontSize = 28,
                FontAttributes = FontAttributes.Bold,
                TextColor = Colors.White,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            }
        };

        // 2 campos visíveis: E-mail e Senha
        var entryEmail = CriarCampo("seu-email@loja.com", NuvemDaLoja.Email ?? "", Keyboard.Email);
        var entrySenha = CriarCampo("Sua senha do ERP", "", senha: true);

        // Campos do bloco Avançado (fechado por padrão)
        var entryProjeto = CriarCampo(GuardaErp.ProjetoDoErp, projetoInicial);
        var entryEmpresa = CriarCampo(GuardaErp.EmpresaPadrao, empresaInicial);
        var entryChave = CriarCampo("Padrão da loja já preenchido", "", senha: true);
        var chaveAtual = chaveInicial;

        var lblStatus = new Label
        {
            IsVisible = false,
            FontSize = 12.5,
            FontAttributes = FontAttributes.Bold,
            TextColor = TemaNexus.Perigo,
            HorizontalTextAlignment = TextAlignment.Center
        };

        var btnEntrar = new Button
        {
            Text = "Entrar",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 10,
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 48
        };

        btnEntrar.Clicked += async (_, _) =>
        {
            await TemaNexus.AnimarToqueAsync(btnEntrar);
            lblStatus.IsVisible = false;
            lblStatus.TextColor = TemaNexus.Perigo;
            lblStatus.Text = "";

            var projeto = string.IsNullOrWhiteSpace(entryProjeto.Text) ? GuardaErp.ProjetoDoErp : entryProjeto.Text.Trim();
            var empresa = string.IsNullOrWhiteSpace(entryEmpresa.Text) ? GuardaErp.EmpresaPadrao : entryEmpresa.Text.Trim();
            var chave = string.IsNullOrWhiteSpace(entryChave.Text) ? chaveAtual : entryChave.Text.Trim();

            btnEntrar.IsEnabled = false;
            btnEntrar.Text = "Entrando...";

            NuvemDaLoja.Parear(new DadosDePareamento(projeto, chave, empresa));
            var erroLogin = await NuvemDaLoja.EntrarAsync(entryEmail.Text, entrySenha.Text);
            if (erroLogin is not null)
            {
                lblStatus.Text = erroLogin;
                lblStatus.IsVisible = true;
                btnEntrar.IsEnabled = true;
                btnEntrar.Text = "Entrar";
                return;
            }

            NotificadorVendasAndroid.GarantirPermissaoECanal();
            btnEntrar.Text = "Buscando vendas e estoque...";
            LeitorErpFirebase.ResetarEstado();
            var sync = await LeitorErpFirebase.SincronizarAgoraAsync(notificarNovas: false);
            if (!sync.Sucesso)
            {
                lblStatus.Text = sync.Mensagem;
                lblStatus.IsVisible = true;
                btnEntrar.IsEnabled = true;
                btnEntrar.Text = "Entrar";
                return;
            }

            btnEntrar.Text = "Conferindo seu perfil e permissões...";
            var (permitido, msgPerfil) = await ServicoPerfisFirebase.CarregarSessaoDoUsuarioAsync();
            if (!permitido)
            {
                lblStatus.Text = msgPerfil;
                lblStatus.IsVisible = true;
                btnEntrar.IsEnabled = true;
                btnEntrar.Text = "Entrar";
                return;
            }

            _tcs.TrySetResult(true);
        };

        var cardLogin = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            Padding = new Thickness(16, 18),
            Content = new VerticalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    Rotulo("E-mail do ERP"),
                    Caixa(entryEmail),
                    Rotulo("Senha"),
                    Caixa(entrySenha),
                    lblStatus,
                    btnEntrar
                }
            }
        };

        // Bloco recolhido: "Avançado (só se o ERP for outro)"
        var blocoAvancado = new VerticalStackLayout
        {
            IsVisible = false,
            Spacing = 10,
            Padding = new Thickness(14, 4, 14, 14),
            Children =
            {
                Rotulo("Projeto"), Caixa(entryProjeto),
                Rotulo("Empresa"), Caixa(entryEmpresa),
                Rotulo("Chave de acesso (deixe em branco para usar a padrão)"), Caixa(entryChave)
            }
        };

        var btnToggleAvancado = new Button
        {
            Text = "▸ Avançado (só se o ERP for outro)",
            BackgroundColor = Colors.Transparent,
            TextColor = TemaNexus.Suave,
            FontSize = 12.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 42,
            HorizontalOptions = LayoutOptions.Fill
        };
        btnToggleAvancado.Clicked += (_, _) =>
        {
            blocoAvancado.IsVisible = !blocoAvancado.IsVisible;
            btnToggleAvancado.Text = blocoAvancado.IsVisible
                ? "▾ Avançado (só se o ERP for outro)"
                : "▸ Avançado (só se o ERP for outro)";
        };

        var painelAvancado = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Content = new VerticalStackLayout
            {
                Spacing = 0,
                Children = { btnToggleAvancado, blocoAvancado }
            }
        };

        var btnQr = new Button
        {
            Text = "Ler QR Code do Nexus no PC",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto,
            BorderColor = TemaNexus.BordaCampo,
            BorderWidth = 1,
            CornerRadius = 10,
            FontSize = 13.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 46
        };
        btnQr.Clicked += async (_, _) =>
        {
            await TemaNexus.AnimarToqueAsync(btnQr);
            var leitor = new LeitorPage();
            await Navigation.PushModalAsync(leitor);
            var texto = await leitor.Resultado;
            await Navigation.PopModalAsync();
            if (string.IsNullOrWhiteSpace(texto)) return;
            var dados = DadosDePareamento.Ler(texto);
            if (dados is null)
            {
                lblStatus.TextColor = TemaNexus.Perigo;
                lblStatus.Text = "QR não reconhecido. Gere o QR no Nexus do computador.";
                lblStatus.IsVisible = true;
                return;
            }
            entryProjeto.Text = dados.ProjectId;
            entryEmpresa.Text = dados.LojaId;
            chaveAtual = dados.ApiKey;
            entryChave.Text = "";
            NuvemDaLoja.Parear(dados);
            lblStatus.TextColor = TemaNexus.Ok;
            lblStatus.Text = "QR lido! Agora digite seu e-mail e senha e toque em Entrar.";
            lblStatus.IsVisible = true;
        };

        var btnSair = new Button
        {
            Text = "Sair desta conta e limpar dados",
            IsVisible = NuvemDaLoja.Entrou,
            BackgroundColor = TemaNexus.PerigoSuave,
            TextColor = TemaNexus.Perigo,
            CornerRadius = 10,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 44
        };
        btnSair.Clicked += (_, _) =>
        {
            NuvemDaLoja.Sair();
            LeitorErpFirebase.ResetarEstado();
            DadosLocais.LimparDados();
            _tcs.TrySetResult(false);
        };

        var btnVoltar = new Button
        {
            Text = "Voltar",
            BackgroundColor = Colors.Transparent,
            TextColor = TemaNexus.Suave,
            FontSize = 13.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 42
        };
        btnVoltar.Clicked += (_, _) => _tcs.TrySetResult(false);

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(18, 28, 18, 24),
                Spacing = 14,
                Children =
                {
                    logo,
                    new VerticalStackLayout
                    {
                        Spacing = 4,
                        Children =
                        {
                            new Label { Text = "Entrar no ERP da loja", FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, HorizontalTextAlignment = TextAlignment.Center },
                            new Label { Text = "Use seu e-mail e senha do ERP PDV Life para sincronizar vendas e estoque.", FontSize = 13, TextColor = TemaNexus.Leve, HorizontalTextAlignment = TextAlignment.Center }
                        }
                    },
                    cardLogin,
                    btnQr,
                    painelAvancado,
                    btnSair,
                    btnVoltar
                }
            }
        };
    }

    private static Label Rotulo(string txt) => new() { Text = txt, FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Suave };

    private static Entry CriarCampo(string placeholder, string valor, Keyboard? kb = null, bool senha = false) => new()
    {
        Placeholder = placeholder,
        Text = valor,
        Keyboard = kb ?? Keyboard.Default,
        IsPassword = senha,
        BackgroundColor = Colors.Transparent,
        TextColor = TemaNexus.Texto,
        PlaceholderColor = TemaNexus.Leve,
        FontSize = 14,
        HeightRequest = 44
    };

    private static Border Caixa(Entry inner)
    {
        var border = new Border
        {
            BackgroundColor = TemaNexus.Cab,
            Stroke = TemaNexus.BordaCampo,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 9 },
            Padding = new Thickness(12, 0),
            Content = inner
        };
        inner.Focused += (_, _) => { border.Stroke = TemaNexus.Prim; border.StrokeThickness = 1.6; border.BackgroundColor = TemaNexus.Painel; };
        inner.Unfocused += (_, _) => { border.Stroke = TemaNexus.BordaCampo; border.StrokeThickness = 1; border.BackgroundColor = TemaNexus.Cab; };
        return border;
    }

    protected override bool OnBackButtonPressed()
    {
        _tcs.TrySetResult(false);
        return base.OnBackButtonPressed();
    }
}
