using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;
using NexusLS.Android.Servicos;
using NexusLS.Core.Importacao.Erp;
using NexusLS.Core.Sincronizacao.Operacional;

namespace NexusLS.Android.Pages;

/// <summary>
/// Tela de Login redesenhada do Nexus Mobile (aprovada no Antes vs Depois):
/// - Cabeçalho escuro oficial Nexus com emblema N
/// - Alternador Equipe da loja / Sou cliente
/// - Campos rotulados + botão "Mostrar / Ocultar" senha
/// - Projeto, Empresa e Web API Key ocultos em "Avançado" (preenchidos via GuardaErp)
/// - Após entrar, abre a Recepção animada do perfil descoberto no Firebase.
/// </summary>
public sealed class ConectarErpPage : ContentPage
{
    private readonly TaskCompletionSource<bool> _tcs = new();
    public Task<bool> Conectou => _tcs.Task;

    private readonly Entry _entEmail;
    private readonly Entry _entSenha;
    private readonly Entry _entTelefoneCliente;
    private readonly Entry _entProjeto;
    private readonly Entry _entEmpresa;
    private readonly Entry _entChave;
    private readonly Label _lblStatus;
    private readonly Button _btnEntrar;
    private readonly Button _btnEntrarCliente;
    private readonly Button _btnMostrarSenha;
    private readonly VerticalStackLayout _blocoEquipe;
    private readonly VerticalStackLayout _blocoCliente;
    private readonly Button _btnAbaEquipe;
    private readonly Button _btnAbaCliente;

    public ConectarErpPage()
    {
        Shell.SetNavBarIsVisible(this, false);
        BackgroundColor = TemaNexus.Fundo;

        var atual = NuvemDaLoja.Pareamento;

        var projetoInicial = !string.IsNullOrWhiteSpace(atual?.ProjectId) ? atual.ProjectId : GuardaErp.ProjetoDoErp;
        var empresaInicial = !string.IsNullOrWhiteSpace(atual?.LojaId) ? atual.LojaId : GuardaErp.EmpresaPadrao;
        var chaveInicial = !string.IsNullOrWhiteSpace(atual?.ApiKey) ? atual.ApiKey : GuardaErp.ChaveApiPadrao;

        // Cabeçalho Navy oficial Nexus
        var btnFechar = new Button
        {
            Text = "✕",
            BackgroundColor = Color.FromArgb("#16233A"),
            TextColor = Color.FromArgb("#CBD5E1"),
            CornerRadius = 16,
            WidthRequest = 34,
            HeightRequest = 34,
            Padding = 0,
            FontSize = 14,
            HorizontalOptions = LayoutOptions.End
        };
        btnFechar.Clicked += (_, _) => _tcs.TrySetResult(false);

        var emblema = new Border
        {
            WidthRequest = 56,
            HeightRequest = 56,
            HorizontalOptions = LayoutOptions.Center,
            BackgroundColor = Color.FromArgb("#16233A"),
            Stroke = Color.FromArgb("#2A3B58"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Content = new Label { Text = "N", FontSize = 28, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center }
        };

        var cabecalho = new VerticalStackLayout
        {
            BackgroundColor = TemaNexus.Navy,
            Padding = new Thickness(20, 14, 20, 30),
            Spacing = 6,
            Children =
            {
                btnFechar,
                emblema,
                new Label { Text = "Bem-vindo ao Nexus", FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(0, 6, 0, 0) },
                new Label { Text = $"{DadosLocais.NomeLoja} · Acesso único e seguro", FontSize = 12.5, TextColor = Color.FromArgb("#94A3B8"), HorizontalTextAlignment = TextAlignment.Center }
            }
        };

        // Alternador Equipe / Cliente
        _btnAbaEquipe = new Button
        {
            Text = "Equipe da loja",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto,
            CornerRadius = 8,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 38,
            Padding = 0
        };
        _btnAbaCliente = new Button
        {
            Text = "Sou cliente",
            BackgroundColor = Colors.Transparent,
            TextColor = TemaNexus.Suave,
            CornerRadius = 8,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 38,
            Padding = 0
        };
        _btnAbaEquipe.Clicked += (_, _) => DefinirModo(equipe: true);
        _btnAbaCliente.Clicked += (_, _) => DefinirModo(equipe: false);

        var segGrid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 4
        };
        segGrid.Add(_btnAbaEquipe, 0, 0);
        segGrid.Add(_btnAbaCliente, 1, 0);

        var segContainer = new Border
        {
            BackgroundColor = TemaNexus.Cab,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = 4,
            Content = segGrid
        };

        // Campos Equipe
        _entEmail = CriarCampo("seu@email.com", NuvemDaLoja.Email ?? "", Keyboard.Email);
        _entSenha = CriarCampo("Digite sua senha", "", Keyboard.Default, senha: true);

        _btnMostrarSenha = new Button
        {
            Text = "Mostrar",
            BackgroundColor = Colors.Transparent,
            TextColor = TemaNexus.Prim,
            FontSize = 12.5,
            FontAttributes = FontAttributes.Bold,
            Padding = new Thickness(8, 0),
            HeightRequest = 42,
            VerticalOptions = LayoutOptions.Center
        };
        _btnMostrarSenha.Clicked += (_, _) =>
        {
            _entSenha.IsPassword = !_entSenha.IsPassword;
            _btnMostrarSenha.Text = _entSenha.IsPassword ? "Mostrar" : "Ocultar";
        };

        var senhaGrid = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }
        };
        senhaGrid.Add(_entSenha, 0, 0);
        senhaGrid.Add(_btnMostrarSenha, 1, 0);

        var caixaSenha = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.BordaCampo,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(10, 0, 4, 0),
            Content = senhaGrid
        };

        _btnEntrar = new Button
        {
            Text = "Entrar na conta",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 10,
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 48,
            Margin = new Thickness(0, 4, 0, 0)
        };
        _btnEntrar.Clicked += async (_, _) => await EntrarEquipeAsync();

        var btnQr = new Button
        {
            Text = "Ler QR Code do Nexus do PC",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto,
            BorderColor = TemaNexus.BordaCampo,
            BorderWidth = 1,
            CornerRadius = 10,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 42
        };
        btnQr.Clicked += async (_, _) => await LerQrDoPcAsync();

        _blocoEquipe = new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                Rotulo("E-mail ou celular"),
                CaixaCampo(_entEmail),
                Rotulo("Senha"),
                caixaSenha,
                _btnEntrar,
                btnQr
            }
        };

        // Campos Cliente
        _entTelefoneCliente = CriarCampo("(81) 99999-0000", "", Keyboard.Telephone);
        _btnEntrarCliente = new Button
        {
            Text = "Acessar minha conta de cliente",
            BackgroundColor = TemaNexus.Ok,
            TextColor = Colors.White,
            CornerRadius = 10,
            FontSize = 14.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 48,
            Margin = new Thickness(0, 4, 0, 0)
        };
        _btnEntrarCliente.Clicked += async (_, _) => await EntrarClienteAsync();

        _blocoCliente = new VerticalStackLayout
        {
            IsVisible = false,
            Spacing = 10,
            Children =
            {
                new Label { Text = "Informe o número de WhatsApp cadastrado na loja para consultar seu limite, parcelas e catálogo.", FontSize = 12.5, TextColor = TemaNexus.Suave },
                Rotulo("Seu WhatsApp"),
                CaixaCampo(_entTelefoneCliente),
                _btnEntrarCliente
            }
        };

        // Bloco Avançado (fechado por padrão)
        _entProjeto = CriarCampo(GuardaErp.ProjetoDoErp, projetoInicial, Keyboard.Text);
        _entEmpresa = CriarCampo(GuardaErp.EmpresaPadrao, empresaInicial, Keyboard.Text);
        _entChave = CriarCampo("Chave pública do Firebase", chaveInicial, Keyboard.Text);

        var painelAvancado = new VerticalStackLayout
        {
            IsVisible = false,
            Spacing = 8,
            Padding = new Thickness(0, 8, 0, 0),
            Children =
            {
                Rotulo("Projeto do ERP"),
                CaixaCampo(_entProjeto),
                Rotulo("Empresa"),
                CaixaCampo(_entEmpresa),
                Rotulo("Chave do projeto"),
                CaixaCampo(_entChave)
            }
        };

        var lblToggleAvancado = new Label
        {
            Text = "▸ Avançado (só se o ERP for outro)",
            FontSize = 12.5,
            FontAttributes = FontAttributes.Bold,
            TextColor = TemaNexus.Leve,
            HorizontalOptions = LayoutOptions.Center,
            Padding = new Thickness(4, 6)
        };
        var tapAvancado = new TapGestureRecognizer();
        tapAvancado.Tapped += (_, _) =>
        {
            painelAvancado.IsVisible = !painelAvancado.IsVisible;
            lblToggleAvancado.Text = painelAvancado.IsVisible
                ? "▾ Avançado (só se o ERP for outro)"
                : "▸ Avançado (só se o ERP for outro)";
        };
        lblToggleAvancado.GestureRecognizers.Add(tapAvancado);

        _lblStatus = new Label { FontSize = 12.5, TextColor = TemaNexus.Suave, HorizontalTextAlignment = TextAlignment.Center };

        var cardPrincipal = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 18 },
            Padding = 18,
            Margin = new Thickness(16, -18, 16, 16),
            Content = new VerticalStackLayout
            {
                Spacing = 12,
                Children =
                {
                    segContainer,
                    _blocoEquipe,
                    _blocoCliente,
                    _lblStatus,
                    lblToggleAvancado,
                    painelAvancado
                }
            }
        };

        var corpo = new VerticalStackLayout
        {
            Spacing = 0,
            Children = { cabecalho, cardPrincipal }
        };

        if (NuvemDaLoja.Entrou)
        {
            var btnSair = new Button
            {
                Text = "Sair da conta atual",
                BackgroundColor = TemaNexus.PerigoSuave,
                TextColor = TemaNexus.Perigo,
                CornerRadius = 10,
                FontSize = 13.5,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 44,
                Margin = new Thickness(16, 0, 16, 20)
            };
            btnSair.Clicked += async (_, _) =>
            {
                if (!await DisplayAlertAsync("Sair da conta?", "Você precisará entrar novamente para ver os dados da loja.", "Sair", "Cancelar"))
                    return;
                NuvemDaLoja.Sair();
                SessaoUsuario.Limpar();
                _tcs.TrySetResult(false);
            };
            corpo.Add(btnSair);
        }

        Content = new ScrollView { Content = corpo };
    }

    private void DefinirModo(bool equipe)
    {
        _blocoEquipe.IsVisible = equipe;
        _blocoCliente.IsVisible = !equipe;
        _btnAbaEquipe.BackgroundColor = equipe ? TemaNexus.Painel : Colors.Transparent;
        _btnAbaEquipe.TextColor = equipe ? TemaNexus.Texto : TemaNexus.Suave;
        _btnAbaCliente.BackgroundColor = !equipe ? TemaNexus.Painel : Colors.Transparent;
        _btnAbaCliente.TextColor = !equipe ? TemaNexus.Texto : TemaNexus.Suave;
        _lblStatus.Text = "";
    }

    private async Task LerQrDoPcAsync()
    {
        var leitor = new LeitorPage();
        await Navigation.PushModalAsync(leitor);
        var texto = await leitor.Resultado;
        await Navigation.PopModalAsync();
        if (string.IsNullOrWhiteSpace(texto)) return;

        var lido = DadosDePareamento.Ler(texto);
        if (lido is null)
        {
            _lblStatus.TextColor = TemaNexus.Perigo;
            _lblStatus.Text = "QR Code não reconhecido. Use o QR de pareamento do Nexus do PC.";
            return;
        }

        _entProjeto.Text = lido.ProjectId;
        _entEmpresa.Text = lido.LojaId;
        _entChave.Text = lido.ApiKey;
        var login = DadosDePareamento.LerLogin(texto);
        if (login is { } l)
        {
            // QR gerado com login: entra sozinho, sem digitar nada.
            _entEmail.Text = l.Email;
            _entSenha.Text = l.Senha;
            _lblStatus.TextColor = TemaNexus.Ok;
            _lblStatus.Text = "QR Code lido! Entrando...";
            await EntrarEquipeAsync();
            _entSenha.Text = "";
            return;
        }

        _lblStatus.TextColor = TemaNexus.Ok;
        _lblStatus.Text = "QR Code lido! Agora digite e-mail e senha e toque em Entrar.";
    }

    private async Task EntrarEquipeAsync()
    {
        var email = (_entEmail.Text ?? "").Trim();
        var senha = _entSenha.Text ?? "";
        var projeto = string.IsNullOrWhiteSpace(_entProjeto.Text) ? GuardaErp.ProjetoDoErp : _entProjeto.Text.Trim();
        var empresa = string.IsNullOrWhiteSpace(_entEmpresa.Text) ? GuardaErp.EmpresaPadrao : _entEmpresa.Text.Trim();
        var chave = string.IsNullOrWhiteSpace(_entChave.Text) ? GuardaErp.ChaveApiPadrao : _entChave.Text.Trim();

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(senha))
        {
            _lblStatus.TextColor = TemaNexus.Perigo;
            _lblStatus.Text = "Preencha seu e-mail e sua senha.";
            return;
        }

        var ok = await AnimacoesNexus.ExecutarComSpinnerAsync(_btnEntrar, "Entrando...", async () =>
        {
            _lblStatus.TextColor = TemaNexus.Suave;
            _lblStatus.Text = "Verificando conta no Firebase...";

            NuvemDaLoja.Parear(new DadosDePareamento(projeto, chave, empresa));
            var erroAuth = await NuvemDaLoja.EntrarAsync(email, senha);
            if (!string.IsNullOrEmpty(erroAuth))
            {
                _lblStatus.TextColor = TemaNexus.Perigo;
                _lblStatus.Text = erroAuth;
                return false;
            }

            _lblStatus.Text = "Carregando permissões e dados...";
            var res = await LeitorErpFirebase.SincronizarAgoraAsync(notificarNovas: false);
            var (sessaoOk, msgSessao) = await ServicoPerfisFirebase.CarregarSessaoDoUsuarioAsync(loginNovo: true);
            if (!sessaoOk)
            {
                NuvemDaLoja.Sair();
                _lblStatus.TextColor = TemaNexus.Perigo;
                _lblStatus.Text = msgSessao;
                return false;
            }

            _lblStatus.TextColor = TemaNexus.Ok;
            _lblStatus.Text = res.Sucesso ? "Conectado!" : res.Mensagem;
            return true;
        });

        if (ok)
        {
            await Navigation.PushModalAsync(new RecepcaoPerfilPage(SessaoUsuario.Perfil, SessaoUsuario.Nome), animated: false);
            _tcs.TrySetResult(true);
        }
    }

    private async Task EntrarClienteAsync()
    {
        var tel = new string((_entTelefoneCliente.Text ?? "").Where(char.IsDigit).ToArray());
        if (tel.Length < 8)
        {
            _lblStatus.TextColor = TemaNexus.Perigo;
            _lblStatus.Text = "Digite seu WhatsApp com DDD.";
            return;
        }

        var cli = DadosLocais.Clientes.FirstOrDefault(c =>
            new string((c.Telefone ?? "").Where(char.IsDigit).ToArray()).EndsWith(tel[^8..]));

        if (cli is null)
        {
            _lblStatus.TextColor = TemaNexus.Aviso;
            _lblStatus.Text = "Número não encontrado no cadastro local. Peça na loja para liberar seu acesso.";
            return;
        }

        SessaoUsuario.AplicarCliente(cli, _entTelefoneCliente.Text ?? tel);
        await Navigation.PushModalAsync(new RecepcaoPerfilPage(PerfilApp.Cliente, cli.Nome), animated: false);
        _tcs.TrySetResult(true);
    }

    private static Label Rotulo(string texto) => new()
    {
        Text = texto,
        FontSize = 12,
        FontAttributes = FontAttributes.Bold,
        TextColor = TemaNexus.Suave,
        Margin = new Thickness(2, 2, 0, -4)
    };

    private static Entry CriarCampo(string placeholder, string valor, Keyboard kb, bool senha = false) => new()
    {
        Placeholder = placeholder,
        Text = valor,
        Keyboard = kb,
        IsPassword = senha,
        FontSize = 14.5,
        TextColor = TemaNexus.Texto,
        PlaceholderColor = TemaNexus.Leve,
        BackgroundColor = Colors.Transparent,
        HeightRequest = 44
    };

    private static Border CaixaCampo(Entry entry) => new()
    {
        BackgroundColor = TemaNexus.Painel,
        Stroke = TemaNexus.BordaCampo,
        StrokeThickness = 1,
        StrokeShape = new RoundRectangle { CornerRadius = 10 },
        Padding = new Thickness(10, 0),
        Content = entry
    };
}
