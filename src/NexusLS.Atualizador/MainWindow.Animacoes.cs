using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NexusLS.Atualizador;

public partial class MainWindow
{
    private EfeitosHub? _efeitos;
    private EfeitosHub Efeitos => _efeitos ??= new EfeitosHub(RootGrid);

    /// <summary>Abre (ou reaproveita) o painel de instalações e acrescenta uma linha para o app.</summary>
    private TarefaInstalacao NovaTarefa(string app, string nome) => Efeitos.NovaTarefa(app, nome);

    private void AnimarLancamento(object? origem, string app, string nome = "")
    {
        if (IsVisible) Efeitos.AnimarLancamento(origem, app, nome);
    }
}

/// <summary>
/// Animações do Hub: o "salto" ao abrir um app e o painel que acompanha instalações e atualizações.
/// Com as animações do Windows desligadas, o salto não aparece e o painel só surge e some.
/// </summary>
public sealed class EfeitosHub(Grid raiz)
{
    private PainelInstalacoes? _painel;
    private Canvas? _camada;

    // ==================== VISUAL DE CADA APP ====================

    private static (string? Icone, Color Cor, string Gradiente) AparenciaDoApp(string app) => app switch
    {
        "pdv" => ("app-pdv.png", Cor("#2563EB"), "GradNexusLS"),
        "gestao" => ("app-gestao.png", Cor("#0EA5E9"), "GradGestao"),
        "etiquetas" => ("app-etiquetas.png", Cor("#D97706"), "GradBarTender"),
        "catalogo" => (null, Cor("#059669"), "GradCatalogo"),
        "alinhavo" => (null, Cor("#7C3AED"), "GradAlinhavo"),
        _ => (null, Cor("#0284C7"), "GradBannerSistema"),
    };

    private static Color Cor(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    /// <summary>Ícone do app: o oficial quando existe; senão um quadrado na cor do app com a inicial do nome.</summary>
    private FrameworkElement CriarIconeApp(string app, string nome, double tamanho)
    {
        var (icone, cor, gradiente) = AparenciaDoApp(app);
        if (icone is not null)
        {
            var img = new Image
            {
                Width = tamanho, Height = tamanho,
                Source = new BitmapImage(new Uri("pack://application:,,,/Assets/" + icone)),
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            return img;
        }
        var semNexus = nome.Replace("Nexus ", "").Trim();
        return new Border
        {
            Width = tamanho, Height = tamanho, CornerRadius = new CornerRadius(tamanho * 0.24),
            Background = raiz.TryFindResource(gradiente) as Brush ?? new SolidColorBrush(cor),
            Child = new Viewbox
            {
                Margin = new Thickness(tamanho * 0.22),
                Child = new TextBlock
                {
                    Text = semNexus.Length == 0 ? "N" : semNexus[..1].ToUpperInvariant(),
                    FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                },
            },
        };
    }

    // ==================== INSTALAÇÕES ====================

    public TarefaInstalacao NovaTarefa(string app, string nome)
    {
        if (_painel is null)
        {
            var painel = new PainelInstalacoes();
            Grid.SetColumnSpan(painel, Math.Max(1, raiz.ColumnDefinitions.Count));
            Panel.SetZIndex(painel, 90);
            painel.Fechado += () =>
            {
                raiz.Children.Remove(painel);
                if (_painel == painel) _painel = null;
            };
            raiz.Children.Add(painel);
            _painel = painel;
        }
        return _painel.Adicionar(CriarIconeApp(app, nome, 32), AparenciaDoApp(app).Cor, nome);
    }

    // ==================== ABRIR UM APP ====================

    private Canvas Camada
    {
        get
        {
            if (_camada is null)
            {
                _camada = new Canvas { IsHitTestVisible = false };
                Grid.SetColumnSpan(_camada, Math.Max(1, raiz.ColumnDefinitions.Count));
                Panel.SetZIndex(_camada, 95);
                raiz.Children.Add(_camada);
            }
            return _camada;
        }
    }

    /// <summary>
    /// O ícone do app "salta" de onde foi o clique (cresce e se desfaz) com dois anéis na cor do app:
    /// mostra na hora que o clique funcionou, mesmo que o app demore a aparecer.
    /// </summary>
    public void AnimarLancamento(object? origem, string app, string nome = "")
    {
        if (!SystemParameters.ClientAreaAnimation) return;

        Point centro;
        if (origem is FrameworkElement fe && fe.IsVisible && fe.ActualWidth > 0 && fe.IsDescendantOf(raiz))
            centro = fe.TranslatePoint(new Point(fe.ActualWidth / 2, fe.ActualHeight / 2), raiz);
        else
            centro = new Point(raiz.ActualWidth / 2, raiz.ActualHeight / 2);

        var camada = Camada;
        var criados = new List<UIElement>();
        var cor = AparenciaDoApp(app).Cor;
        var saida = new CubicEase { EasingMode = EasingMode.EaseOut };

        for (var i = 0; i < 2; i++)
        {
            const double d = 44;
            var escala = new ScaleTransform(1, 1, d / 2, d / 2);
            // Um anel branco (aparece sobre o cartão colorido) e um na cor do app (aparece sobre o fundo claro).
            var anel = new Ellipse
            {
                Width = d, Height = d, Stroke = i == 0 ? Brushes.White : new SolidColorBrush(cor),
                StrokeThickness = 4, Opacity = 0, RenderTransform = escala,
            };
            Canvas.SetLeft(anel, centro.X - d / 2);
            Canvas.SetTop(anel, centro.Y - d / 2);
            camada.Children.Add(anel);
            criados.Add(anel);

            var inicio = TimeSpan.FromMilliseconds(i * 130);
            var cresce = new DoubleAnimation(0.6, 4.2, TimeSpan.FromMilliseconds(620)) { BeginTime = inicio, EasingFunction = saida };
            escala.BeginAnimation(ScaleTransform.ScaleXProperty, cresce);
            escala.BeginAnimation(ScaleTransform.ScaleYProperty, cresce);
            anel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.95, 0, TimeSpan.FromMilliseconds(620)) { BeginTime = inicio, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
        }

        const double tamanho = 64;
        var icone = CriarIconeApp(app, nome, tamanho);
        var escalaIcone = new ScaleTransform(0.7, 0.7, tamanho / 2, tamanho / 2);
        icone.RenderTransform = escalaIcone;
        icone.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.3, Color = Color.FromRgb(15, 23, 42) };
        Canvas.SetLeft(icone, centro.X - tamanho / 2);
        Canvas.SetTop(icone, centro.Y - tamanho / 2);
        camada.Children.Add(icone);
        criados.Add(icone);

        // Surge com um pequeno "pop" e depois se projeta para frente, desfazendo-se.
        var salto = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(600) };
        salto.KeyFrames.Add(new EasingDoubleKeyFrame(1.1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(170)), new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut }));
        salto.KeyFrames.Add(new EasingDoubleKeyFrame(2.4, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(600)), new CubicEase { EasingMode = EasingMode.EaseOut }));
        escalaIcone.BeginAnimation(ScaleTransform.ScaleXProperty, salto);
        escalaIcone.BeginAnimation(ScaleTransform.ScaleYProperty, salto);
        var some = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(600) };
        some.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(280))));
        some.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(600)), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
        icone.BeginAnimation(UIElement.OpacityProperty, some);

        var limpar = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        limpar.Tick += (_, _) =>
        {
            limpar.Stop();
            foreach (var e in criados) camada.Children.Remove(e);
        };
        limpar.Start();
    }

    // ==================== CONFERÊNCIA ====================

    /// <summary>
    /// Roda o salto e o painel numa janela fora da tela (sem foco, sem carregar o Hub) e salva quadros em PNG:
    /// --capturar-animacoes [pasta].
    /// </summary>
    public static async Task SalvarQuadrosAsync(string pasta)
    {
        Directory.CreateDirectory(pasta);
        var grade = new Grid { Background = new SolidColorBrush(Cor("#F3F6FB")) };
        var botao = new Border
        {
            Width = 260, Height = 150, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(Cor("#2563EB")),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(120, 120, 0, 0),
        };
        grade.Children.Add(botao);
        var janela = new Window
        {
            Width = 1100, Height = 700, Left = -20000, Top = -20000, WindowStartupLocation = WindowStartupLocation.Manual,
            ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Content = grade,
        };
        janela.Show();
        await Task.Delay(300);

        void Salvar(string nome)
        {
            grade.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)grade.ActualWidth, (int)grade.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(grade);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using var arquivo = File.Create(System.IO.Path.Combine(pasta, nome + ".png"));
            png.Save(arquivo);
        }

        var efeitos = new EfeitosHub(grade);
        efeitos.AnimarLancamento(botao, "pdv", "Nexus LS");
        for (var i = 0; i < 8; i++) { await Task.Delay(80); Salvar($"salto_{i}"); }

        await Task.Delay(500);
        var a = efeitos.NovaTarefa("pdv", "Nexus LS e Gestão");
        var b = efeitos.NovaTarefa("etiquetas", "Nexus Etiquetas");
        var c = efeitos.NovaTarefa("catalogo", "Nexus Catálogo");
        await Task.Delay(150); Salvar("painel_0_entrando");
        await Task.Delay(300);
        a.Progresso(0.42); c.Progresso(0.15);
        await Task.Delay(100); Salvar("painel_1_baixando");
        a.Progresso(1); a.Etapa("Instalando…"); c.Progresso(0.83);
        await Task.Delay(200); Salvar("painel_2_instalando");
        a.Concluir("Atualizado para a v1.2.137");
        await Task.Delay(120); Salvar("painel_3_carimbando");
        await Task.Delay(400); Salvar("painel_4_carimbado");
        b.Concluir("Atualizado para a v1.2.137"); c.Falhar();
        await Task.Delay(600); Salvar("painel_5_fim");
        await Task.Delay(3200); Salvar("painel_6_fechado");
        janela.Close();
    }
}
