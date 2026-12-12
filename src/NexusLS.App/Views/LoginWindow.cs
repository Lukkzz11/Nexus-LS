using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.Views;

/// <summary>
/// Janela de entrada: escolhe quem está entrando (cartões com as iniciais) e digita o PIN.
/// "Esqueci o PIN" usa o código de recuperação do administrador.
/// Layout de duas colunas: formulário à esquerda e, à direita, um painel com a cena da loja viva
/// (a mesma da abertura, parada com as rotas em movimento) até a arte definitiva ficar pronta.
/// Montada em código (só chama o FuncionarioService).
/// </summary>
public sealed class LoginWindow : Window
{
    private const int LimiteCartoes = 6;   // mais que isso vira lista suspensa
    private static readonly string[] CoresAvatar = { "#0067B8", "#2667C7", "#0E7490", "#7C3AED", "#B45309", "#15803D", "#BE185D", "#475569" };

    private readonly FuncionarioService? _servico;
    private readonly IReadOnlyList<Funcionario>? _amostra;
    private readonly WrapPanel _cartoes = new() { Margin = new Thickness(0, 8, 0, 18) };
    private readonly ComboBox _lista = new() { DisplayMemberPath = nameof(Funcionario.Nome), MinHeight = 42, FontSize = 15, Margin = new Thickness(0, 8, 0, 18), Visibility = Visibility.Collapsed };
    private readonly PasswordBox _pin = new() { MinHeight = 48, FontSize = 22, MaxLength = 8, Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(12, 0, 12, 0), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly PontosDoPin _pontos = new() { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(14, 0, 0, 0) };
    private readonly Cadeado _cadeado = new() { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed };
    private readonly TextBlock _erro = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), MinHeight = 20, FontSize = 13 };
    private readonly Button _entrar = new() { IsDefault = true, MinHeight = 46, FontSize = 15, Margin = new Thickness(0, 4, 0, 0), HorizontalContentAlignment = HorizontalAlignment.Center };
    private readonly StackPanel _painelEntrada = new();
    private readonly StackPanel _painelRecuperacao = new() { Visibility = Visibility.Collapsed };
    private readonly TextBox _codigo = new() { MinHeight = 42, FontSize = 15, Margin = new Thickness(0, 8, 0, 16), CharacterCasing = CharacterCasing.Upper, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly PasswordBox _novoPin = new() { MinHeight = 42, FontSize = 18, MaxLength = 8, Margin = new Thickness(0, 8, 0, 0), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock _titulo = Texto("Entrar", 30, FontWeights.SemiBold, "CorTexto");
    private readonly TextBlock _subtitulo = Texto("Escolha seu nome e digite o seu PIN.", 14, FontWeights.Normal, "CorTextoSuave");
    private readonly AberturaPdv? _cena; // a Gestão usa uma ilustração parada em vez da cena do balcão
    private readonly Border _raiz;
    private Funcionario? _escolhido;
    private readonly List<(Button botao, Funcionario f)> _botoes = new();

    /// <summary>O funcionário que entrou (nulo se a janela foi fechada sem entrar).</summary>
    public Funcionario? Entrou { get; private set; }

    public LoginWindow(FuncionarioService servico, bool podeCancelar) : this(servico, podeCancelar, null) { }

    private readonly bool _gestao;
    private CenaGestao? _cenaGestao;
    private string SubtituloEntrada => _gestao ? "Você está entrando na Gestão. Escolha seu nome e digite o seu PIN." : "Escolha seu nome e digite o seu PIN.";

    private LoginWindow(FuncionarioService? servico, bool podeCancelar, IReadOnlyList<Funcionario>? amostra, bool gestao = false)
    {
        _gestao = gestao;
        if (!gestao) _cena = new AberturaPdv(vitrine: true);
        _servico = servico;
        _amostra = amostra;
        Title = gestao ? "Nexus Gestão — Entrar" : "Nexus — Entrar";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        Width = 1000;
        Height = 620;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        try { Icon = new BitmapImage(new Uri("pack://application:,,,/Assets/nexus.ico")); } catch { /* segue sem ícone */ }

        _erro.SetResourceReference(TextBlock.ForegroundProperty, "CorNegativo");
        if (Application.Current?.TryFindResource("BotaoPrimario") is Style primario) _entrar.Style = primario;
        _entrar.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { new TextBlock { Text = "Entrar", VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = "  →", FontSize = 17, VerticalAlignment = VerticalAlignment.Center } },
        };

        var sair = Link(podeCancelar ? "Cancelar" : "Sair do programa");
        sair.IsCancel = true;
        var esqueci = Link("Esqueci o PIN");

        // ---- entrar ----
        _painelEntrada.Children.Add(Rotulo("Quem está entrando?"));
        _painelEntrada.Children.Add(_cartoes);
        _painelEntrada.Children.Add(_lista);
        var rotuloPin = Rotulo("PIN");
        _painelEntrada.Children.Add(rotuloPin);
        // 8.3: os pontinhos dentro da caixa do PIN enchem a cada número; PIN errado faz a caixa tremer.
        _pin.Padding = new Thickness(12, 0, 120, 0);
        _pin.Tag = BolinhasDoCampo.Proprias; // o login tem os pontinhos próprios
        _pin.PasswordChar = ' ';
        _pin.CaretBrush = Brushes.Transparent;
        _pin.PasswordChanged += (_, _) => _pontos.Mostrar(_pin.Password.Length);
        var caixaPin = new Grid { Children = { _pin, _pontos } };
        _painelEntrada.Children.Add(caixaPin);
        // Dá para ver se a caixa está pronta: em foco, a barra inteira acende (borda e brilho azuis) e o rótulo avisa;
        // sem foco, ela fica apagada. Clicar em qualquer ponto da barra põe o foco nela e faz um pulso.
        var brilho = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 0, Opacity = 0 };
        _pin.Effect = brilho;
        void Atualizar()
        {
            var pronto = _pin.IsKeyboardFocused;
            if (TryFindResource("CorPrimaria") is SolidColorBrush azul) brilho.Color = azul.Color;
            rotuloPin.Text = pronto ? "PIN · pronto, pode digitar" : "PIN · clique na barra para digitar";
            if (pronto) { rotuloPin.SetResourceReference(TextBlock.ForegroundProperty, "CorPrimaria"); _pin.BorderThickness = new Thickness(2); _pin.SetResourceReference(Control.BorderBrushProperty, "CorPrimaria"); }
            else { rotuloPin.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave"); _pin.BorderThickness = new Thickness(1); _pin.ClearValue(Control.BorderBrushProperty); }
            _pin.Opacity = pronto ? 1 : 0.75;
            if (NexusLS.App.Aparencia.GerenciadorDeDesempenho.AnimacoesAtivas)
                brilho.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(pronto ? 0.85 : 0, TimeSpan.FromMilliseconds(220)));
            else brilho.Opacity = pronto ? 0.85 : 0;
        }
        _pin.GotKeyboardFocus += (_, _) => Atualizar();
        _pin.LostKeyboardFocus += (_, _) => Atualizar();
        caixaPin.PreviewMouseLeftButtonDown += (_, _) =>
        {
            if (!_pin.IsKeyboardFocused) _pin.Focus();
            if (NexusLS.App.Aparencia.GerenciadorDeDesempenho.AnimacoesAtivas)
            {
                var esc = new ScaleTransform(1, 1); caixaPin.RenderTransformOrigin = new Point(0.5, 0.5); caixaPin.RenderTransform = esc;
                var pulso = new System.Windows.Media.Animation.DoubleAnimation(1, 1.025, TimeSpan.FromMilliseconds(110)) { AutoReverse = true };
                esc.BeginAnimation(ScaleTransform.ScaleXProperty, pulso);
                esc.BeginAnimation(ScaleTransform.ScaleYProperty, pulso);
            }
        };
        Atualizar();
        _painelEntrada.Children.Add(_erro);
        _painelEntrada.Children.Add(_entrar);
        var rodape = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
        DockPanel.SetDock(esqueci, Dock.Left);
        DockPanel.SetDock(sair, Dock.Right);
        rodape.Children.Add(esqueci);
        rodape.Children.Add(sair);
        _painelEntrada.Children.Add(rodape);

        // ---- recuperar ----
        var recuperar = new Button { Content = "Redefinir PIN", MinHeight = 46, FontSize = 15, Margin = new Thickness(0, 18, 0, 0) };
        if (Application.Current?.TryFindResource("BotaoPrimario") is Style p2) recuperar.Style = p2;
        var voltar = Link("← Voltar");
        voltar.Margin = new Thickness(0, 14, 0, 0);
        _painelRecuperacao.Children.Add(Rotulo("Código de recuperação do administrador"));
        _painelRecuperacao.Children.Add(_codigo);
        _painelRecuperacao.Children.Add(Rotulo("Novo PIN (4 a 8 números)"));
        _painelRecuperacao.Children.Add(_novoPin);
        _painelRecuperacao.Children.Add(recuperar);
        _painelRecuperacao.Children.Add(voltar);

        // ---- coluna do formulário ----
        var marca = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 40) };
        var logo = new Image { Width = 34, Height = 34, Source = new BitmapImage(new Uri("pack://application:,,,/Assets/logo-pdv.png")) };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        marca.Children.Add(logo);
        marca.Children.Add(new StackPanel
        {
            Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            Children = { Texto(gestao ? "Nexus Gestão" : "Nexus", 16, FontWeights.SemiBold, "CorTexto"), Texto(gestao ? "Relatórios e financeiro" : "Frente de caixa", 12, FontWeights.Normal, "CorTextoSuave") },
        });
        _subtitulo.Text = SubtituloEntrada;
        if (gestao) _titulo.Text = "Entrar na Gestão";
        _subtitulo.Margin = new Thickness(0, 6, 0, 26);
        var versao = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version;
        var rodapeVersao = Texto(versao is null ? "" : $"v{versao.Major}.{versao.Minor}.{versao.Build}", 12, FontWeights.Normal, "CorTextoSuave");
        rodapeVersao.Opacity = 0.7;

        var formulario = new DockPanel { Margin = new Thickness(48, 40, 48, 28) };
        DockPanel.SetDock(marca, Dock.Top);
        DockPanel.SetDock(rodapeVersao, Dock.Bottom);
        formulario.Children.Add(marca);
        formulario.Children.Add(rodapeVersao);
        formulario.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _cadeado, _titulo, _subtitulo, _painelEntrada, _painelRecuperacao } });

        var colunaForm = new Border { Child = formulario, CornerRadius = new CornerRadius(14, 0, 0, 14) };
        colunaForm.SetResourceReference(Border.BackgroundProperty, "CorPainel");

        // ---- coluna da arte ----
        var fundoArte = gestao
            ? new LinearGradientBrush(Color.FromRgb(0xF1, 0xFA, 0xF5), Color.FromRgb(0xCF, 0xEB, 0xDD), 90) // verde da Gestão (8.13)
            : new LinearGradientBrush(Color.FromRgb(0xF4, 0xF8, 0xFE), Color.FromRgb(0xD9, 0xE8, 0xFA), 90);
        var fechar = new Button
        {
            Content = "✕", Width = 34, Height = 34, FontSize = 14, Cursor = Cursors.Hand, ToolTip = podeCancelar ? "Cancelar" : "Sair do programa",
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 12, 0),
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69)), Focusable = false,
        };
        if (Application.Current?.TryFindResource("BotaoIcone") is Style icone) fechar.Style = icone;
        var legenda = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(40, 0, 40, 34),
            Children =
            {
                new TextBlock { Text = gestao ? "Os números da sua loja, num painel só." : "Sua loja, num lugar só.", FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0x0D, 0x15, 0x26)) },
                new TextBlock { Text = gestao ? "Relatórios, financeiro, compras e equipe, para quem cuida da loja." : "Vendas no balcão, caixa, estoque e entregas conectados.", FontSize = 14, Margin = new Thickness(0, 6, 0, 0), Foreground = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69)), TextWrapping = TextWrapping.Wrap },
            },
        };
        var arte = new Grid { ClipToBounds = true };
        arte.Children.Add(new Border { Background = fundoArte, CornerRadius = new CornerRadius(0, 14, 14, 0) });
        if (gestao)
        {
            // 8.12/8.13: a cena do "Teste animação 3" (engrenagens girando, pessoas, gráficos), que se junta e vira a logo do Nexus Gestão.
            _cenaGestao = new CenaGestao();
            arte.Children.Add(new Viewbox { Stretch = Stretch.Uniform, Margin = new Thickness(10, 20, 10, 110), Child = _cenaGestao });
        }
        else arte.Children.Add(new Viewbox { Stretch = Stretch.Uniform, Margin = new Thickness(10, 30, 10, 90), Child = new Border { Width = 1280, Height = 720, Child = _cena } });
        arte.Children.Add(legenda);
        arte.Children.Add(fechar);
        arte.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };

        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(420) });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(arte, 1);
        grade.Children.Add(colunaForm);
        grade.Children.Add(arte);
        formulario.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource == formulario && e.ButtonState == MouseButtonState.Pressed) DragMove(); };

        _raiz = new Border
        {
            Margin = new Thickness(18),
            CornerRadius = new CornerRadius(14),
            Child = new Border { CornerRadius = new CornerRadius(14), Child = grade },
            Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Direction = 270, Opacity = 0.25, Color = Color.FromRgb(13, 21, 38) },
        };
        _raiz.SetResourceReference(Border.BackgroundProperty, "CorPainel");
        Content = _raiz;

        Loaded += async (_, _) =>
        {
            var lista = _amostra ?? (_servico is null ? new List<Funcionario>() : await _servico.ListarAsync());
            MontarEscolha(lista);
            _pin.Focus();
            _cena?.Iniciar();
            if (_cenaGestao is not null) { if (NexusLS.App.Aparencia.GerenciadorDeDesempenho.AnimacoesAtivas) _cenaGestao.Iniciar(); else _cenaGestao.MostrarEstatica(); }
        };
        Closed += (_, _) => { _cena?.Parar(); _cenaGestao?.Parar(); };
        _entrar.Click += async (_, _) => await EntrarAsync();
        esqueci.Click += (_, _) => Alternar(recuperacao: true);
        voltar.Click += (_, _) => Alternar(recuperacao: false);
        recuperar.Click += async (_, _) => await RecuperarAsync();
        sair.Click += (_, _) => { DialogResult = false; };
        fechar.Click += (_, _) => { DialogResult = false; };
        _lista.SelectionChanged += (_, _) => { if (_lista.SelectedItem is Funcionario f) Escolher(f); };
    }

    // ==================== QUEM ESTÁ ENTRANDO ====================

    private void MontarEscolha(IReadOnlyList<Funcionario> lista)
    {
        _cartoes.Children.Clear();
        _botoes.Clear();
        if (lista.Count > LimiteCartoes)
        {
            _cartoes.Visibility = Visibility.Collapsed;
            _lista.Visibility = Visibility.Visible;
            _lista.ItemsSource = lista;
            _lista.SelectedIndex = 0;
            return;
        }
        for (var i = 0; i < lista.Count; i++)
        {
            var f = lista[i];
            var botao = CartaoFuncionario(f, CoresAvatar[i % CoresAvatar.Length]);
            _botoes.Add((botao, f));
            _cartoes.Children.Add(botao);
        }
        if (lista.Count > 0) Escolher(lista[0]);
    }

    private Button CartaoFuncionario(Funcionario f, string cor)
    {
        var iniciais = string.Concat(f.Nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpper(p[0])));
        var avatar = new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(15),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(cor)),
            Child = new TextBlock { Text = iniciais, Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var nome = f.Nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? f.Nome;
        var conteudo = new StackPanel { Orientation = Orientation.Horizontal, Children = { avatar, new TextBlock { Text = nome, FontSize = 14, Margin = new Thickness(9, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center } } };
        var botao = new Button
        {
            Content = conteudo, ToolTip = f.Nome, Padding = new Thickness(6, 5, 10, 5), Margin = new Thickness(0, 0, 8, 8),
            HorizontalContentAlignment = HorizontalAlignment.Left, BorderThickness = new Thickness(1.5), MinHeight = 42,
        };
        if (Application.Current?.TryFindResource("BotaoSecundario") is Style sec) botao.Style = sec;
        botao.Click += (_, _) => { Escolher(f); _pin.Focus(); };
        return botao;
    }

    private void Escolher(Funcionario f)
    {
        _escolhido = f;
        foreach (var (botao, func) in _botoes)
        {
            var ativo = func == f;
            if (ativo)
            {
                botao.SetResourceReference(Control.BorderBrushProperty, "CorPrimaria");
                botao.SetResourceReference(Control.BackgroundProperty, "CorSelecaoSuave");
            }
            else
            {
                botao.ClearValue(Control.BorderBrushProperty);
                botao.ClearValue(Control.BackgroundProperty);
            }
        }
        var primeiro = f.Nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? f.Nome;
        _titulo.Text = $"Olá, {primeiro}";
        _erro.Text = "";
    }

    // ==================== AÇÕES ====================

    private void Alternar(bool recuperacao)
    {
        _erro.Text = "";
        _painelEntrada.Visibility = recuperacao ? Visibility.Collapsed : Visibility.Visible;
        _painelRecuperacao.Visibility = recuperacao ? Visibility.Visible : Visibility.Collapsed;
        if (recuperacao)
        {
            _titulo.Text = "Redefinir PIN";
            _subtitulo.Text = "Use o código de recuperação do administrador.";
            _codigo.Focus();
        }
        else
        {
            _titulo.Text = _escolhido is null ? (_gestao ? "Entrar na Gestão" : "Entrar") : $"Olá, {_escolhido.Nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()}";
            _subtitulo.Text = SubtituloEntrada;
            _pin.Focus();
        }
        // a mensagem de erro fica no painel visível
        if (_erro.Parent is Panel dono) dono.Children.Remove(_erro);
        (recuperacao ? _painelRecuperacao : _painelEntrada).Children.Insert(recuperacao ? 4 : 5, _erro);
    }

    private async Task EntrarAsync()
    {
        if (_servico is null) return;
        if (_escolhido is not { } f) { _erro.Text = "Escolha quem está entrando."; return; }
        _entrar.IsEnabled = false;
        try
        {
            Entrou = await _servico.AutenticarAsync(f.Id, _pin.Password);
            if (NexusLS.App.Aparencia.GerenciadorDeDesempenho.AnimacoesAtivas)
            {
                _pontos.Acertou(); // o PIN certo fica verde por um instante (8.3)
                if (_cadeado.IsVisible)
                {
                    _cadeado.Abrir(); // Gestão: o cadeado abre antes de entrar (8.7)
                    await Task.Delay(380);
                }
                else await Task.Delay(250);
            }
            DialogResult = true;
        }
        catch (RegraDeNegocioException ex)
        {
            _erro.Text = ex.Message;
            _pin.Clear();
            _pin.Focus();
            NexusLS.App.Aparencia.Movimentos.Tremer(_pin);
        }
        finally
        {
            _entrar.IsEnabled = true;
        }
    }

    private async Task RecuperarAsync()
    {
        if (_servico is null) return;
        try
        {
            var (funcionario, novoCodigo) = await _servico.RedefinirPinComCodigoAsync(_codigo.Text, _novoPin.Password);
            CaixaDeMensagem.Mostrar(this,
                $"PIN de {funcionario.Nome} redefinido.{Environment.NewLine}{Environment.NewLine}" +
                $"Seu NOVO código de recuperação é:{Environment.NewLine}{novoCodigo}{Environment.NewLine}{Environment.NewLine}" +
                "Anote em lugar seguro. O código antigo não vale mais.",
                "PIN redefinido", MessageBoxButton.OK, MessageBoxImage.Information);
            _codigo.Clear();
            _novoPin.Clear();
            Alternar(recuperacao: false);
        }
        catch (RegraDeNegocioException ex)
        {
            _erro.Text = ex.Message;
        }
    }

    // ==================== AUXILIARES ====================

    private static TextBlock Texto(string texto, double tamanho, FontWeight peso, string corRecurso)
    {
        var t = new TextBlock { Text = texto, FontSize = tamanho, FontWeight = peso, TextWrapping = TextWrapping.Wrap };
        t.SetResourceReference(TextBlock.ForegroundProperty, corRecurso);
        return t;
    }

    private static TextBlock Rotulo(string texto)
    {
        var t = Texto(texto, 13, FontWeights.SemiBold, "CorTextoSuave");
        return t;
    }

    private static Button Link(string texto)
    {
        var b = new Button { Content = texto, Cursor = Cursors.Hand, Padding = new Thickness(0, 4, 0, 4), FontSize = 13 };
        if (Application.Current?.TryFindResource("BotaoFantasma") is Style fantasma) b.Style = fantasma;
        b.Padding = new Thickness(6, 4, 6, 4);
        b.SetResourceReference(Control.ForegroundProperty, "CorPrimaria");
        return b;
    }

    /// <summary>Mostra a janela de entrada. Devolve o funcionário que entrou, ou nulo se desistiu.</summary>
    /// <param name="gestao">Entrando na Gestão: um cadeado em cima do título abre quando o PIN está certo (8.7).</param>
    public static Funcionario? Pedir(FuncionarioService servico, Window? dono, bool gestao = false)
    {
        var janela = new LoginWindow(servico, podeCancelar: dono is not null, null, gestao) { Owner = dono };
        if (gestao) janela._cadeado.Visibility = Visibility.Visible;
        if (dono is not null) janela.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        return janela.ShowDialog() == true ? janela.Entrou : null;
    }

    /// <summary>Desenha a janela de entrada em PNG, sem abrir (para conferir o visual): --capturar-entrada [pasta].</summary>
    public static void SalvarPrint(string arquivo, bool recuperacao = false, bool gestao = false)
    {
        var amostra = new List<Funcionario> { new() { Id = 1, Nome = "Lucas Emanuel" }, new() { Id = 2, Nome = "Ana Souza" }, new() { Id = 3, Nome = "Bruno Lima" } };
        var janela = new LoginWindow(null, podeCancelar: false, amostra, gestao);
        if (gestao) janela._cadeado.Visibility = Visibility.Visible;
        janela._cenaGestao?.MostrarEstatica();
        janela.MontarEscolha(amostra);
        if (recuperacao) janela.Alternar(true);
        var raiz = janela._raiz;
        janela.Content = null;
        var tamanho = new Size(janela.Width, janela.Height);
        raiz.Measure(tamanho);
        raiz.Arrange(new Rect(tamanho));
        raiz.UpdateLayout();
        AberturaPdv.Salvar(raiz, tamanho, arquivo);
    }
}
