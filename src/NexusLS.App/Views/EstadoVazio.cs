using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using NexusLS.App.Aparencia;

namespace NexusLS.App.Views;

/// <summary>
/// Tela vazia padrão: ilustração com sombra de contato, título, texto e um botão opcional.
/// A ilustração vem de Assets/Ilustracoes/&lt;nome&gt;.png; no tema escuro usa &lt;nome&gt;-escuro.png se existir.
/// Sem ilustração (nome vazio ou arquivo inexistente) mostra só os textos.
/// </summary>
public sealed class EstadoVazio : StackPanel
{
    public static readonly DependencyProperty IlustracaoProperty = Registrar(nameof(Ilustracao), (e, _) => e.CarregarImagem());
    public static readonly DependencyProperty TituloProperty = Registrar(nameof(Titulo), (e, v) => e.MostrarTexto(e._titulo, v));
    public static readonly DependencyProperty TextoProperty = Registrar(nameof(Texto), (e, v) => e.MostrarTexto(e._texto, v));
    public static readonly DependencyProperty TextoAcaoProperty = Registrar(nameof(TextoAcao), (e, _) => e.AtualizarBotao());
    public static readonly DependencyProperty AcaoProperty = DependencyProperty.Register(
        nameof(Acao), typeof(ICommand), typeof(EstadoVazio), new PropertyMetadata(null, (d, _) => ((EstadoVazio)d).AtualizarBotao()));
    public static readonly DependencyProperty TamanhoProperty = DependencyProperty.Register(
        nameof(Tamanho), typeof(double), typeof(EstadoVazio), new PropertyMetadata(128.0, (d, _) => ((EstadoVazio)d).AjustarTamanho()));

    public string Ilustracao { get => (string)GetValue(IlustracaoProperty); set => SetValue(IlustracaoProperty, value); }
    public string Titulo { get => (string)GetValue(TituloProperty); set => SetValue(TituloProperty, value); }
    public string Texto { get => (string)GetValue(TextoProperty); set => SetValue(TextoProperty, value); }
    public string TextoAcao { get => (string)GetValue(TextoAcaoProperty); set => SetValue(TextoAcaoProperty, value); }
    public ICommand? Acao { get => (ICommand?)GetValue(AcaoProperty); set => SetValue(AcaoProperty, value); }
    /// <summary>Lado da ilustração: 128 (padrão), 96 em painel menor, 160 em boas-vindas.</summary>
    public double Tamanho { get => (double)GetValue(TamanhoProperty); set => SetValue(TamanhoProperty, value); }

    private readonly Image _imagem = new() { Stretch = Stretch.Uniform };
    private readonly Ellipse _sombra = new() { VerticalAlignment = VerticalAlignment.Bottom, Fill = Sombra };
    private readonly Grid _palco = new() { HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed };
    private readonly TextBlock _titulo = new() { FontSize = 18, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0), MaxWidth = 460, Visibility = Visibility.Collapsed };
    private readonly TextBlock _texto = new() { FontSize = 14, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), MaxWidth = 460, Visibility = Visibility.Collapsed };
    private readonly Button _botao = new() { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TranslateTransform _subida = new();
    private readonly TranslateTransform _flutua = new(); // só a ilustração flutua; a sombra fica no chão

    // Sombra de contato: elipse achatada com degradê radial. Uma cor só serve nos dois temas.
    private static readonly Brush Sombra = CriarSombra();

    // Cada PNG é lido uma vez e congelado; telas diferentes reaproveitam o mesmo bitmap.
    private static readonly Dictionary<string, BitmapImage?> Cache = new();

    public EstadoVazio()
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Margin = new Thickness(16, 32, 16, 32);
        RenderOptions.SetBitmapScalingMode(_imagem, BitmapScalingMode.HighQuality);

        _palco.Children.Add(_sombra);
        _palco.Children.Add(_imagem);
        _palco.RenderTransform = _subida;
        _imagem.RenderTransform = _flutua;

        _titulo.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        _texto.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        _botao.SetResourceReference(StyleProperty, "BotaoSecundario");

        Children.Add(_palco);
        Children.Add(_titulo);
        Children.Add(_texto);
        Children.Add(_botao);
        AjustarTamanho();

        IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue) Entrar();
            else _flutua.BeginAnimation(TranslateTransform.YProperty, null); // fora da tela não fica rodando
        };
        Loaded += (_, _) => { GerenciadorDeTema.Mudou -= AoMudarTema; GerenciadorDeTema.Mudou += AoMudarTema; CarregarImagem(); };
        Unloaded += (_, _) => { GerenciadorDeTema.Mudou -= AoMudarTema; _flutua.BeginAnimation(TranslateTransform.YProperty, null); };
    }

    private static Brush CriarSombra()
    {
        var b = new RadialGradientBrush(Color.FromArgb(0x40, 0, 0, 0), Color.FromArgb(0, 0, 0, 0));
        b.Freeze();
        return b;
    }

    private void AoMudarTema(bool escuro) => CarregarImagem();

    private void MostrarTexto(TextBlock alvo, string valor)
    {
        alvo.Text = valor;
        alvo.Visibility = string.IsNullOrWhiteSpace(valor) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void CarregarImagem()
    {
        var nome = Ilustracao;
        _imagem.Source = string.IsNullOrEmpty(nome) ? null
            : (GerenciadorDeTema.EscuroAtivo ? Ler(nome + "-escuro") : null) ?? Ler(nome);
        _palco.Visibility = _imagem.Source is null ? Visibility.Collapsed : Visibility.Visible;
        // Sem imagem, o título é a primeira coisa: não precisa do espaço de cima.
        _titulo.Margin = new Thickness(0, _imagem.Source is null ? 0 : 14, 0, 0);
    }

    private static BitmapImage? Ler(string nome)
    {
        if (Cache.TryGetValue(nome, out var pronto)) return pronto;
        BitmapImage? bmp = null;
        try
        {
            var uri = new Uri($"pack://application:,,,/NexusLS;component/Assets/Ilustracoes/{nome}.png");
            if (Application.GetResourceStream(uri) is not null)   // a variante -escuro pode não existir
            {
                bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = uri;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
            }
        }
        catch (IOException) { bmp = null; }
        catch (InvalidOperationException) { bmp = null; }      // sem Application (testes)
        return Cache[nome] = bmp;
    }

    private void AjustarTamanho()
    {
        _imagem.Width = _imagem.Height = Tamanho;
        _sombra.Width = Tamanho * 0.62;
        _sombra.Height = Tamanho * 0.10;
        _sombra.Margin = new Thickness(0, 0, 0, -Tamanho * 0.02);
    }

    private void AtualizarBotao()
    {
        _botao.Content = TextoAcao;
        _botao.Command = Acao;
        _botao.Visibility = Acao is not null && !string.IsNullOrEmpty(TextoAcao) ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Como na web aprovada (8.3): a ilustração entra subindo (16 px, 600 ms) e depois fica flutuando bem de leve
    /// (5 px, 3,2 s, sem parar enquanto está na tela); o texto aparece logo depois (400 ms, a partir de 250 ms).
    /// No modo leve aparece pronta e parada.
    /// </summary>
    private void Entrar()
    {
        _flutua.BeginAnimation(TranslateTransform.YProperty, null);
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return;
        var suave = new CurvaCss(0.2, 0.8, 0.2, 1); // protótipo (animacoes3.html)
        var entra = TimeSpan.FromMilliseconds(600);
        _palco.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, entra) { EasingFunction = suave });
        _subida.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, 0, entra) { EasingFunction = suave });
        var flutua = new DoubleAnimation(0, -5, TimeSpan.FromSeconds(1.6))
        {
            BeginTime = entra, AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        _flutua.BeginAnimation(TranslateTransform.YProperty, flutua);
        foreach (var t in new UIElement[] { _titulo, _texto, _botao })
            t.BeginAnimation(OpacityProperty, new DoubleAnimationUsingKeyFrames
            {
                KeyFrames =
                {
                    new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)),
                    new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(250))),
                    new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(650))),
                },
                FillBehavior = FillBehavior.Stop
            });
    }

    private static DependencyProperty Registrar(string nome, Action<EstadoVazio, string> mudou) =>
        DependencyProperty.Register(nome, typeof(string), typeof(EstadoVazio),
            new PropertyMetadata("", (d, e) => mudou((EstadoVazio)d, (string)(e.NewValue ?? ""))));
}
