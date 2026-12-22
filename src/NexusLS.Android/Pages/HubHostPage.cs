using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;
using NexusLS.Android.Servicos;
using NexusLS.Android.Views;

namespace NexusLS.Android.Pages;

/// <summary>
/// Tela hospedeira principal do Nexus Mobile (Família Nexus Hub).
/// - Barra inferior FIXA e estável com 5 abas (Início · Vendas · Estoque · Docs · Ajustes)
/// - Bloqueio nativo por digital (BiometricPrompt) ao abrir e ao voltar do segundo plano
/// - Atualização inteligente: só redesenha a aba ativa quando há mudança real (zero travamento)
/// </summary>
public sealed class HubHostPage : ContentPage
{
    private readonly InicioView _inicioView;
    private readonly PainelGerenteView _painelGerenteView;
    private readonly VendasView _vendasView;
    private readonly EstoqueView _estoqueView;
    private readonly DocsView _docsView;
    private readonly AjustesView _ajustesView;
    private readonly FuncionariosView _funcionariosView;
    private readonly ClientesView _clientesView;
    private readonly MeuCaixaView _meuCaixaView;
    private readonly FabricaView _fabricaView;
    private readonly ClientePortalView _clientePortalView;
    private readonly MaisView _maisView;

    private readonly Grid _tabGrid;
    private readonly Border _logoAvatar;
    private readonly List<(string Chave, Border Caixa, Microsoft.Maui.Controls.Shapes.Path Icone, Label Rotulo)> _tabItens = [];
    private BoxView? _pontoUpdateAba;
    private bool _temAtualizacaoPendente;
    private readonly Border _toast;
    private readonly Label _toastTexto;
    private readonly Label _lblTituloTopo;
    private readonly Label _lblSync;
    private readonly BoxView _syncDot;
    private readonly Border _btnOlho;
    private readonly Label _lblOlho;
    private readonly Border _btnSyncTopo;
    private readonly Microsoft.Maui.Controls.Shapes.Path _icoSyncTopo;
    private readonly BoxView _syncBarraFina;
    private readonly Border _bannerPrevia;
    private readonly Label _lblBannerPrevia;
    private readonly Border _bannerOffline;
    private readonly Label _lblBannerOffline;
    private readonly Grid _telaBloqueio;
    private readonly Label _lblErroDigital;
    private readonly IDispatcherTimer _timerSync;

    private string _abaAtual = "inicio";
    private readonly HashSet<string> _abasSujas = [];
    private bool _atualizando;
    private DateTime _ultimaChecagemUpdateUtc = DateTime.MinValue;
    private string? _versaoPopupMostrada;
    private bool _sincronizandoVisual;
    private VersaoNova? _versaoDisponivel;
    private bool _travaInicialFeita;
    private bool _mostrouFalhaAnterior;
    private bool _bloqueado;
    private bool _autenticando;
    private CancellationTokenSource? _toastCts;

    private static readonly string[] TodasAsChaves =
    [
        "inicio", "painel-gerente", "vendas", "estoque", "docs", "ajustes",
        "funcionarios", "clientes", "caixa", "fabrica-hoje", "fabrica", "fabrica-mat", "fabrica-perdas",
        "cli-inicio", "cli-catalogo", "cli-compras", "mais"
    ];

    public HubHostPage()
    {
        Shell.SetNavBarIsVisible(this, false);
        BackgroundColor = TemaNexus.Fundo;

        // Topo limpo estilo Nexus Hub (mostra foto do perfil se escolhida, ou logo N oficial)
        _logoAvatar = new Border
        {
            WidthRequest = 36,
            HeightRequest = 36,
            BackgroundColor = TemaNexus.Navy,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 18 }
        };
        AtualizarAvatarTopo();
        var tapLogo = new TapGestureRecognizer();
        tapLogo.Tapped += async (_, _) => await TrocarFotoPerfilAsync();
        _logoAvatar.GestureRecognizers.Add(tapLogo);
        var logo = _logoAvatar;

        _lblTituloTopo = new Label { Text = $"Olá, {SessaoUsuario.Nome}", FontSize = 15.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, LineBreakMode = LineBreakMode.TailTruncation };
        _lblSync = new Label { Text = $"{DadosLocais.NomeLoja} · online", FontSize = 11.5, TextColor = TemaNexus.Leve, LineBreakMode = LineBreakMode.TailTruncation };
        _syncDot = new BoxView { WidthRequest = 7, HeightRequest = 7, CornerRadius = 4, Color = TemaNexus.Ok, VerticalOptions = LayoutOptions.Center };

        _lblOlho = new Label { Text = AjustesApp.OcultarValores ? "🙈" : "👁", FontSize = 14, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
        _btnOlho = new Border
        {
            WidthRequest = 34,
            HeightRequest = 34,
            BackgroundColor = TemaNexus.Cab,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 9 },
            VerticalOptions = LayoutOptions.Center,
            Content = _lblOlho
        };
        var tapOlho = new TapGestureRecognizer();
        tapOlho.Tapped += (_, _) =>
        {
            AjustesApp.OcultarValores = !AjustesApp.OcultarValores;
            _lblOlho.Text = AjustesApp.OcultarValores ? "🙈" : "👁";
            foreach (var chave in TodasAsChaves) _abasSujas.Add(chave);
            AtualizarAbaAtivaSeNecessario();
        };
        _btnOlho.GestureRecognizers.Add(tapOlho);

        _icoSyncTopo = IconesNexus.Criar(IconesNexus.Sincronizar, TemaNexus.Suave, 16, 2.0);
        _btnSyncTopo = new Border
        {
            WidthRequest = 34,
            HeightRequest = 34,
            BackgroundColor = TemaNexus.Cab,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 9 },
            VerticalOptions = LayoutOptions.Center,
            Content = _icoSyncTopo
        };
        var tapSyncTopo = new TapGestureRecognizer();
        tapSyncTopo.Tapped += async (_, _) => await SincronizarManualAsync();
        _btnSyncTopo.GestureRecognizers.Add(tapSyncTopo);

        _syncBarraFina = new BoxView
        {
            HeightRequest = 2.5,
            Color = TemaNexus.Prim,
            IsVisible = false,
            HorizontalOptions = LayoutOptions.Start,
            WidthRequest = 110
        };

        var topoGrid = new Grid
        {
            Padding = new Thickness(16, 10),
            BackgroundColor = TemaNexus.Painel,
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = 8
        };
        topoGrid.Add(logo, 0, 0);
        topoGrid.Add(new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            Spacing = 1,
            Children =
            {
                _lblTituloTopo,
                new HorizontalStackLayout { Spacing = 5, VerticalOptions = LayoutOptions.Center, Children = { _syncDot, _lblSync } }
            }
        }, 1, 0);
        topoGrid.Add(_btnOlho, 2, 0);
        topoGrid.Add(_btnSyncTopo, 3, 0);

        // Faixa discreta quando Administrador está em "Visualizar como outro perfil"
        _lblBannerPrevia = new Label { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, VerticalOptions = LayoutOptions.Center };
        var btnVoltarAdmin = new Button
        {
            Text = "Voltar p/ Admin",
            BackgroundColor = Colors.White,
            TextColor = TemaNexus.Prim,
            CornerRadius = 6,
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 26,
            Padding = new Thickness(8, 0)
        };
        btnVoltarAdmin.Clicked += (_, _) => SessaoUsuario.EncerrarPreviaPerfil();
        var previaGrid = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 8 };
        previaGrid.Add(_lblBannerPrevia, 0, 0);
        previaGrid.Add(btnVoltarAdmin, 1, 0);
        _bannerPrevia = new Border
        {
            IsVisible = false,
            BackgroundColor = TemaNexus.Prim,
            StrokeThickness = 0,
            Padding = new Thickness(14, 6),
            Content = previaGrid
        };

        // Faixa âmbar de sem internet (vira verde 2s quando reconectar)
        _lblBannerOffline = new Label { Text = "Sem conexão — vendas ficam guardadas e sobem depois", FontSize = 11.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Aviso, HorizontalTextAlignment = TextAlignment.Center };
        _bannerOffline = new Border
        {
            IsVisible = false,
            BackgroundColor = TemaNexus.AvisoSuave,
            StrokeThickness = 0,
            Padding = new Thickness(12, 6),
            Content = _lblBannerOffline
        };

        // Telas principais + módulos por perfil (5 perfis: Admin, Gerente, Operador de caixa, Fábrica, Cliente)
        _inicioView = new InicioView(_ => { }, IrParaAba, AbrirNovaVenda, AbrirDetalhesVendaAsync, () => _ = AbrirTelaAtualizacaoAsync());
        _painelGerenteView = new PainelGerenteView(MostrarToast) { IsVisible = false };
        _vendasView = new VendasView(AbrirNovaVenda, AbrirDetalhesVendaAsync) { IsVisible = false };
        _estoqueView = new EstoqueView(
            AbrirDetalhesProdutoAsync,
            LerCodigoBarrasParaEstoqueAsync,
            () => _ = Navigation.PushModalAsync(new ContagemEstoquePage())) { IsVisible = false };
        _docsView = new DocsView(EnviarRelatorioAsync, MostrarToast, () => _ = Navigation.PushModalAsync(new EscanearDocumentoPage())) { IsVisible = false };
        _ajustesView = new AjustesView(
            AbrirConectarErpAsync,
            SincronizarManualAsync,
            BloquearEPedirDigital,
            AbrirTelaAtualizacaoAsync,
            (titulo, msg, valorAtual) => DisplayPromptAsync(titulo, msg, "Salvar", "Cancelar", initialValue: valorAtual),
            TrocarFotoPerfilAsync,
            EscolherPreviaPerfilAsync) { IsVisible = false };
        _funcionariosView = new FuncionariosView(CadastrarNovoFuncionarioAsync, AbrirDetalhesFuncionarioAsync) { IsVisible = false };
        _clientesView = new ClientesView(CadastrarNovoClienteAsync, AbrirDetalhesClienteAsync) { IsVisible = false };
        _meuCaixaView = new MeuCaixaView(
            AbrirNovaVenda,
            (t, m, v) => DisplayPromptAsync(t, m, "Confirmar", "Cancelar", initialValue: v, keyboard: Keyboard.Numeric),
            MostrarToast) { IsVisible = false };
        _fabricaView = new FabricaView(
            (t, m, v) => DisplayPromptAsync(t, m, "Salvar", "Cancelar", initialValue: v),
            MostrarToast) { IsVisible = false };
        _clientePortalView = new ClientePortalView(PagarParcelaPixAsync, AbrirDetalhesVendaAsync, MostrarToast) { IsVisible = false };
        _maisView = new MaisView(dest => IrParaAba(dest, null), TrocarFotoPerfilAsync, MostrarToast) { IsVisible = false };

        var conteudoHost = new Grid
        {
            Children =
            {
                _inicioView, _painelGerenteView, _vendasView, _estoqueView, _docsView, _ajustesView,
                _funcionariosView, _clientesView, _meuCaixaView, _fabricaView, _clientePortalView, _maisView
            }
        };

        // Barra inferior FIXA e DINÂMICA conforme o perfil e permissões do usuário logado
        _tabGrid = new Grid
        {
            BackgroundColor = TemaNexus.Painel,
            Padding = new Thickness(6, 5, 6, 8),
            ColumnSpacing = 4,
            HeightRequest = 62
        };

        ReconstruirBarraDeAbas();
        var tabGrid = _tabGrid;

        // Toast
        _toastTexto = new Label { TextColor = Colors.White, FontSize = 13, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
        _toast = new Border
        {
            IsVisible = false,
            Opacity = 0,
            BackgroundColor = TemaNexus.Navy,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(14, 10),
            Margin = new Thickness(16, 0, 16, 14),
            VerticalOptions = LayoutOptions.End,
            Content = new HorizontalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    new Label { Text = "✓", FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#4ADE80"), VerticalOptions = LayoutOptions.Center },
                    _toastTexto
                }
            }
        };

        // Overlay de Bloqueio por Digital
        _lblErroDigital = new Label { FontSize = 12.5, TextColor = Color.FromArgb("#FCA5A5"), HorizontalTextAlignment = TextAlignment.Center };
        var btnDesbloquear = new Button
        {
            Text = "Desbloquear aplicativo",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 10,
            FontSize = 14.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 48,
            Padding = new Thickness(24, 0)
        };
        btnDesbloquear.Clicked += async (_, _) => await TentarDesbloquearAsync();

        _telaBloqueio = new Grid
        {
            IsVisible = false,
            BackgroundColor = TemaNexus.Navy,
            Children =
            {
                new VerticalStackLayout
                {
                    VerticalOptions = LayoutOptions.Center,
                    HorizontalOptions = LayoutOptions.Center,
                    Padding = 28,
                    Spacing = 14,
                    Children =
                    {
                        new Border
                        {
                            WidthRequest = 72, HeightRequest = 72,
                            HorizontalOptions = LayoutOptions.Center,
                            BackgroundColor = Color.FromArgb("#16233A"),
                            Stroke = Color.FromArgb("#2A3B58"),
                            StrokeThickness = 1,
                            StrokeShape = new RoundRectangle { CornerRadius = 18 },
                            Content = new Label { Text = "N", FontSize = 36, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center }
                        },
                        new Label { Text = "Nexus Mobile bloqueado", FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center },
                        new Label { Text = "Use a segurança do seu celular (digital, rosto, padrão ou senha) para continuar.", FontSize = 13, TextColor = Color.FromArgb("#94A3B8"), HorizontalTextAlignment = TextAlignment.Center },
                        btnDesbloquear,
                        _lblErroDigital
                    }
                }
            }
        };

        var appGrid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(3),
                new RowDefinition(GridLength.Star),
                new RowDefinition(1),
                new RowDefinition(GridLength.Auto)
            }
        };
        var topoCompleto = new VerticalStackLayout
        {
            Spacing = 0,
            Children = { _bannerPrevia, _bannerOffline, topoGrid }
        };

        appGrid.Add(topoCompleto, 0, 0);
        appGrid.Add(new Grid { Children = { new BoxView { HeightRequest = 1, Color = TemaNexus.Borda, VerticalOptions = LayoutOptions.End }, _syncBarraFina } }, 0, 1);
        appGrid.Add(new Grid { Children = { conteudoHost, _toast } }, 0, 2);
        appGrid.Add(new BoxView { HeightRequest = 1, Color = TemaNexus.Borda }, 0, 3);
        appGrid.Add(tabGrid, 0, 4);

        Content = new Grid { Children = { appGrid, _telaBloqueio } };

        // Os avisos dos serviços (estáticos) ficam em campos para serem desligados em Desligar():
        // ao trocar o tema o app cria outra tela, e a antiga não pode continuar sincronizando e avisando.
        // Só marca abas como sujas e redesenha SOMENTE a aba ativa (performance 120 fps!)
        _aoMudarDados = () => MainThread.BeginInvokeOnMainThread(() =>
        {
            foreach (var chave in TodasAsChaves) _abasSujas.Add(chave);
            AtualizarAbaAtivaSeNecessario();
            AtualizarCabecalhoSync();
        });
        DadosLocais.DadosAlterados += _aoMudarDados;

        _ultimoAcesso = (SessaoUsuario.Perfil, SessaoUsuario.Permissoes);
        _aoMudarSessao = () => MainThread.BeginInvokeOnMainThread(() =>
        {
            ReconstruirBarraDeAbas();
            AtualizarAvatarTopo();
            foreach (var chave in TodasAsChaves) _abasSujas.Add(chave);
            // Só volta para a primeira aba se o acesso mudou de verdade (a sessão é conferida de novo ao voltar de outras telas).
            var acesso = (SessaoUsuario.Perfil, SessaoUsuario.Permissoes);
            if (acesso != _ultimoAcesso)
            {
                _ultimoAcesso = acesso;
                var primeira = _tabItens.Count > 0 ? _tabItens[0].Chave : "inicio";
                IrParaAba(primeira, null);
            }
            else
            {
                AtualizarAbaAtivaSeNecessario();
            }
            AtualizarCabecalhoSync();
        });
        SessaoUsuario.SessaoAlterada += _aoMudarSessao;

        _aoMudarFoto = () => MainThread.BeginInvokeOnMainThread(() =>
        {
            AtualizarAvatarTopo();
            _maisView.Atualizar();
            _ajustesView.Atualizar();
        });
        SessaoUsuario.FotoAlterada += _aoMudarFoto;

        // Monitoramento contínuo do Firebase + faixa de status offline/online
        MonitorFirebaseContinuo.Iniciar();
        _aoMudarConexao = online => MainThread.BeginInvokeOnMainThread(async () =>
        {
            AtualizarCabecalhoSync();
            if (!online)
            {
                _bannerOffline.BackgroundColor = TemaNexus.AvisoSuave;
                _lblBannerOffline.TextColor = TemaNexus.Aviso;
                _lblBannerOffline.Text = "Sem conexão — vendas ficam guardadas e sobem depois";
                _bannerOffline.IsVisible = true;
            }
            else if (_bannerOffline.IsVisible)
            {
                _bannerOffline.BackgroundColor = TemaNexus.OkSuave;
                _lblBannerOffline.TextColor = TemaNexus.Ok;
                _lblBannerOffline.Text = "Conexão restabelecida · sincronizando";
                await Task.Delay(2000);
                _bannerOffline.IsVisible = false;
            }
        });
        MonitorFirebaseContinuo.ConectividadeAlterada += _aoMudarConexao;
        _aoNotificar = msg => MainThread.BeginInvokeOnMainThread(() => MostrarToast(msg));
        MonitorFirebaseContinuo.NovaNotificacao += _aoNotificar;

        _timerSync = Dispatcher.CreateTimer();
        _timerSync.Interval = TimeSpan.FromSeconds(45);
        _timerSync.Tick += async (_, _) => await SincronizarEmSegundoPlanoAsync();
        _timerSync.Start();
    }

    private readonly Action _aoMudarDados;
    private readonly Action _aoMudarSessao;
    private readonly Action _aoMudarFoto;
    private readonly Action<bool> _aoMudarConexao;
    private readonly Action<string> _aoNotificar;
    private (PerfilApp, PermissaoApp) _ultimoAcesso;
    private DateTime _ultimaConferenciaAoAparecer = DateTime.MinValue;
    private DateTime _ultimaChecagemAtualizacao = DateTime.MinValue;
    private bool _desligada;

    /// <summary>Esta tela vai sair (troca de tema recria o app): para o sincronizador e solta os avisos dos serviços.</summary>
    public void Desligar()
    {
        if (_desligada) return;
        _desligada = true;
        _timerSync.Stop();
        DadosLocais.DadosAlterados -= _aoMudarDados;
        SessaoUsuario.SessaoAlterada -= _aoMudarSessao;
        SessaoUsuario.FotoAlterada -= _aoMudarFoto;
        MonitorFirebaseContinuo.ConectividadeAlterada -= _aoMudarConexao;
        MonitorFirebaseContinuo.NovaNotificacao -= _aoNotificar;
    }

    public void BloquearAoRetomar()
    {
        if (!AjustesApp.ExigirDigital || _autenticando) return;
        // Voltando da tela do instalador do Android (atualização): não pede a digital de novo.
        if (DateTime.UtcNow < InstaladorDeApk.IgnorarBloqueioAte) return;
        BloquearEPedirDigital();
    }

    private void BloquearEPedirDigital()
    {
        _bloqueado = true;
        _lblErroDigital.Text = "";
        _telaBloqueio.IsVisible = true;
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(180), async () => await TentarDesbloquearAsync());
    }

    private async Task TentarDesbloquearAsync()
    {
        if (!_bloqueado || _autenticando) return;
        _autenticando = true;
        try
        {
            var (ok, msg) = await BiometriaAndroid.AutenticarAsync();
            if (ok)
            {
                _bloqueado = false;
                _telaBloqueio.IsVisible = false;
                _lblErroDigital.Text = "";
            }
            else
            {
                _lblErroDigital.Text = msg ?? "Toque no botão acima para tentar novamente.";
            }
        }
        finally
        {
            _autenticando = false;
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        AtualizarCabecalhoSync();

        if (App.PularTravaProximaAbertura)
        {
            App.PularTravaProximaAbertura = false;
            _travaInicialFeita = true;
        }
        else if (AjustesApp.ExigirDigital && !_bloqueado && !_travaInicialFeita)
        {
            _travaInicialFeita = true;
            BloquearEPedirDigital();
        }

        MostrarFalhaAnterior();

        // Esta tela "aparece" de novo toda vez que outra tela por cima fecha (nova venda, QR, PDF...).
        // Conferir acesso e sincronizar só na primeira vez e depois de 2 minutos; o timer de 45 s cuida do resto.
        var agora = DateTime.UtcNow;
        if (NuvemDaLoja.Entrou && agora - _ultimaConferenciaAoAparecer >= TimeSpan.FromMinutes(2))
        {
            _ultimaConferenciaAoAparecer = agora;
            _ = ServicoPerfisFirebase.CarregarSessaoDoUsuarioAsync();
            _ = SincronizarEmSegundoPlanoAsync();
        }
        if (NuvemDaLoja.Entrou && !AjustesApp.PerguntouBloqueioInicial)
            _ = PerguntarBloqueioPrimeiraVezAsync();

        // O GitHub aceita 60 consultas por hora por internet: procura atualização no máximo a cada 3 horas (o botão manual continua).
        if (agora - _ultimaChecagemAtualizacao >= TimeSpan.FromHours(3))
        {
            _ultimaChecagemAtualizacao = agora;
            _ = VerificarAtualizacaoAsync(manual: false);
        }
    }

    private async Task PerguntarBloqueioPrimeiraVezAsync()
    {
        if (AjustesApp.PerguntouBloqueioInicial) return;
        AjustesApp.PerguntouBloqueioInicial = true;

        await Task.Delay(900);
        if (_bloqueado || _autenticando) return;

        var ativar = await DisplayAlertAsync(
            "Ativar bloqueio do celular?",
            "Deseja pedir a segurança do seu celular (digital, rosto, padrão/desenho ou senha) toda vez que abrir o Nexus Mobile?",
            "Sim, ativar",
            "Agora não");

        AjustesApp.ExigirDigital = ativar;
        _ajustesView.Atualizar();
        if (ativar)
            MostrarToast("Bloqueio do celular ativado!");
    }

    private void AtualizarAvatarTopo()
    {
        var foto = SessaoUsuario.FotoCaminho;
        if (!string.IsNullOrWhiteSpace(foto) && File.Exists(foto))
        {
            _logoAvatar.Content = new Image
            {
                Source = ImageSource.FromFile(foto),
                Aspect = Aspect.AspectFill,
                WidthRequest = 36,
                HeightRequest = 36
            };
        }
        else
        {
            _logoAvatar.Content = new Label
            {
                Text = "N",
                FontSize = 18,
                FontAttributes = FontAttributes.Bold,
                TextColor = Colors.White,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            };
        }
    }

    private void ReconstruirBarraDeAbas()
    {
        var abas = new List<(string Chave, string Titulo, string Icone)>();
        switch (SessaoUsuario.Perfil)
        {
            case PerfilApp.Cliente:
                abas.Add(("cli-inicio", "Início", IconesNexus.Inicio));
                abas.Add(("cli-catalogo", "Catálogo", IconesNexus.Sacola));
                abas.Add(("cli-compras", "Compras", IconesNexus.Documento));
                abas.Add(("mais", "Perfil", IconesNexus.Engrenagem));
                break;

            case PerfilApp.FuncionarioFabrica:
                abas.Add(("fabrica-hoje", "Hoje", IconesNexus.Inicio));
                abas.Add(("fabrica", "Ordens", IconesNexus.Caixa));
                abas.Add(("fabrica-mat", "Material", IconesNexus.Etiqueta));
                abas.Add(("fabrica-perdas", "Perdas", IconesNexus.Sino));
                abas.Add(("mais", "Perfil", IconesNexus.Engrenagem));
                break;

            case PerfilApp.OperadorDeCaixa:
                if (SessaoUsuario.Tem(PermissaoApp.Caixa))
                    abas.Add(("caixa", "Meu caixa", IconesNexus.Dinheiro));
                if (SessaoUsuario.Tem(PermissaoApp.Vender))
                    abas.Add(("vender", "Vender", IconesNexus.Carrinho));
                abas.Add(("vendas", "Vendas", IconesNexus.Sacola));
                if (SessaoUsuario.Tem(PermissaoApp.Clientes))
                    abas.Add(("clientes", "Clientes", IconesNexus.Etiqueta));
                abas.Add(("mais", "Mais", IconesNexus.Engrenagem));
                break;

            case PerfilApp.Gerente:
                abas.Add(("painel-gerente", "Painel", IconesNexus.Inicio));
                if (SessaoUsuario.Tem(PermissaoApp.Vender) || SessaoUsuario.Tem(PermissaoApp.Caixa))
                    abas.Add(("vendas", "Vendas", IconesNexus.Sacola));
                if (SessaoUsuario.Tem(PermissaoApp.Estoque))
                    abas.Add(("estoque", "Estoque", IconesNexus.Caixa));
                abas.Add(("funcionarios", "Equipe", IconesNexus.Digital));
                abas.Add(("mais", "Mais", IconesNexus.Engrenagem));
                break;

            default: // Administrador, Personalizado
                abas.Add(("inicio", "Início", IconesNexus.Inicio));
                if (SessaoUsuario.Tem(PermissaoApp.Vender) || SessaoUsuario.Tem(PermissaoApp.Caixa))
                    abas.Add(("vendas", "Vendas", IconesNexus.Sacola));
                if (SessaoUsuario.Tem(PermissaoApp.Estoque))
                    abas.Add(("estoque", "Estoque", IconesNexus.Caixa));
                if (SessaoUsuario.EhAdmin || SessaoUsuario.Tem(PermissaoApp.Funcionarios))
                    abas.Add(("funcionarios", "Equipe", IconesNexus.Digital));
                else if (SessaoUsuario.Tem(PermissaoApp.Relatorios))
                    abas.Add(("docs", "Docs", IconesNexus.Documento));
                abas.Add(("mais", "Mais", IconesNexus.Engrenagem));
                break;
        }

        if (abas.Count > 5) abas = abas.Take(5).ToList();

        _tabGrid.Children.Clear();
        _tabGrid.ColumnDefinitions.Clear();
        _tabItens.Clear();

        for (int i = 0; i < abas.Count; i++)
        {
            _tabGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var (chave, titulo, caminhoIco) = abas[i];
            var ativo = chave == _abaAtual || (i == 0 && !abas.Any(a => a.Chave == _abaAtual));
            var cor = ativo ? TemaNexus.Prim : TemaNexus.Leve;

            var ico = IconesNexus.Criar(caminhoIco, cor, 20, 2.0);
            View icoHost = ico;
            if (chave is "mais" or "ajustes")
            {
                _pontoUpdateAba = new BoxView
                {
                    IsVisible = _temAtualizacaoPendente,
                    WidthRequest = 8,
                    HeightRequest = 8,
                    CornerRadius = 4,
                    Color = TemaNexus.Prim,
                    HorizontalOptions = LayoutOptions.End,
                    VerticalOptions = LayoutOptions.Start,
                    Margin = new Thickness(0, 0, -3, 0)
                };
                icoHost = new Grid { WidthRequest = 24, HeightRequest = 22, HorizontalOptions = LayoutOptions.Center, Children = { ico, _pontoUpdateAba } };
            }

            var lbl = new Label
            {
                Text = titulo,
                FontSize = 11,
                FontAttributes = FontAttributes.Bold,
                TextColor = cor,
                HorizontalTextAlignment = TextAlignment.Center,
                LineBreakMode = LineBreakMode.TailTruncation
            };

            var caixa = new Border
            {
                BackgroundColor = ativo ? TemaNexus.SelSuave : Colors.Transparent,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 10 },
                Padding = new Thickness(4, 5),
                Content = new VerticalStackLayout
                {
                    Spacing = 2,
                    HorizontalOptions = LayoutOptions.Center,
                    VerticalOptions = LayoutOptions.Center,
                    Children = { icoHost, lbl }
                }
            };

            var tap = new TapGestureRecognizer();
            var chaveCapturada = chave;
            tap.Tapped += (_, _) => IrParaAba(chaveCapturada, null);
            caixa.GestureRecognizers.Add(tap);

            _tabItens.Add((chave, caixa, ico, lbl));
            _tabGrid.Add(caixa, i, 0);
        }
    }

    private void AtualizarAbaAtivaSeNecessario()
    {
        if (!_abasSujas.Remove(_abaAtual)) return;
        switch (_abaAtual)
        {
            case "inicio": _inicioView.Atualizar(animarNumero: false); break;
            case "painel-gerente": _painelGerenteView.Atualizar(); break;
            case "vendas": _vendasView.Atualizar(); break;
            case "estoque": _estoqueView.Atualizar(); break;
            case "docs": _docsView.Atualizar(); break;
            case "ajustes": _ajustesView.Atualizar(); break;
            case "funcionarios": _funcionariosView.Atualizar(); break;
            case "clientes": _clientesView.Atualizar(); break;
            case "caixa": _meuCaixaView.Atualizar(); break;
            case "fabrica-hoje":
            case "fabrica":
            case "fabrica-mat":
            case "fabrica-perdas":
                _fabricaView.Atualizar();
                break;
            case "cli-inicio":
            case "cli-catalogo":
            case "cli-compras":
                _clientePortalView.Atualizar();
                break;
            case "mais": _maisView.Atualizar(); break;
        }
    }

    private void IrParaAba(string chave, string? filtroEstoque)
    {
        if (chave == "vender")
        {
            AbrirNovaVenda();
            return;
        }

        if (chave == "reservas")
        {
            var reservas = ServicoPerfisFirebase.Reservas;
            var texto = reservas.Count == 0
                ? "Nenhuma reserva feita por clientes ainda."
                : string.Join("\n\n", reservas.Select(r => $"• {r.ClienteNome}: {r.ProdutoNome} (Tam {r.Tamanho}) · {DadosLocais.FormatarMoeda(r.Preco)} · {r.Status}"));
            _ = DisplayAlertAsync("Reservas de clientes", texto, "Fechar");
            return;
        }

        if (chave == "dinheiro")
            chave = "vendas";

        _abaAtual = chave;

        _inicioView.IsVisible = chave == "inicio";
        _painelGerenteView.IsVisible = chave == "painel-gerente";
        _vendasView.IsVisible = chave == "vendas";
        _estoqueView.IsVisible = chave == "estoque";
        _docsView.IsVisible = chave == "docs";
        _ajustesView.IsVisible = chave == "ajustes";
        _funcionariosView.IsVisible = chave == "funcionarios";
        _clientesView.IsVisible = chave == "clientes";
        _meuCaixaView.IsVisible = chave == "caixa";
        _fabricaView.IsVisible = chave is "fabrica-hoje" or "fabrica" or "fabrica-mat" or "fabrica-perdas";
        _clientePortalView.IsVisible = chave is "cli-inicio" or "cli-catalogo" or "cli-compras";
        _maisView.IsVisible = chave == "mais";

        if (chave == "fabrica-hoje") _fabricaView.IrParaSecao("hoje");
        else if (chave == "fabrica") _fabricaView.IrParaSecao("ordens");
        else if (chave == "fabrica-mat") _fabricaView.IrParaSecao("material");
        else if (chave == "fabrica-perdas") _fabricaView.IrParaSecao("perdas");

        if (chave == "cli-inicio") _clientePortalView.DefinirSecao("inicio");
        else if (chave == "cli-catalogo") _clientePortalView.DefinirSecao("catalogo");
        else if (chave == "cli-compras") _clientePortalView.DefinirSecao("compras");

        // Destaca a aba correspondente na barra inferior (subtelas acessadas por "Mais" mantêm "Mais" aceso)
        var chaveDestaque = _tabItens.Any(t => t.Chave == chave) ? chave : "mais";
        for (int i = 0; i < _tabItens.Count; i++)
        {
            var (tabChave, caixa, ico, lbl) = _tabItens[i];
            var ativo = tabChave == chaveDestaque;
            var cor = ativo ? TemaNexus.Prim : TemaNexus.Leve;
            caixa.BackgroundColor = ativo ? TemaNexus.SelSuave : Colors.Transparent;
            ico.Stroke = new SolidColorBrush(cor);
            lbl.TextColor = cor;
            if (ativo) _ = AnimarIconeAbaAsync(ico);
        }

        _abasSujas.Add(chave);
        if (chave == "estoque" && !string.IsNullOrEmpty(filtroEstoque))
        {
            _abasSujas.Remove("estoque");
            _estoqueView.AplicarFiltro(filtroEstoque);
        }
        else
        {
            AtualizarAbaAtivaSeNecessario();
        }
    }

    private void AtualizarCabecalhoSync()
    {
        _lblTituloTopo.Text = $"Olá, {SessaoUsuario.Nome}";
        _bannerPrevia.IsVisible = SessaoUsuario.EmModoPrevia;
        if (SessaoUsuario.EmModoPrevia)
            _lblBannerPrevia.Text = $"Prévia: {PermissoesAppHelper.NomePerfil(SessaoUsuario.Perfil)}";

        if (!MonitorFirebaseContinuo.EstaOnline)
        {
            _syncDot.Color = TemaNexus.Perigo;
            _lblSync.Text = $"{DadosLocais.NomeLoja} · sem internet";
        }
        else if (NuvemDaLoja.Entrou)
        {
            _syncDot.Color = TemaNexus.Ok;
            _lblSync.Text = $"{DadosLocais.NomeLoja} · online";
        }
        else
        {
            _syncDot.Color = TemaNexus.Aviso;
            _lblSync.Text = "Toque em Ajustes para entrar";
        }
    }

    private async Task EscolherPreviaPerfilAsync()
    {
        if (!SessaoUsuario.EhAdminReal) return;
        var esc = await DisplayActionSheetAsync(
            "Visualizar o app como qual perfil?",
            "Cancelar",
            null,
            "Administrador (seu perfil real)",
            "Gerente (Painel + Aprovações)",
            "Operador de caixa (Meu caixa)",
            "Funcionário da fábrica (Hoje + Ordens)",
            "Cliente (Limite + Catálogo + Compras)");

        if (string.IsNullOrWhiteSpace(esc) || esc == "Cancelar") return;

        var alvo = esc switch
        {
            "Gerente (Painel + Aprovações)" => PerfilApp.Gerente,
            "Operador de caixa (Meu caixa)" => PerfilApp.OperadorDeCaixa,
            "Funcionário da fábrica (Hoje + Ordens)" => PerfilApp.FuncionarioFabrica,
            "Cliente (Limite + Catálogo + Compras)" => PerfilApp.Cliente,
            _ => PerfilApp.Administrador
        };

        SessaoUsuario.IniciarPreviaPerfil(alvo);
        await Navigation.PushModalAsync(new RecepcaoPerfilPage(alvo, SessaoUsuario.Nome), animated: false);
    }

    private async Task AbrirConectarErpAsync()
    {
        var modal = new ConectarErpPage();
        await Navigation.PushModalAsync(modal);
        var conectou = await modal.Conectou;
        await Navigation.PopModalAsync();

        AtualizarCabecalhoSync();
        _ajustesView.Atualizar();
        if (conectou)
        {
            MostrarToast("Conectado ao Firebase do ERP PDV Life!");
            if (!AjustesApp.PerguntouBloqueioInicial)
                _ = PerguntarBloqueioPrimeiraVezAsync();
        }
    }

    private static async Task AnimarIconeAbaAsync(View icone)
    {
        await icone.ScaleToAsync(1.16, 110, Easing.CubicOut);
        await icone.ScaleToAsync(1.0, 150, Easing.SpringOut);
    }

    private async Task<string?> LerCodigoBarrasParaEstoqueAsync()
    {
        var leitor = new LeitorPage();
        await Navigation.PushModalAsync(leitor);
        var codigo = await leitor.Resultado;
        await Navigation.PopModalAsync();
        return codigo;
    }

    private async Task AnimarSincronizacaoTopoAsync()
    {
        _syncBarraFina.IsVisible = true;
        _syncDot.Color = TemaNexus.Prim;
        while (_sincronizandoVisual)
        {
            var largura = Width > 0 ? Width : 380;
            _syncBarraFina.TranslationX = -110;
            await Task.WhenAll(
                _syncBarraFina.TranslateToAsync(largura + 20, 0, 720, Easing.CubicInOut),
                _icoSyncTopo.RelRotateToAsync(360, 720, Easing.Linear));
        }
        _icoSyncTopo.Rotation = 0;
        _syncBarraFina.IsVisible = false;
    }

    private async Task SincronizarManualAsync()
    {
        if (!NuvemDaLoja.Entrou) { await AbrirConectarErpAsync(); return; }
        if (_sincronizandoVisual) return;
        _sincronizandoVisual = true;
        _lblSync.Text = "Sincronizando com o Firebase...";
        _ = AnimarSincronizacaoTopoAsync();
        try
        {
            var (reenviadas, restantes) = await FilaVendasOffline.ReenviarPendentesAsync(incluirParadas: true);
            var res = await LeitorErpFirebase.SincronizarAgoraAsync(notificarNovas: false);
            if (reenviadas > 0)
                MostrarToast($"{reenviadas} venda(s) offline enviada(s)!");
            else if (restantes > 0)
                MostrarToast($"{restantes} venda(s) na fila offline aguardando envio.");
            else
                MostrarToast(res.Sucesso ? res.Mensagem : $"Falha: {res.Mensagem}");
        }
        finally
        {
            _sincronizandoVisual = false;
            AtualizarCabecalhoSync();
        }
    }

    private async Task SincronizarEmSegundoPlanoAsync()
    {
        if (!NuvemDaLoja.Entrou) return;
        var (reenviadas, _) = await FilaVendasOffline.ReenviarPendentesAsync();
        if (reenviadas > 0)
            MostrarToast($"{reenviadas} venda(s) offline enviada(s) automaticamente!");
        var res = await LeitorErpFirebase.SincronizarAgoraAsync(notificarNovas: true);
        if (res.Sucesso && res.NovasVendas.Count > 0)
        {
            var ultima = res.NovasVendas[0];
            MostrarToast($"Nova venda: {DadosLocais.FormatarMoeda(ultima.Total)} ({ultima.FormaPagamento})");
        }
        AtualizarCabecalhoSync();
    }

    private async void AbrirNovaVenda()
    {
        if (!SessaoUsuario.Tem(PermissaoApp.Vender))
        {
            await DisplayAlertAsync("Sem permissão", "Sua conta não tem permissão para registrar vendas. Peça ao administrador para liberar.", "OK");
            return;
        }

        var modal = new NovaVendaPage();
        await Navigation.PushModalAsync(modal);
        var venda = await modal.Resultado;
        await Navigation.PopModalAsync();

        if (venda is null) return;
        MostrarToast($"Venda #{venda.Id} registrada!");

        // Tela animada de Venda Concluída (✓ verde, WhatsApp PDF, Presente e + Nova venda)
        var concluida = new VendaConcluidaPage(venda, AbrirNovaVenda);
        await Navigation.PushModalAsync(concluida);
    }

    private async Task AbrirDetalhesVendaAsync(VendaMobile venda)
    {
        var msg = DadosLocais.MensagemComprovante(venda);
        var opcoes = new List<string>
        {
            "Enviar comprovante (PDF + mensagem)",
            "Comprovante de presente (sem preços)",
            "Ver mensagem do comprovante"
        };
        if (SessaoUsuario.Tem(PermissaoApp.CancelarVendas))
            opcoes.Add("Cancelar venda");

        var acao = await DisplayActionSheetAsync(
            $"Venda #{venda.Id} · {DadosLocais.FormatarMoeda(venda.Total)}",
            "Fechar",
            null,
            opcoes.ToArray());

        if (acao == "Enviar comprovante (PDF + mensagem)")
            await EnviarComprovanteVendaAsync(venda);
        else if (acao == "Comprovante de presente (sem preços)")
            await EnviarComprovantePresenteAsync(venda);
        else if (acao == "Ver mensagem do comprovante")
            await DisplayAlertAsync($"Mensagem · Venda #{venda.Id}", msg, "OK");
        else if (acao == "Cancelar venda")
            await CancelarVendaFluxoAsync(venda);
    }

    private async Task TrocarFotoPerfilAsync()
    {
        var temFoto = !string.IsNullOrWhiteSpace(SessaoUsuario.FotoCaminho) && File.Exists(SessaoUsuario.FotoCaminho);
        var opcoes = new List<OpcaoDaFolha>
        {
            new("galeria", "Escolher da galeria", "Usar uma foto que já está no celular", FolhaDeOpcoesPage.IconeGaleria),
            new("camera", "Tirar foto agora", "Abrir a câmera do celular", FolhaDeOpcoesPage.IconeCamera)
        };
        if (temFoto)
            opcoes.Add(new("remover", "Remover foto", "Voltar a mostrar a inicial do nome", FolhaDeOpcoesPage.IconeLixeira, Perigo: true));

        // Foto atual (ou a inicial) no alto da folha, para ver o que vai mudar.
        var nome = string.IsNullOrWhiteSpace(SessaoUsuario.Nome) ? "?" : SessaoUsuario.Nome.Trim();
        var atual = new Border
        {
            WidthRequest = 48,
            HeightRequest = 48,
            StrokeThickness = 2,
            Stroke = TemaNexus.Prim,
            BackgroundColor = TemaNexus.Navy,
            StrokeShape = new Ellipse(),
            Content = temFoto
                ? new Image { Source = ImageSource.FromFile(SessaoUsuario.FotoCaminho), Aspect = Aspect.AspectFill }
                : new Label
                {
                    Text = nome[..1].ToUpperInvariant(),
                    FontSize = 20,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Colors.White,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center
                }
        };

        var escolha = await FolhaDeOpcoesPage.MostrarAsync(Navigation, "Foto do perfil", "Aparece no topo do app e para a equipe", opcoes, atual);
        if (escolha is null) return;

        if (escolha == "remover")
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(SessaoUsuario.FotoCaminho) && File.Exists(SessaoUsuario.FotoCaminho))
                    File.Delete(SessaoUsuario.FotoCaminho);
            }
            catch { }
            SessaoUsuario.FotoCaminho = "";
            MostrarToast("Foto removida.");
            return;
        }

        try
        {
            FileResult? foto = null;
            if (escolha == "camera" && MediaPicker.Default.IsCaptureSupported)
                foto = await MediaPicker.Default.CapturePhotoAsync(new MediaPickerOptions { Title = "Foto do perfil" });
            else
                foto = await MediaPicker.Default.PickPhotoAsync(new MediaPickerOptions { Title = "Escolher foto do perfil" });

            if (foto is null) return;

            var destino = System.IO.Path.Combine(FileSystem.AppDataDirectory, $"foto_perfil_{DateTime.UtcNow.Ticks}.jpg");
            await using var origem = await foto.OpenReadAsync();
            await using var destStream = File.Create(destino);
            await origem.CopyToAsync(destStream);

            // Limpa foto antiga se existir
            var antiga = SessaoUsuario.FotoCaminho;
            SessaoUsuario.FotoCaminho = destino;
            if (!string.IsNullOrWhiteSpace(antiga) && antiga != destino && File.Exists(antiga))
            {
                try { File.Delete(antiga); } catch { }
            }

            MostrarToast("Foto de perfil atualizada!");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Foto do perfil", $"Não foi possível carregar a foto: {ex.Message}", "OK");
        }
    }

    private async Task CadastrarNovoFuncionarioAsync()
    {
        if (!SessaoUsuario.EhAdmin)
        {
            await DisplayAlertAsync("Apenas Administrador", "Somente o administrador pode cadastrar novos funcionários.", "OK");
            return;
        }

        var nome = await DisplayPromptAsync("Novo funcionário", "Nome completo (obrigatório):", "Continuar", "Cancelar", placeholder: "Ex.: João Silva");
        if (string.IsNullOrWhiteSpace(nome)) return;

        var celular = await DisplayPromptAsync("Celular / WhatsApp", "Celular (obrigatório):", "Continuar", "Cancelar", placeholder: "(81) 99999-0000", keyboard: Keyboard.Telephone);
        if (string.IsNullOrWhiteSpace(celular)) return;

        var cargoEsc = await DisplayActionSheetAsync("Cargo do funcionário", "Cancelar", null,
            "Operador de caixa",
            "Gerente",
            "Funcionário da fábrica",
            "Administrador");
        if (string.IsNullOrWhiteSpace(cargoEsc) || cargoEsc == "Cancelar") return;

        var perfil = cargoEsc switch
        {
            "Administrador" => PerfilApp.Administrador,
            "Gerente" => PerfilApp.Gerente,
            "Funcionário da fábrica" => PerfilApp.FuncionarioFabrica,
            _ => PerfilApp.OperadorDeCaixa
        };

        var email = await DisplayPromptAsync("E-mail (opcional)", "Não é obrigatório — usado se for entrar com e-mail no app:", "Continuar", "Pular", placeholder: "nome@loja.com", keyboard: Keyboard.Email) ?? "";
        var cpf = await DisplayPromptAsync("CPF (opcional)", "Não é obrigatório:", "Salvar", "Pular", placeholder: "000.000.000-00", keyboard: Keyboard.Numeric) ?? "";

        var novo = new FuncionarioMobile(
            "mb-func-" + Guid.NewGuid().ToString("N")[..10],
            nome.Trim(),
            celular.Trim(),
            email.Trim(),
            cpf.Trim(),
            perfil,
            PermissoesAppHelper.PadraoDoPerfil(perfil),
            false,
            "");

        var (ok, msg) = await ServicoPerfisFirebase.SalvarFuncionarioAsync(novo, novo: true);
        if (!ok)
        {
            await DisplayAlertAsync("Erro ao salvar", msg, "OK");
            return;
        }

        _funcionariosView.Atualizar();
        MostrarToast($"{novo.Nome} cadastrado como {PermissoesAppHelper.NomePerfil(perfil)}!");
    }

    private async Task AbrirDetalhesFuncionarioAsync(FuncionarioMobile f)
    {
        if (SessaoUsuario.EhAdmin)
        {
            var modal = new PermissoesFuncionarioPage(f);
            await Navigation.PushModalAsync(modal);
            modal.Disappearing += (_, _) => _funcionariosView.Atualizar();
            return;
        }

        var status = f.Suspenso ? "Acesso suspenso" : "Ativo";
        await DisplayAlertAsync(
            f.Nome,
            $"Cargo: {PermissoesAppHelper.NomePerfil(f.Perfil)}\n" +
            $"Celular: {(string.IsNullOrWhiteSpace(f.Celular) ? "Não informado" : f.Celular)}\n" +
            $"E-mail: {(string.IsNullOrWhiteSpace(f.Email) ? "Não informado" : f.Email)}\n" +
            $"Situação: {status}\n\n" +
            "Somente o administrador pode alterar permissões.",
            "Fechar");
    }

    private async Task CadastrarNovoClienteAsync()
    {
        var nome = await DisplayPromptAsync("Novo cliente", "Nome completo (obrigatório):", "Continuar", "Cancelar", placeholder: "Ex.: Maria Clara");
        if (string.IsNullOrWhiteSpace(nome)) return;

        var celular = await DisplayPromptAsync("Celular / WhatsApp", "Celular (obrigatório):", "Continuar", "Cancelar", placeholder: "(81) 99999-0000", keyboard: Keyboard.Telephone);
        if (string.IsNullOrWhiteSpace(celular)) return;

        // E-mail e CPF são opcionais ("Não é obrigatório")
        _ = await DisplayPromptAsync("CPF ou E-mail (opcional)", "Não é obrigatório — pode tocar em Pular:", "Salvar", "Pular", placeholder: "Opcional");

        var (ok, msg, _) = await EnviadorDeVenda.CadastrarClienteRapidoAsync(nome.Trim(), celular.Trim());
        if (!ok)
        {
            await DisplayAlertAsync("Não foi possível cadastrar", msg, "OK");
            return;
        }

        _clientesView.Atualizar();
        MostrarToast(msg);
    }

    private async Task AbrirDetalhesClienteAsync(ClienteMobile c)
    {
        var disponivel = Math.Max(0, c.LimiteCredito - c.SaldoDevedor);
        var resumo = $"Celular: {(string.IsNullOrWhiteSpace(c.Telefone) ? "Não informado" : c.Telefone)}\n" +
                     $"Tipo: {(c.AtacadoPadrao ? "Atacado" : "Varejo")}\n" +
                     $"Limite: {DadosLocais.FormatarMoeda(c.LimiteCredito)}\n" +
                     $"Em aberto: {DadosLocais.FormatarMoeda(c.SaldoDevedor)}\n" +
                     $"Disponível: {DadosLocais.FormatarMoeda(disponivel)}";

        var opcoes = new List<string> { "Ver resumo" };
        if (c.SaldoDevedor > 0 && !string.IsNullOrWhiteSpace(c.Telefone))
            opcoes.Add("Enviar lembrete no WhatsApp");
        if (SessaoUsuario.Tem(PermissaoApp.Vender))
            opcoes.Add("Nova venda");

        var acao = await DisplayActionSheetAsync(c.Nome, "Fechar", null, opcoes.ToArray());
        if (acao == "Ver resumo")
        {
            await DisplayAlertAsync(c.Nome, resumo, "OK");
        }
        else if (acao == "Enviar lembrete no WhatsApp")
        {
            var digits = new string(c.Telefone.Where(char.IsDigit).ToArray());
            if (digits.Length is 10 or 11) digits = "55" + digits;
            var msg = Uri.EscapeDataString($"Olá {c.Nome}! Aqui é da {DadosLocais.NomeLoja}. Passando para lembrar do seu saldo em aberto de {DadosLocais.FormatarMoeda(c.SaldoDevedor)}. Se precisar da chave Pix, é só responder por aqui!");
            try { await Launcher.Default.OpenAsync($"https://wa.me/{digits}?text={msg}"); }
            catch { MostrarToast("Não foi possível abrir o WhatsApp."); }
        }
        else if (acao == "Nova venda")
        {
            AbrirNovaVenda();
        }
    }

    private async Task PagarParcelaPixAsync(decimal valor)
    {
        var chave = AjustesApp.ChavePix;
        if (string.IsNullOrWhiteSpace(chave))
        {
            await DisplayAlertAsync("Pix não configurado", "A loja ainda não cadastrou a chave Pix nos Ajustes.", "OK");
            return;
        }

        var modal = new PixQrPage(valor, chave, DadosLocais.NomeLoja, AjustesApp.CidadeLoja);
        await Navigation.PushModalAsync(modal);
        var pago = await modal.Confirmado;
        await Navigation.PopModalAsync();
        if (pago)
            MostrarToast("Pagamento Pix informado! A loja vai confirmar em instantes.");
    }

    private async Task CancelarVendaFluxoAsync(VendaMobile venda)
    {
        var motivo = await DisplayPromptAsync(
            $"Cancelar venda #{venda.Id}",
            "Informe o motivo do cancelamento (mínimo 3 letras):",
            "Continuar",
            "Voltar",
            placeholder: "Ex.: Cliente desistiu / erro de lançamento");
        if (string.IsNullOrWhiteSpace(motivo)) return;
        if (motivo.Trim().Length < 3)
        {
            await DisplayAlertAsync("Motivo muito curto", "Digite pelo menos 3 letras no motivo.", "OK");
            return;
        }

        var devolver = await DisplayAlertAsync(
            "Devolver ao estoque?",
            $"Deseja devolver as peças da venda #{venda.Id} ({DadosLocais.FormatarMoeda(venda.Total)}) para o estoque da loja?",
            "Sim, devolver peças",
            "Não devolver");

        var res = await EnviadorDeVenda.CancelarVendaAsync(venda, motivo.Trim(), devolver);
        if (!res.Sucesso)
        {
            await DisplayAlertAsync("Não foi possível cancelar", res.Mensagem, "OK");
            return;
        }

        DadosLocais.RemoverVendaLocal(venda);
        MostrarToast($"Venda #{venda.Id} cancelada!");
    }

    private async Task EnviarComprovantePresenteAsync(VendaMobile venda)
    {
        try
        {
            await GeradorPdfAndroid.CompartilharComprovantePresenteAsync(venda);
            MostrarToast($"Comprovante de presente #{venda.Id} pronto!");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Erro ao gerar PDF", ex.Message, "OK");
        }
    }

    private async Task AbrirDetalhesProdutoAsync(ProdutoMobile p)
    {
        var acao = await DisplayActionSheetAsync(
            $"{p.Nome} · {DadosLocais.FormatarMoeda(p.PrecoVenda)}",
            "Fechar",
            null,
            "Ver ficha e grade de tamanhos",
            "Imprimir etiqueta 50×75 mm (com preço)",
            "Imprimir etiqueta 50×75 mm (sem preço)");

        if (acao == "Ver ficha e grade de tamanhos")
        {
            var grade = string.Join("\n", p.Grade.Select(kv => $"• Tamanho {kv.Key}: {kv.Value} un."));
            var texto = $"Referência: {p.Referencia}\n" +
                        $"Categoria: {p.Categoria}\n" +
                        $"Varejo: {DadosLocais.FormatarMoeda(p.PrecoVenda)}" +
                        (p.PrecoAtacado > 0 ? $" · Atacado: {DadosLocais.FormatarMoeda(p.PrecoAtacado)}" : "") +
                        $"\nCusto: {DadosLocais.FormatarMoeda(p.PrecoCusto)} · Margem: {p.MargemPercentual:0}%\n" +
                        $"Estoque total: {p.EstoqueTotal} un. (Mínimo: {p.EstoqueMinimo})\n" +
                        (string.IsNullOrWhiteSpace(p.CodigoBarras) ? "" : $"Cód. barras: {p.CodigoBarras}\n") +
                        $"\nGrade de tamanhos:\n{grade}";

            await DisplayAlertAsync(p.Nome, texto, "Fechar");
        }
        else if (acao is "Imprimir etiqueta 50×75 mm (com preço)" or "Imprimir etiqueta 50×75 mm (sem preço)")
        {
            var comPreco = acao.Contains("com preço");
            var tam = "ÚN";
            if (p.Grade.Count > 0)
            {
                var tams = p.Grade.Keys.ToArray();
                var esc = tams.Length == 1 ? tams[0] : await DisplayActionSheetAsync("Escolha o tamanho da etiqueta", "Cancelar", null, tams);
                if (string.IsNullOrEmpty(esc) || esc == "Cancelar") return;
                tam = esc;
            }
            var qtdTxt = await DisplayPromptAsync("Quantas etiquetas?", "Quantidade de cópias (1 a 30):", "Gerar PDF", "Cancelar", initialValue: "1", keyboard: Keyboard.Numeric);
            if (string.IsNullOrWhiteSpace(qtdTxt)) return;
            var copias = int.TryParse(qtdTxt.Trim(), out var n) ? Math.Clamp(n, 1, 30) : 1;
            try
            {
                await GeradorPdfAndroid.CompartilharEtiquetaAsync(p, tam, copias, comPreco);
                MostrarToast($"Etiqueta de {p.Nome} pronta!");
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("Erro ao gerar etiqueta", ex.Message, "OK");
            }
        }
    }

    private async Task EnviarComprovanteVendaAsync(VendaMobile venda)
    {
        try
        {
            await GeradorPdfAndroid.CompartilharComprovanteAsync(venda);
            MostrarToast($"PDF oficial #{venda.Id} pronto!");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Erro ao gerar PDF", ex.Message, "OK");
        }
    }

    private async Task EnviarRelatorioAsync(RelatorioMobile relatorio)
    {
        try
        {
            await GeradorPdfAndroid.CompartilharRelatorioAsync(relatorio);
            MostrarToast($"PDF \"{relatorio.Titulo}\" pronto!");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Erro ao gerar PDF", ex.Message, "OK");
        }
    }

    /// <summary>Se o app fechou sozinho da última vez, mostra o que foi anotado (para o Lucas mandar para a gente).</summary>
    private async void MostrarFalhaAnterior()
    {
        if (_mostrouFalhaAnterior) return;
        _mostrouFalhaAnterior = true;
        var falha = RegistroDeFalhas.LerELimpar();
        if (falha is null) return;
        try
        {
            var resumo = falha.Length > 700 ? falha[..700] + "…" : falha;
            if (await DisplayAlertAsync("O app fechou sozinho da última vez", resumo, "Copiar", "Fechar"))
                await Clipboard.Default.SetTextAsync(falha);
        }
        catch (Exception erro)
        {
            System.Diagnostics.Debug.WriteLine("falha anterior: " + erro.Message);
        }
    }

    private async Task AbrirTelaAtualizacaoAsync()
    {
        await MainThread.InvokeOnMainThreadAsync(async () =>
        {
            if (Navigation.ModalStack.Any(p => p is AtualizacaoPage)) return;
            var modal = new AtualizacaoPage(_versaoDisponivel);
            await Navigation.PushModalAsync(modal, animated: false);
        });
    }

    private async Task VerificarAtualizacaoAsync(bool manual)
    {
        if (manual)
        {
            await AbrirTelaAtualizacaoAsync();
            return;
        }

        if (_atualizando) return;
        if (DateTime.UtcNow - _ultimaChecagemUpdateUtc < TimeSpan.FromMinutes(5)) return;
        _ultimaChecagemUpdateUtc = DateTime.UtcNow;
        _atualizando = true;
        InstaladorDeApk.Falhou -= AoFalharInstalacao;
        InstaladorDeApk.Falhou += AoFalharInstalacao;
        try
        {
            // Deixa o app abrir, sincronizar e desbloquear antes de mostrar o pop-up de atualização.
            await Task.Delay(2500);
            while (_bloqueado || _autenticando) await Task.Delay(800);

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var atual = NexusLS.Core.Atualizacao.VersaoPrograma.TryParse(AppInfo.Current.VersionString, out var v) ? v : default;
            var nova = await AtualizadorDoApp.VerificarAsync(http, atual);
            if (nova is null) return;

            var verStr = nova.Versao.ToString();
            _versaoDisponivel = nova;

            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                _temAtualizacaoPendente = true;
                _ajustesView.MarcarAtualizacaoDisponivel(verStr);
                if (_pontoUpdateAba is not null) _pontoUpdateAba.IsVisible = true;
            });

            // Sempre abre o pop-up de atualização direto na tela (sem banner poluindo o Início)
            if (_versaoPopupMostrada != verStr)
            {
                _versaoPopupMostrada = verStr;
                await AbrirTelaAtualizacaoAsync();
            }
        }
        catch (Exception erro)
        {
            RegistroDeFalhas.Gravar("Atualização", erro);
            System.Diagnostics.Debug.WriteLine("atualização: " + erro.Message);
        }
        finally
        {
            _atualizando = false;
        }
    }

    private async void AoFalharInstalacao(string mensagem)
    {
        try { await DisplayAlertAsync("Atualização", mensagem, "OK"); }
        catch (Exception erro) { System.Diagnostics.Debug.WriteLine("aviso de falha: " + erro.Message); }
    }

    private async void MostrarToast(string texto)
    {
        _toastCts?.Cancel();
        _toastCts = new CancellationTokenSource();
        var ct = _toastCts.Token;

        _toastTexto.Text = texto;
        _toast.IsVisible = true;
        await _toast.FadeToAsync(1, 160, Easing.CubicOut);

        try { await Task.Delay(2300, ct); } catch (TaskCanceledException) { return; }

        await _toast.FadeToAsync(0, 160, Easing.CubicOut);
        _toast.IsVisible = false;
    }
}
