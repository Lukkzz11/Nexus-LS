using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using NexusLS.Core.Importacao.Erp;
using NexusLS.Core.Services;
using NexusLS.Core.Sincronizacao;
using NexusLS.Core.Sincronizacao.Firebase;
using NexusLS.Core.Sincronizacao.Operacional;

namespace NexusLS.App.Views;

/// <summary>
/// "Conectar banco de dados": escolhe a conta/projeto do Firebase. Três contas:
/// (1) o ERP PDV Life, o mesmo banco da loja (projeto e empresa já vêm do erp.json; SOMENTE LEITURA, com "Testar
/// conexão" que entra com o e-mail e a senha do ERP digitados aqui e confirma a leitura);
/// (2) o catálogo online do Nexus (projeto próprio); (3) a nuvem operacional (vendas; projeto próprio).
/// Montada em código, como as janelas de login. A chave da API do ERP nunca aparece na tela (campo oculto) e a senha
/// digitada não é guardada; a senha do catálogo vai protegida pelo Windows.
/// </summary>
public sealed class ConexaoBancoWindow : Window
{
    private readonly ConfiguracaoFirebaseStore _firebase;
    private readonly ConfiguracaoOperacionalStore _operacional;
    private readonly ConfiguracaoErpStore? _erp;
    private readonly ContaErp? _contaErp;

    private readonly ComboBox _conta = new() { MinHeight = 34, Margin = new Thickness(0, 3, 0, 14) };
    private readonly StackPanel _painelErp = new(), _painelCatalogo = new(), _painelOperacional = new();

    private readonly TextBox _projeto = Campo(), _chave = Campo(), _email = Campo(), _bucket = Campo();
    private readonly PasswordBox _senha = Senha();
    private readonly TextBox _opProjeto = Campo(), _opChave = Campo(), _opLoja = Campo();
    private readonly TextBox _erpProjeto = Campo(), _erpEmpresa = Campo(), _erpEmail = Campo();
    private readonly PasswordBox _erpChave = Senha(), _erpSenha = Senha();
    private readonly TextBlock _erpChaveEstado = new() { FontSize = 11, Opacity = 0.7, Margin = new Thickness(0, -6, 0, 10), TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _erpGoogleId = Campo(), _erpGoogleSegredo = Campo();
    private readonly TextBlock _googleTexto = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private CancellationTokenSource? _googleCts;
    private readonly Button _erpGoogle = new() { Content = "Entrar com Google", Padding = new Thickness(16, 8, 16, 8), MinWidth = 180, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 10) };
    private readonly Button _testar = new() { Content = "Conectar", Padding = new Thickness(16, 8, 16, 8), MinWidth = 140, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _erpAviso = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), MinHeight = 20 };
    private readonly CheckBox _erpReceber = new() { Content = new TextBlock { Text = "Receber o que os outros PCs e o celular fizerem", TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 4, 0, 6) };
    private readonly CheckBox _erpGravar = new() { Content = new TextBlock { Text = "Enviar o que for feito neste PC", TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 4, 0, 6) };
    private readonly CheckBox _erpBuscar = new() { Content = new TextBlock { Text = "Buscar a nuvem sozinho a cada 1 minuto", TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 0, 0, 6) };
    private readonly CheckBox _erpHistorico = new() { Content = new TextBlock { Text = "Enviar também o histórico deste PC", TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 0, 0, 6) };
    private readonly Button _importarErp = new() { Content = "Trazer dados agora", Padding = new Thickness(16, 8, 16, 8), MinWidth = 140, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _importarAviso = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), MinHeight = 20 };
    private readonly CheckBox _erpTeste = new() { Content = new TextBlock { Text = "Modo teste (nada vai para o Firebase)", TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBlock _erpGravarAviso = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8, Margin = new Thickness(0, 0, 0, 8),
        Text = "Atenção: isto grava no banco REAL da loja. Para só testar neste PC, deixe desmarcado ou ligue o Modo teste. O Nexus só cria vendas novas (nunca sobrescreve), baixa o estoque e atualiza só o cadastro de clientes e produtos." };
    private readonly TextBlock _estadoEnvio = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 0, 0, 4) };
    private readonly TextBlock _estadoBusca = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly Button _enviarErp = new() { Content = "Enviar tudo agora", Padding = new Thickness(16, 8, 16, 8), MinWidth = 140, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Button _parear = new() { Content = "Parear o celular (QR)", Padding = new Thickness(14, 7, 14, 7), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
    private readonly Button _parearMobile = new() { Content = "Mostrar o QR do celular", Padding = new Thickness(14, 7, 14, 7), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 10) };
    private readonly Button _parearErp = new() { Content = "Parear o celular (QR)", Padding = new Thickness(14, 7, 14, 7), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 10) };
    private readonly Button _colar = new() { Content = "Colar configuração do Firebase", Padding = new Thickness(14, 7, 14, 7), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 14) };
    private readonly Button _colarFirebase = new() { Content = "Colar configuração do Firebase", Padding = new Thickness(14, 7, 14, 7), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) };
    private readonly TextBlock _avisoMais = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), MinHeight = 20 };
    private readonly TextBlock _aviso = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), MinHeight = 20 };

    public ConexaoBancoWindow(ConfiguracaoFirebaseStore firebase, ConfiguracaoOperacionalStore operacional,
        ConfiguracaoErpStore? erp = null, ContaErp? contaErp = null)
    {
        _firebase = firebase;
        _operacional = operacional;
        _erp = erp ?? PadraoDoPrograma(s => s.ErpConfig);
        _contaErp = contaErp ?? PadraoDoPrograma(s => s.ContaErp);
        Title = "Nexus LS · Conexão com a nuvem";
        // Maior (era 840x560 e ficava apertada) e redimensionável; nunca maior que a área útil da tela.
        var area = SystemParameters.WorkArea;
        Width = Math.Min(1400, area.Width - 40);
        Height = Math.Min(940, area.Height - 30);
        MinWidth = Math.Min(900, Width);
        MinHeight = Math.Min(620, Height);
        ResizeMode = ResizeMode.CanResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "CorFundo");
        SetResourceReference(ForegroundProperty, "CorTexto");

        var f = firebase.Carregar();
        _projeto.Text = f.ProjectId; _chave.Text = f.ApiKey; _email.Text = f.Email; _bucket.Text = f.Bucket;
        var o = operacional.Carregar();
        _opProjeto.Text = o.ProjectId; _opChave.Text = o.ApiKey; _opLoja.Text = o.LojaId;
        var e = _erp?.Carregar() ?? new ConfiguracaoErp();
        var erpConfigurado = e.EstaCompleta;
        _erpProjeto.Text = e.ProjectId; _erpEmpresa.Text = e.EmpresaId;
        _erpGoogleId.Text = e.GoogleClientId; _erpGoogleSegredo.Text = e.GoogleClientSecret;
        _erpGravar.IsChecked = e.GravacaoAtivada;
        _erpReceber.IsChecked = e.Recebe;
        _erpBuscar.IsChecked = e.BuscarSozinho;
        _erpTeste.IsChecked = e.ModoTeste;
        _erpHistorico.IsChecked = e.GravacaoAtivada && e.EnviarAPartirDe is null; // sem data de início = tudo vai
        _erpEmail.Text = _contaErp?.Email ?? "";
        _erpChaveEstado.Text = string.IsNullOrWhiteSpace(e.ApiKey)
            ? "Em branco: o Nexus usa a chave do Firebase da loja."
            : "Chave da API salva neste computador (oculta). Deixe em branco para manter.";
        _erpChaveEstado.Opacity = 1;
        _erpChaveEstado.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        _erpGravarAviso.Opacity = 1;
        _erpGravarAviso.SetResourceReference(TextBlock.ForegroundProperty, "CorAviso");

        foreach (var item in new[]
        {
            "Firebase (e enviar, se permitido)",
            "Catálogo online (projeto próprio da loja)",
            "Nuvem das vendas (projeto próprio da loja)"
        }) _conta.Items.Add(item);
        _conta.SelectedIndex = erpConfigurado || (string.IsNullOrWhiteSpace(f.ProjectId) && string.IsNullOrWhiteSpace(o.ProjectId)) ? 0 : 1;
        _conta.SelectionChanged += (_, _) => MostrarPainel();
        _conta.Visibility = Visibility.Collapsed; // a escolha agora é pelos cartões de cima (8.14); a lista fica por trás

        _testar.SetResourceReference(StyleProperty, "BotaoPrimario");
        _importarErp.SetResourceReference(StyleProperty, "BotaoPrimario");
        foreach (var b in new[] { _enviarErp, _parear, _parearErp, _colar })
        {
            b.SetResourceReference(StyleProperty, "BotaoSecundario");
            b.Padding = new Thickness(14, 7, 14, 7);
        }
        _parearMobile.SetResourceReference(StyleProperty, "BotaoPrimario");
        _colar.Margin = new Thickness(0, 0, 0, 4);
        _parear.Margin = new Thickness(0, 4, 0, 0);
        _parearErp.Margin = new Thickness(0, 4, 0, 0);
        _testar.Margin = new Thickness(0, 4, 0, 0);
        _erpGravar.Margin = new Thickness(0, 0, 0, 6);

        // Cada conexão: o essencial no cartão, o que é técnico em "Avançado" (aberto se ainda não está ligada).
        Preencher(_painelCatalogo,
            Cartao(
                Secao("Catálogo online"),
                Texto("A vitrine da loja na internet. Usa um projeto só dela, nunca o do Firebase."),
                Rotulo("E-mail do login do catálogo"), _email,
                Rotulo(f.SenhaProtegida is null ? "Senha" : "Senha (em branco mantém a salva)"), _senha),
            Avancado("Avançado · dados do projeto", true,
                Rotulo("ID do projeto (ex.: minha-loja-1a2b3)"), _projeto,
                Rotulo("Chave da API (Web API Key)"), _chave,
                Rotulo("Bucket do Storage (opcional)"), _bucket));
        Preencher(_painelOperacional,
            Cartao(
                Secao("Nexus Mobile"),
                Texto("Mostra um QR Code. No celular, toque em \"Ler QR do Nexus\" e pronto: ele já vem com o Firebase da loja. Para o celular entrar sozinho, sem digitar e-mail e senha, preencha o login na janela do QR."),
                Texto("O celular lê as vendas, os produtos e os clientes do ERP. A venda feita no celular também vai para o ERP."),
                _parearMobile),
            Avancado("Avançado · nuvem própria das vendas (antiga, normalmente deixe vazio)", true,
                Texto("Só preencha se a loja usar um projeto só das vendas do celular. Vazio desliga."),
                Rotulo("Código da loja"), _opLoja,
                Rotulo("ID do projeto"), _opProjeto,
                Rotulo("Chave da API"), _opChave, _parear));

        // Tela principal: três cartões com a situação de cada conexão; "Conectar/Editar" abre o painel lateral de cadastro.
        var fechar = new Button { Content = "Fechar" };
        fechar.SetResourceReference(StyleProperty, "BotaoSecundario");
        fechar.Click += (_, _) => { DialogResult = _salvou; };
        var cab = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        cab.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cab.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cab.Children.Add(new StackPanel
        {
            Children =
            {
                Titulo("Conexão com a nuvem"),
                Suave("Liga o Nexus à internet: Firebase, catálogo e Nexus Mobile. Fica guardado só neste computador.", 13)
            }
        });
        Grid.SetColumn(fechar, 1);
        cab.Children.Add(fechar);

        _estados = new[]
        {
            (erpConfigurado, !string.IsNullOrWhiteSpace(e.ProjectId)),
            (f.EstaCompleta, !string.IsNullOrWhiteSpace(f.ProjectId) || !string.IsNullOrWhiteSpace(f.ApiKey)),
            (erpConfigurado, false), // Nexus Mobile: o celular usa o Firebase do ERP, então basta o ERP estar conectado
        };
        var escolhas = new UniformGrid { Columns = 3, Margin = new Thickness(-6, 0, -6, 0) };
        escolhas.Children.Add(Escolha(0, "Firebase", "Clientes, produtos, estoque e vendas da loja, ao vivo entre PCs e celular.", "M6,19 L8,4 L11,9 L13,5 L18,19 L12,22 Z"));
        escolhas.Children.Add(Escolha(1, "Catálogo online", "A vitrine da loja na internet, num projeto só dela.", "M3,5 H21 V16 H3 Z M8,20 H16 M12,16 V20"));
        escolhas.Children.Add(Escolha(2, "Nexus Mobile", "Conecte o celular lendo um QR Code: já vem com o Firebase.", "M7,3 H17 V21 H7 Z M11,18 H13"));

        var principal = new StackPanel { Margin = new Thickness(24, 20, 24, 20), Children = { cab, escolhas } };
        _ = ChecarSessaoAsync();

        // Painel lateral de cadastro (entra da direita, com o resto da tela escurecido).
        _gavetaTitulo = Cor(new TextBlock { FontSize = 18, FontWeight = FontWeights.SemiBold }, "CorTexto");
        var salvarGaveta = new Button { Content = "Salvar", IsDefault = true, Margin = new Thickness(8, 0, 0, 0) };
        salvarGaveta.SetResourceReference(StyleProperty, "BotaoPrimario");
        var cancelarGaveta = new Button { Content = "Cancelar" };
        cancelarGaveta.SetResourceReference(StyleProperty, "BotaoSecundario");
        var rodape = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), Children = { cancelarGaveta, salvarGaveta } };
        var corpo = new StackPanel { Children = { _colar, _painelErp, _painelCatalogo, _painelOperacional, _aviso } };
        _colar.Margin = new Thickness(0, 10, 0, 10);
        var conteudoGaveta = new DockPanel { LastChildFill = true, Margin = new Thickness(22, 20, 22, 18) };
        DockPanel.SetDock(_gavetaTitulo, Dock.Top);
        DockPanel.SetDock(rodape, Dock.Bottom);
        conteudoGaveta.Children.Add(_gavetaTitulo);
        conteudoGaveta.Children.Add(rodape);
        conteudoGaveta.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = corpo });
        var lateral = new Border { Width = 640, HorizontalAlignment = HorizontalAlignment.Right, Child = conteudoGaveta, RenderTransform = _deslocaGaveta,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = 0.35 } };
        lateral.SetResourceReference(Border.BackgroundProperty, "CorPainel");
        var veu = new Border { Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x66, 0x0F, 0x17, 0x2A)) };
        veu.MouseLeftButtonUp += (_, _) => FecharGaveta();
        _gaveta.Children.Add(veu);
        _gaveta.Children.Add(lateral);
        _gaveta.Visibility = Visibility.Collapsed;
        cancelarGaveta.Click += (_, _) => FecharGaveta();
        salvarGaveta.Click += (_, _) => { if (Salvar()) { AtualizarEstados(); FecharGaveta(); } };
        PreviewKeyDown += (_, ev) =>
        {
            if (ev.Key != System.Windows.Input.Key.Escape || _gaveta.Visibility != Visibility.Visible) return;
            FecharGaveta();
            ev.Handled = true;
        };

        Content = new Grid { Children = { new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = principal }, _gaveta } };
        MostrarPainel();
        _colar.Click += (_, _) => ColarConfiguracao();
        _colarFirebase.Click += (_, _) => ColarConfiguracao();
        void ParearComErp()
        {
            try
            {
                if (_erp is null) throw new InvalidOperationException("A conexão com o Firebase não está disponível aqui.");
                var c = _erp.Carregar();
                if (!string.IsNullOrWhiteSpace(_erpProjeto.Text)) c.ProjectId = _erpProjeto.Text.Trim();
                if (!string.IsNullOrWhiteSpace(_erpEmpresa.Text)) c.EmpresaId = _erpEmpresa.Text.Trim();
                GuardaErp.CompletarComPadrao(c);
                new ParearCelularWindow(DadosDePareamento.Montar(c)) { Owner = this }.ShowDialog();
            }
            catch (InvalidOperationException ex)
            {
                CaixaDeMensagem.Mostrar(this, ex.Message, "Parear o celular", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        _parearErp.Click += (_, _) => ParearComErp();
        _parearMobile.Click += (_, _) => ParearComErp();
        _parear.Click += (_, _) =>
        {
            try
            {
                var c = new ConfiguracaoOperacional { ProjectId = _opProjeto.Text, ApiKey = _opChave.Text, LojaId = _opLoja.Text };
                c.Validar();
                new ParearCelularWindow(DadosDePareamento.Montar(c)) { Owner = this }.ShowDialog();
            }
            catch (Exception ex) when (ex is NexusLS.Core.Services.RegraDeNegocioException or InvalidOperationException)
            {
                CaixaDeMensagem.Mostrar(this, ex.Message, "Parear o celular", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        };
        _enviarErp.Click += async (_, _) => await EnviarAoErpAsync();
        _importarErp.Click += async (_, _) => await ImportarDoErpAsync();
        _testar.Click += async (_, _) => await TestarAsync();
        _erpGoogle.Click += async (_, _) => await EntrarComGoogleAsync();
        _erpGoogle.SetResourceReference(StyleProperty, "BotaoPrimario");
    }

    private static T? PadraoDoPrograma<T>(Func<ContainerDeServicos, T> escolher) where T : class
    {
        try { return escolher(App.Servicos); }
        catch (Exception ex) when (ex is InvalidOperationException or TypeInitializationException or System.IO.IOException) { return null; }
    }

    private void MostrarPainel()
    {
        _painelErp.Visibility = _conta.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        _painelCatalogo.Visibility = _conta.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        _painelOperacional.Visibility = _conta.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
    }

    private readonly Grid _gaveta = new();
    private readonly System.Windows.Media.TranslateTransform _deslocaGaveta = new();
    private TextBlock _gavetaTitulo = null!;
    private bool _salvou;
    private bool _sessaoCaida;
    private (bool Ligada, bool Parcial)[] _estados = Array.Empty<(bool, bool)>();
    private readonly List<(Border Barra, TextBlock Selo, System.Windows.Shapes.Ellipse Ponto, Button Botao)> _cartoes = new();
    private static readonly string[] Nomes = { "Firebase", "Catálogo online", "Nexus Mobile" };


    // ---------- Tela do Firebase: janela própria, sem rolagem; o que é técnico fica em "Mais opções" ----------

    private static void Soltar(UIElement e)
    {
        switch (LogicalTreeHelper.GetParent(e))
        {
            case Panel p: p.Children.Remove(e); break;
            case Decorator d: d.Child = null; break;
            case ContentControl c: c.Content = null; break;
        }
    }

    private static void Por(Panel destino, params UIElement[] itens)
    {
        foreach (var i in itens) { Soltar(i); destino.Children.Add(i); }
    }

    private Window NovaJanela(string titulo, double largura)
    {
        var w = new Window
        {
            Title = titulo, Owner = this, Width = largura, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false
        };
        w.SetResourceReference(BackgroundProperty, "CorFundo");
        w.SetResourceReference(ForegroundProperty, "CorTexto");
        return w;
    }

    private static UIElement LogoGoogle(double lado)
    {
        System.Windows.Shapes.Path P(string dados, string cor) => new()
        {
            Data = System.Windows.Media.Geometry.Parse(dados),
            Fill = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(cor)!
        };
        var tela = new Canvas { Width = 24, Height = 24 };
        tela.Children.Add(P("M22.56 12.25c0-.78-.07-1.53-.2-2.25H12v4.26h5.92c-.26 1.37-1.04 2.53-2.21 3.31v2.77h3.57c2.08-1.92 3.28-4.74 3.28-8.09z", "#4285F4"));
        tela.Children.Add(P("M12 23c2.97 0 5.46-.98 7.28-2.66l-3.57-2.77c-.98.66-2.23 1.06-3.71 1.06-2.86 0-5.29-1.93-6.16-4.53H2.18v2.84C3.99 20.53 7.7 23 12 23z", "#34A853"));
        tela.Children.Add(P("M5.84 14.09c-.22-.66-.35-1.36-.35-2.09s.13-1.43.35-2.09V7.07H2.18C1.43 8.55 1 10.22 1 12s.43 3.45 1.18 4.93l2.85-2.22.81-.62z", "#FBBC05"));
        tela.Children.Add(P("M12 5.38c1.62 0 3.06.56 4.21 1.64l3.15-3.15C17.45 2.09 14.97 1 12 1 7.7 1 3.99 3.47 2.18 7.07l3.66 2.84c.87-2.6 3.3-4.53 6.16-4.53z", "#EA4335"));
        return new Viewbox { Width = lado, Height = lado, Child = tela };
    }

    /// <summary>O ícone oficial do Firebase (a chama de três cores, fundo transparente).</summary>
    private static UIElement LogoFirebase(double lado) => new Image
    {
        Width = lado, Height = lado, Stretch = System.Windows.Media.Stretch.Uniform,
        Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/NexusLS;component/Assets/firebase.png", UriKind.Absolute))
    };

    private (string Cor, string Texto) SeloDoFirebase()
    {
        var e = _erp?.Carregar() ?? new ConfiguracaoErp();
        if (!e.EstaCompleta) return ("CorTextoSuave", "Desligado");
        return _sessaoCaida ? ("CorNegativo", "Desconectado: entre de novo") : ("CorPositivo", "Conectado");
    }

    private void AbrirFirebase()
    {
        // Cabe em qualquer monitor: a janela nunca passa da área útil e, em tela pequena, o conteúdo encolhe junto (sem cortar o rodapé).
        var area = SystemParameters.WorkArea;
        var janela = NovaJanela("Firebase", Math.Min(1040, area.Width - 30));
        janela.SizeToContent = SizeToContent.Manual;
        janela.Height = Math.Min(790, area.Height - 30);
        janela.Content = new Viewbox { Stretch = System.Windows.Media.Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = MontarFirebase(janela) };
        janela.ShowDialog();
        AtualizarEstados();
    }

    private static Border Caixa(UIElement conteudo)
    {
        var b = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(24, 22, 24, 22), Child = conteudo };
        b.SetResourceReference(Border.BackgroundProperty, "CorPainel");
        b.SetResourceReference(Border.BorderBrushProperty, "CorBorda");
        return b;
    }

    private static TextBlock Titulinho(string t) =>
        Cor(new TextBlock { Text = t, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14) }, "CorTexto");

    private FrameworkElement MontarFirebase(Window janela)
    {
        _conta.SelectedIndex = 0;

        // Cabeçalho: símbolo, nome e estado
        var (cor, selo) = SeloDoFirebase();
        var ponto = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        ponto.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, cor);
        var textoSelo = Cor(new TextBlock { Text = selo, FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }, cor);
        var chip = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { ponto, textoSelo } };
        var cab = new Grid { Margin = new Thickness(0, 0, 0, 22) };
        cab.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cab.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cab.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var logo = LogoFirebase(44); ((FrameworkElement)logo).Margin = new Thickness(0, 0, 14, 0);
        Grid.SetColumn(logo, 0); cab.Children.Add(logo);
        var titulos = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Titulo("Firebase"), Suave("Liga este PC aos outros PCs e ao celular.", 12.5) } };
        Grid.SetColumn(titulos, 1); cab.Children.Add(titulos);
        Grid.SetColumn(chip, 2); cab.Children.Add(chip);

        // ---- Cartão 1: conta Google (sem e-mail/senha nem chaves: isso fica em "Editar conexão…") ----
        var conteudoGoogle = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var g = LogoGoogle(20); ((FrameworkElement)g).Margin = new Thickness(0, 0, 10, 0);
        conteudoGoogle.Children.Add(g);
        var temConta = !string.IsNullOrWhiteSpace(_contaErp?.Email);
        _googleTexto.Text = _googleCts is not null ? "Cancelar espera" : temConta ? "Trocar de conta" : "Entrar com Google";
        conteudoGoogle.Children.Add(_googleTexto);
        Soltar(_erpGoogle);
        _erpGoogle.Content = conteudoGoogle; _erpGoogle.Height = 46; _erpGoogle.MinWidth = 0; _erpGoogle.Padding = new Thickness(16, 0, 16, 0);
        _erpGoogle.HorizontalAlignment = HorizontalAlignment.Stretch; _erpGoogle.Margin = new Thickness(0, 14, 0, 0);
        _erpGoogle.SetResourceReference(StyleProperty, "BotaoSecundario");

        Soltar(_erpAviso); _erpAviso.Margin = new Thickness(0, 12, 0, 0); _erpAviso.MinHeight = 0;
        _contaTexto.Text = temConta ? _contaErp!.Email : "Nenhuma conta conectada";
        var contaAtual = Cor(_contaTexto, "CorTexto");
        var topoEntrar = new StackPanel();
        topoEntrar.Children.Add(Titulinho("Conta"));
        topoEntrar.Children.Add(Suave("Conta Google conectada", 12, new Thickness(0, 0, 0, 2)));
        topoEntrar.Children.Add(contaAtual);
        topoEntrar.Children.Add(_erpGoogle);
        topoEntrar.Children.Add(_erpAviso);
        var caixaEntrar = Caixa(topoEntrar);

        // ---- Cartão 2: sincronização ----
        _erpReceber.Margin = new Thickness(0, 0, 0, 10); _erpGravar.Margin = new Thickness(0, 0, 0, 10);
        _erpTeste.Margin = new Thickness(0, 0, 0, 10); _erpHistorico.Margin = new Thickness(0, 0, 0, 10); _erpBuscar.Margin = new Thickness(0, 0, 0, 10);
        var botoes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        _importarErp.MinWidth = 0; _enviarErp.MinWidth = 0; _importarErp.Margin = new Thickness(0, 0, 10, 0); _enviarErp.Margin = new Thickness(0);
        _importarErp.Padding = new Thickness(14, 8, 14, 8); _enviarErp.Padding = new Thickness(14, 8, 14, 8);
        Por(botoes, _importarErp, _enviarErp);
        Soltar(_importarAviso); _importarAviso.Margin = new Thickness(0, 10, 0, 0); _importarAviso.MinHeight = 0;
        var sync = new StackPanel();
        sync.Children.Add(Titulinho("Sincronização"));
        Por(sync, _erpReceber, _erpGravar, _erpBuscar, _erpTeste, _erpHistorico);
        sync.Children.Add(botoes);
        sync.Children.Add(_importarAviso);
        var automatica = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        automatica.Children.Add(Suave("Sincronização automática", 12, new Thickness(0, 0, 0, 4)));
        automatica.Children.Add(_estadoEnvio);
        automatica.Children.Add(_estadoBusca);
        sync.Children.Add(automatica);
        AtualizarEstadoDaSincronizacao();
        var relogioEstado = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        relogioEstado.Tick += (_, _) => AtualizarEstadoDaSincronizacao();
        relogioEstado.Start();
        janela.Closed += (_, _) => relogioEstado.Stop();
        var caixaSync = Caixa(sync);

        // ---- Cartão 3: conexão (só um resumo) e celular ----
        _resumoConexao.Text = ResumoDaConexao();
        _resumoConexao.FontSize = 13.5; _resumoConexao.TextWrapping = TextWrapping.Wrap;
        _resumoConexao.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        var editarConexao = new Button { Content = "Editar conexão…", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(14, 7, 14, 7) };
        editarConexao.SetResourceReference(StyleProperty, "BotaoSecundario");
        editarConexao.Click += (_, _) => { AbrirEditarConexao(); _resumoConexao.Text = ResumoDaConexao(); };
        Soltar(_parearErp); _parearErp.Margin = new Thickness(0, 12, 0, 0);
        var conexao = new StackPanel();
        conexao.Children.Add(Titulinho("Conexão"));
        conexao.Children.Add(_resumoConexao);
        conexao.Children.Add(editarConexao);
        conexao.Children.Add(Suave("Celular: mostra um QR; no Nexus Mobile toque em \"Ler QR do Nexus\".", 12, new Thickness(0, 14, 0, 0)));
        conexao.Children.Add(_parearErp);
        var caixaConexao = Caixa(conexao);
        Soltar(_erpChaveEstado); _erpChaveEstado.Visibility = Visibility.Collapsed;

        // ---- Grade: esquerda Conta e Conexão; direita a Sincronização ----
        var colunas = new Grid();
        colunas.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        colunas.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        colunas.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
        colunas.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        colunas.RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });
        colunas.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(caixaEntrar, 0);
        Grid.SetRow(caixaConexao, 2);
        Grid.SetColumn(caixaSync, 2); Grid.SetRowSpan(caixaSync, 3);
        colunas.Children.Add(caixaEntrar); colunas.Children.Add(caixaSync); colunas.Children.Add(caixaConexao);

        // ---- Rodapé ----
        var cancelar = new Button { Content = "Cancelar", IsCancel = true };
        cancelar.SetResourceReference(StyleProperty, "BotaoSecundario");
        var salvar = new Button { Content = "Salvar", Margin = new Thickness(10, 0, 0, 0) };
        salvar.SetResourceReference(StyleProperty, "BotaoPrimario");
        salvar.Click += (_, _) => { if (Salvar()) { AtualizarEstados(); janela.Close(); } else CaixaDeMensagem.Mostrar(janela, _aviso.Text, "Firebase", MessageBoxButton.OK, MessageBoxImage.Warning); };
        var rodape = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
        rodape.Children.Add(cancelar); rodape.Children.Add(salvar);

        var raiz = new StackPanel { Margin = new Thickness(32, 28, 32, 26) };
        raiz.Children.Add(cab); raiz.Children.Add(colunas); raiz.Children.Add(rodape);
        return raiz;
    }

    private readonly TextBlock _resumoConexao = new();
    private readonly TextBlock _contaTexto = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };

    private string ResumoDaConexao()
    {
        var p = string.IsNullOrWhiteSpace(_erpProjeto.Text) ? "—" : _erpProjeto.Text.Trim();
        var e = string.IsNullOrWhiteSpace(_erpEmpresa.Text) ? "—" : _erpEmpresa.Text.Trim();
        return $"Projeto: {p}\nEmpresa: {e}";
    }

    /// <summary>Projeto e empresa, mais o que quase ninguém mexe: chaves do Google e login por e-mail e senha.</summary>
    private void AbrirEditarConexao()
    {
        var w = NovaJanela("Editar conexão", 560);
        var corpo = new StackPanel { Margin = new Thickness(26, 22, 26, 22) };
        corpo.Children.Add(Titulo("Editar conexão"));
        corpo.Children.Add(Suave("Normalmente não precisa mexer aqui: o Nexus já vem com o projeto da loja.", 12.5, new Thickness(0, 2, 0, 12)));
        Por(corpo, Rotulo("Projeto"), _erpProjeto, Rotulo("Empresa"), _erpEmpresa);
        corpo.Children.Add(Titulinho("Outras formas de entrar"));
        Por(corpo, Rotulo("ID de cliente do Google"), _erpGoogleId, Rotulo("Chave secreta do Google"), _erpGoogleSegredo,
            Rotulo("E-mail"), _erpEmail, Rotulo("Senha"), _erpSenha);
        Soltar(_testar); _testar.MinWidth = 0; _testar.HorizontalAlignment = HorizontalAlignment.Left; _testar.Margin = new Thickness(0, 4, 0, 0);
        corpo.Children.Add(_testar);
        var ok = new Button { Content = "Fechar", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        ok.SetResourceReference(StyleProperty, "BotaoPrimario");
        ok.Click += (_, _) => w.Close();
        corpo.Children.Add(ok);
        w.Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = corpo };
        w.SizeToContent = SizeToContent.Manual; w.Height = Math.Min(720, SystemParameters.WorkArea.Height - 30);
        w.ShowDialog();
    }

    private void AbrirGaveta(int indice)
    {
        if (indice == 0) { AbrirFirebase(); return; }
        _conta.SelectedIndex = indice;
        _gavetaTitulo.Text = Nomes[indice];
        _aviso.Text = "";
        _gaveta.Visibility = Visibility.Visible;
        if (Aparencia.GerenciadorDeDesempenho.AnimacoesAtivas)
        {
            _deslocaGaveta.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(40, 0, TimeSpan.FromMilliseconds(250)));
            _gaveta.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        }
    }

    private void FecharGaveta()
    {
        _gaveta.BeginAnimation(OpacityProperty, null);
        _gaveta.Visibility = Visibility.Collapsed;
    }

    /// <summary>Confere de novo, depois de salvar, o que está ligado e atualiza os selos dos cartões.</summary>
    private void AtualizarEstados()
    {
        var f = _firebase.Carregar();
        var o = _operacional.Carregar();
        var e = _erp?.Carregar() ?? new ConfiguracaoErp();
        _estados = new[]
        {
            (e.EstaCompleta, !string.IsNullOrWhiteSpace(e.ProjectId)),
            (f.EstaCompleta, !string.IsNullOrWhiteSpace(f.ProjectId) || !string.IsNullOrWhiteSpace(f.ApiKey)),
            (e.EstaCompleta, false),
        };
        for (var i = 0; i < _cartoes.Count; i++) PintarCartao(i);
    }

    private void PintarCartao(int i)
    {
        var (ligada, parcial) = _estados[i];
        var (cor, texto) = i == 2 ? (!ligada ? ("CorAviso", "Conecte o Firebase primeiro") : _sessaoCaida ? ("CorAviso", "Entre no Firebase primeiro") : ("CorPositivo", "Conectado")) : ligada ? ("CorPositivo", "Conectado") : parcial ? ("CorAviso", "Falta preencher") : ("CorTextoSuave", "Desligado");
        if (i == 0 && ligada && _sessaoCaida) { cor = "CorNegativo"; texto = "Desconectado: entre de novo"; }
        var c = _cartoes[i];
        c.Selo.Text = texto;
        c.Selo.SetResourceReference(TextBlock.ForegroundProperty, cor);
        c.Ponto.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, cor);
        c.Barra.SetResourceReference(Border.BorderBrushProperty, ligada ? "CorPositivo" : parcial ? "CorAviso" : "CorBorda");
        c.Botao.Content = i == 2 ? "Parear" : i == 0 && ligada && _sessaoCaida ? "Entrar" : ligada ? "Editar" : parcial ? "Continuar" : "Conectar";
        c.Botao.SetResourceReference(StyleProperty, ligada && !(i == 0 && _sessaoCaida) ? "BotaoSecundario" : "BotaoPrimario");
    }

    /// <summary>Cartão de uma conexão: ícone, nome, para que serve, a situação e o botão que abre o painel de cadastro.</summary>
    private Border Escolha(int indice, string nome, string paraQue, string icone)
    {
        var ic = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(8), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8),
            Child = indice == 0
                ? LogoFirebase(24) // o cartão do Firebase usa a chama do Firebase, igual à da janela
                : new System.Windows.Shapes.Path { Data = System.Windows.Media.Geometry.Parse(icone), StrokeThickness = 1.8, Width = 22, Height = 22, Stretch = System.Windows.Media.Stretch.Uniform,
                    StrokeLineJoin = System.Windows.Media.PenLineJoin.Round, StrokeStartLineCap = System.Windows.Media.PenLineCap.Round, StrokeEndLineCap = System.Windows.Media.PenLineCap.Round } };
        ic.SetResourceReference(Border.BackgroundProperty, "CorSelecaoSuave");
        if (ic.Child is System.Windows.Shapes.Path tracado) tracado.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "CorPrimaria");
        var ponto = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        var selo = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var botao = new Button { Padding = new Thickness(14, 5, 14, 5), HorizontalAlignment = HorizontalAlignment.Right };
        botao.Click += (_, _) => AbrirGaveta(indice);
        System.Windows.Automation.AutomationProperties.SetName(botao, nome);
        var rodape = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        DockPanel.SetDock(botao, Dock.Right);
        var estado = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { ponto, selo } };
        rodape.Children.Add(botao);
        rodape.Children.Add(estado);
        var titulo = Cor(new TextBlock { Text = nome, FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }, "CorTexto");
        var cartao = new Border
        {
            CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1, 3, 1, 1), Padding = new Thickness(16, 14, 16, 14), Margin = new Thickness(6),
            Child = new StackPanel { Children = { ic, titulo, Suave(paraQue, 12.5), rodape } }
        };
        cartao.SetResourceReference(Border.BackgroundProperty, "CorPainel");
        _cartoes.Add((cartao, selo, ponto, botao));
        PintarCartao(indice);
        return cartao;
    }

    private static Border Cartao(params UIElement[] itens)
    {
        var corpo = new StackPanel();
        foreach (var i in itens) corpo.Children.Add(i);
        var b = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 12), Child = corpo };
        b.SetResourceReference(Border.BackgroundProperty, "CorPainel");
        b.SetResourceReference(Border.BorderBrushProperty, "CorBorda");
        return b;
    }

    private static Expander Avancado(string titulo, bool aberto, params UIElement[] itens)
    {
        var cab = new TextBlock { Text = titulo, FontSize = 13.5, FontWeight = FontWeights.SemiBold };
        cab.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        var x = new Expander { Header = cab, IsExpanded = aberto, Margin = new Thickness(0, 0, 0, 10), Content = Cartao(itens) };
        ((Border)x.Content).Margin = new Thickness(0, 8, 0, 0);
        return x;
    }

    private static TextBlock Suave(string t, double tamanho, Thickness? margem = null)
    {
        var tb = new TextBlock { Text = t, FontSize = tamanho, TextWrapping = TextWrapping.Wrap, Margin = margem ?? new Thickness(0, 2, 0, 0) };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        return tb;
    }

    /// <summary>Grava o projeto e a empresa do ERP. A chave só muda se uma nova for digitada; o resto do erp.json é mantido.</summary>
    private bool SalvarErp(bool completarComPadrao = false)
    {
        if (_erp is null) return false;
        if (!completarComPadrao && string.IsNullOrWhiteSpace(_erpProjeto.Text) && string.IsNullOrWhiteSpace(_erpChave.Password)) return false;
        var atual = _erp.Carregar();
        if (!string.IsNullOrWhiteSpace(_erpProjeto.Text)) atual.ProjectId = _erpProjeto.Text;
        if (!string.IsNullOrWhiteSpace(_erpEmpresa.Text)) atual.EmpresaId = _erpEmpresa.Text;
        if (!string.IsNullOrWhiteSpace(_erpChave.Password)) atual.ApiKey = _erpChave.Password;
        atual.GoogleClientId = _erpGoogleId.Text.Trim(); atual.GoogleClientSecret = _erpGoogleSegredo.Text.Trim();
        GuardaErp.CompletarComPadrao(atual); // o usuário só digita e-mail e senha; projeto, empresa e chave vêm do ERP da loja
        var agora = DateTime.Now;
        var quer = _erpGravar.IsChecked == true;
        // Com "histórico" marcado, tudo o que já existe aqui sobe (sem data de início). Sem ele, só o que for feito daqui para frente.
        if (quer) atual.EnviarAPartirDe = _erpHistorico.IsChecked == true ? null : (atual.EnviarAPartirDe ?? agora);
        if (quer) atual.EnvioDesligado = false;
        else if (atual.GravacaoAtivada) atual.EnvioDesligado = true; // estava enviando e a pessoa desmarcou
        atual.GravacaoAtivada = quer;
        atual.ReceberDoErp = _erpReceber.IsChecked == true;
        atual.BuscarSozinho = _erpBuscar.IsChecked == true;
        var teste = _erpTeste.IsChecked == true;
        if (teste && !atual.ModoTeste) { atual.ModoTeste = true; atual.ModoTesteDesde = agora; }
        else if (!teste && atual.ModoTeste)
        {
            if (atual.ModoTesteDesde is { } desde) atual.IntervalosDeTeste.Add(new IntervaloDeTeste { De = desde, Ate = agora });
            atual.ModoTeste = false; atual.ModoTesteDesde = null;
        }
        _erp.Salvar(atual);
        _erpProjeto.Text = atual.ProjectId; _erpEmpresa.Text = atual.EmpresaId;
        _erpChave.Clear();
        _erpChaveEstado.Text = "Chave da API salva neste computador (oculta). Deixe em branco para manter.";
        return true;
    }

    /// <summary>Entra no ERP com o login digitado e leva vendas, clientes e produtos do Nexus (só com a permissão marcada e depois de confirmar).</summary>
    private async Task EnviarAoErpAsync()
    {
        if (_contaErp is null || _erp is null) { Mensagem(_erpAviso, "O envio não está disponível aqui.", erro: true); return; }
        if (_erpGravar.IsChecked != true)
        {
            Mensagem(_erpAviso, "Marque \"Enviar dados para o Firebase\" antes de enviar.", erro: true);
            return;
        }
        var confirmou = CaixaDeMensagem.Mostrar(this,
            "Isto vai gravar na base REAL do Firebase da loja (vendas novas, clientes e produtos do Nexus).\n\nVocê já fez o backup do Firebase da loja, ou está usando uma empresa de teste?",
            "Enviar ao Firebase", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (confirmou != MessageBoxResult.Yes) return;

        _enviarErp.IsEnabled = false;
        Mensagem(_erpAviso, "Enviando ao Firebase...", erro: false);
        try
        {
            SalvarErp(completarComPadrao: true);
            await _contaErp.EntrarAsync(_erpEmail.Text, _erpSenha.Password);
            _erpSenha.Clear();
            var enviador = new EnviadorErp(App.Servicos.FabricaBanco, _erp.Carregar(), _contaErp.CriarDestinoGravacao());
            var r = await enviador.EnviarAsync();
            Mensagem(_erpAviso, r.Resumo, erro: r.Falhas.Count > 0);
        }
        catch (Exception ex) when (ex is RegraDeNegocioException or FalhaLoginException or FalhaDestinoException)
        {
            Mensagem(_erpAviso, ex.Message, erro: true);
        }
        finally { _enviarErp.IsEnabled = true; }
    }

    /// <summary>Traz do ERP o que mudou (com cópia de segurança antes). É o ponto de partida da busca automática.</summary>
    private async Task ImportarDoErpAsync()
    {
        if (_contaErp is null || _erp is null) { Mensagem(_importarAviso, "A importação não está disponível aqui.", erro: true); return; }
        _importarErp.IsEnabled = false;
        try
        {
            SalvarErp(completarComPadrao: true);
            Mensagem(_importarAviso, "Conferindo o login do Firebase...", erro: false);
            if (!await _contaErp.RestaurarAsync())
            {
                Mensagem(_importarAviso, "Entre primeiro: e-mail, senha e Conectar.", erro: true);
                return;
            }
            Mensagem(_importarAviso, "Fazendo uma cópia de segurança...", erro: false);
            await NexusLS.Core.Backup.CopiaAntesDeImportar.ExecutarAsync();
            Mensagem(_importarAviso, "Lendo o Firebase...", erro: false);
            await ImportadorErp.TravaImportacao.WaitAsync();
            ResultadoImportacaoErp r;
            try { r = await App.Servicos.CriarImportadorErp().ImportarAsync(default, new Progress<string>(m => Mensagem(_importarAviso, m, erro: false))); }
            finally { ImportadorErp.TravaImportacao.Release(); }
            _salvou = true;
            Mensagem(_importarAviso, r.Novos + r.Atualizados == 0
                ? $"Pronto. O Firebase não tinha nada novo ({r.Leituras} documentos lidos). A busca automática já pode funcionar."
                : $"Pronto. Vieram {r.Novos} novo(s) e {r.Atualizados} atualizado(s) do Firebase.", erro: false);
        }
        catch (Exception ex) when (ex is RegraDeNegocioException or FalhaLoginException or FalhaDestinoException)
        {
            Mensagem(_importarAviso, ex.Message, erro: true);
        }
        finally { _importarErp.IsEnabled = true; }
    }

    /// <summary>A tela dizia "Conectado" só olhando a configuração; aqui confere se o login do Firebase ainda vale (sem pedir senha).</summary>
    private async Task ChecarSessaoAsync()
    {
        if (_contaErp is null || _erp is null || !_erp.Carregar().EstaCompleta) return;
        try { _sessaoCaida = !await _contaErp.RestaurarAsync(); }
        catch (Exception) { return; }
        if (_sessaoCaida) AtualizarEstados();
    }

    private async Task EntrarComGoogleAsync()
    {
        if (_contaErp is null) { Mensagem(_erpAviso, "O login não está disponível aqui.", erro: true); return; }
        if (_googleCts is not null) { _googleCts.Cancel(); return; }   // segundo clique: desiste de esperar o Google
        if (string.IsNullOrWhiteSpace(_erpGoogleId.Text))
        {
            Mensagem(_erpAviso, "Falta o ID de cliente do Google: cole em \"Editar conexão…\" (só uma vez).", erro: true);
            return;
        }
        _googleCts = new CancellationTokenSource();
        _googleTexto.Text = "Cancelar espera";
        Mensagem(_erpAviso, "Abrindo o Google no navegador... confirme lá e volte. Se der erro lá, clique de novo para cancelar.", erro: false);
        try
        {
            SalvarErp(completarComPadrao: true);
            var sessao = await _contaErp.EntrarComGoogleAsync(null, _googleCts.Token);
            _erpEmail.Text = sessao.Email;
            LigarEnvioDesteComputador();
            _salvou = true; _sessaoCaida = false; AtualizarEstados();
            Mensagem(_erpAviso, "Conectado. Trazendo os dados...", erro: false);
            Activate();
            await ImportarDoErpAsync();
            Mensagem(_erpAviso, "Pronto, conectado com o Google. " + _importarAviso.Text, erro: _importarAviso.Text.Contains("rro"));
        }
        catch (Exception ex) when (ex is RegraDeNegocioException or FalhaLoginException or FalhaDestinoException)
        {
            Mensagem(_erpAviso, ex.Message, erro: true);
        }
        catch (OperationCanceledException)
        {
            Mensagem(_erpAviso, "Login com o Google cancelado. Pode tentar de novo ou entrar com e-mail e senha.", erro: false);
        }
        finally { _googleCts?.Dispose(); _googleCts = null; _googleTexto.Text = string.IsNullOrWhiteSpace(_erpEmail.Text) ? "Entrar com Google" : "Trocar de conta"; _contaTexto.Text = string.IsNullOrWhiteSpace(_erpEmail.Text) ? "Nenhuma conta conectada" : _erpEmail.Text; }
    }

    /// <summary>Depois do login, liga o envio e o recebimento e marca as caixas (senão o próximo salvar desligaria de novo).</summary>
    private void LigarEnvioDesteComputador()
    {
        if (_erp is null) return;
        var c = _erp.Carregar();
        if (!c.LigarEnvioAoConectar()) return;
        _erp.Salvar(c);
        _erpGravar.IsChecked = true;
        _erpReceber.IsChecked = true;
    }

    private async Task TestarAsync()
    {
        if (_contaErp is null) { Mensagem(_erpAviso, "O teste não está disponível aqui.", erro: true); return; }
        _testar.IsEnabled = false;
        Mensagem(_erpAviso, "Entrando no Firebase...", erro: false);
        try
        {
            SalvarErp(completarComPadrao: true);
            var r = await _contaErp.TestarConexaoAsync(_erpEmail.Text, _erpSenha.Password);
            _erpSenha.Clear();
            LigarEnvioDesteComputador();
            _salvou = true;
            AtualizarEstados();
            _sessaoCaida = false; AtualizarEstados();
            Mensagem(_erpAviso, "Conectado. Trazendo os dados...", erro: false);
            await ImportarDoErpAsync();
            Mensagem(_erpAviso, "Pronto, conectado. " + _importarAviso.Text, erro: _importarAviso.Text.Contains("rro") );
        }
        catch (Exception ex) when (ex is RegraDeNegocioException or FalhaLoginException or FalhaDestinoException)
        {
            Mensagem(_erpAviso, ex.Message, erro: true);
        }
        finally { _testar.IsEnabled = true; }
    }

    /// <summary>Lê o firebaseConfig da área de transferência e preenche os campos da conexão escolhida (nada é gravado ainda).</summary>
    private void ColarConfiguracao()
    {
        string? texto = null;
        try { texto = Clipboard.GetText(); } catch (System.Runtime.InteropServices.ExternalException) { }
        var c = ConfiguracaoColada.Ler(texto);
        if (!c.TemAlgo)
        {
            Mensagem(_conta.SelectedIndex == 0 ? _avisoMais : _aviso, "Não achei a configuração do Firebase na área de transferência. Copie o trecho \"firebaseConfig\" do console e tente de novo.", erro: true);
            return;
        }

        var (projeto, chave) = _conta.SelectedIndex switch { 0 => (_erpProjeto, null), 1 => (_projeto, _chave), _ => (_opProjeto, _opChave) };
        if (!string.IsNullOrWhiteSpace(c.ProjectId)) projeto.Text = c.ProjectId;
        if (chave is not null && !string.IsNullOrWhiteSpace(c.ApiKey)) chave.Text = c.ApiKey;
        else if (_conta.SelectedIndex == 0 && !string.IsNullOrWhiteSpace(c.ApiKey)) _erpChave.Password = c.ApiKey;
        if (_conta.SelectedIndex == 1 && !string.IsNullOrWhiteSpace(c.Bucket)) _bucket.Text = c.Bucket;
        Mensagem(_conta.SelectedIndex == 0 ? _avisoMais : _aviso, $"Configuração colada (projeto {c.ProjectId}). Confira os campos e clique em Salvar.", erro: false);
    }

    private bool Salvar()
    {
        try
        {
            SalvarErp(completarComPadrao: _conta.SelectedIndex == 0);
            if (!string.IsNullOrWhiteSpace(_projeto.Text) || !string.IsNullOrWhiteSpace(_chave.Text))
                _firebase.Salvar(new ConfiguracaoFirebase { ProjectId = _projeto.Text, ApiKey = _chave.Text, Email = _email.Text, Bucket = _bucket.Text }, _senha.Password);
            if (!string.IsNullOrWhiteSpace(_opProjeto.Text) || !string.IsNullOrWhiteSpace(_opChave.Text))
                _operacional.Salvar(new ConfiguracaoOperacional { ProjectId = _opProjeto.Text, ApiKey = _opChave.Text, LojaId = _opLoja.Text });
            _salvou = true;
            return true;
        }
        catch (RegraDeNegocioException ex)
        {
            Mensagem(_aviso, ex.Message, erro: true);
            return false;
        }
    }

    /// <summary>Mostra o último envio e a última busca automáticos (hora, o que aconteceu e, se falhou, o motivo).</summary>
    private void AtualizarEstadoDaSincronizacao()
    {
        var envio = PadraoDoPrograma(x => x.EnvioErpAuto);
        var busca = PadraoDoPrograma(x => x.ImportacaoErpAuto);
        Linha(_estadoEnvio, "Último envio", envio?.Ultima, envio?.UltimaEm, envio?.UltimaFalhou ?? false, "ainda não enviou nada desde que o Nexus abriu");
        Linha(_estadoBusca, "Última busca", busca?.Ultima, busca?.UltimaEm, busca?.UltimaFalhou ?? false, "ainda não buscou nada desde que o Nexus abriu");

        static void Linha(TextBlock alvo, string rotulo, string? mensagem, DateTime? quando, bool falhou, string vazio)
        {
            if (quando is null || string.IsNullOrWhiteSpace(mensagem))
            {
                alvo.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
                alvo.Text = $"{rotulo}: {vazio}.";
                return;
            }
            Mensagem(alvo, $"{rotulo} ({quando:HH:mm}): {mensagem}", erro: falhou);
        }
    }

    private static void Mensagem(TextBlock alvo, string texto, bool erro)
    {
        alvo.Foreground = (System.Windows.Media.Brush?)Application.Current?.TryFindResource(erro ? "CorNegativo" : "CorPositivo") ?? (erro ? System.Windows.Media.Brushes.Firebrick : System.Windows.Media.Brushes.SeaGreen);
        alvo.Text = texto;
    }

    private static void Preencher(StackPanel painel, params UIElement[] itens)
    {
        foreach (var i in itens) painel.Children.Add(i);
    }

    private static TextBox Campo() => new() { MinHeight = 34, Margin = new Thickness(0, 3, 0, 10) };
    private static PasswordBox Senha() => new() { MinHeight = 34, Margin = new Thickness(0, 3, 0, 10) };
    private static TextBlock Rotulo(string t) => Suave(t, 12.5, new Thickness(0));
    private static TextBlock Titulo(string t) => Cor(new TextBlock { Text = t, FontSize = 22, FontWeight = FontWeights.SemiBold }, "CorTexto");
    private static TextBlock Texto(string t) => Suave(t, 12.5, new Thickness(0, 4, 0, 12));
    private static TextBlock Secao(string t) => Cor(new TextBlock { Text = t, FontSize = 15, FontWeight = FontWeights.SemiBold }, "CorTexto");
    private static TextBlock Cor(TextBlock tb, string chave) { tb.SetResourceReference(TextBlock.ForegroundProperty, chave); return tb; }
}
