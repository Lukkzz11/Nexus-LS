using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using NexusLS.App.Aparencia;
using Path = System.Windows.Shapes.Path;

namespace NexusLS.App.Views;

public enum TipoAviso { Sucesso, Erro, Alerta, Info }

/// <summary>
/// Avisos rápidos animados (seção 8.2, nº 7 do VISUAL_NOVO): entram deslizando no canto de baixo à direita da janela
/// que está na frente e saem sozinhos em 3,2 s, com a barrinha do tempo embaixo. Cada tipo tem um gesto: no sucesso o
/// ✓ se desenha, no erro o ícone treme, no alerta o ! pulsa e na informação o ícone gira. O de erro fica até a pessoa
/// fechar. Nunca travam a tela (seção 8.9) e, no modo leve, aparecem e somem sem movimento.
/// </summary>
public static class Avisos
{
    public static readonly TimeSpan Tempo = TimeSpan.FromSeconds(3.2);

    public static void Sucesso(string texto) => Mostrar(TipoAviso.Sucesso, texto);
    public static void Erro(string texto) => Mostrar(TipoAviso.Erro, texto);
    public static void Alerta(string texto) => Mostrar(TipoAviso.Alerta, texto);
    public static void Info(string texto) => Mostrar(TipoAviso.Info, texto);

    /// <summary>Mostra o aviso na janela ativa (ou na principal). Fora do programa (testes) não faz nada.</summary>
    /// <summary>Quantos avisos de erro ou alerta já apareceram (o "✓ Salvo" só aparece se nenhum surgiu enquanto salvava).</summary>
    public static int Problemas => _problemas;
    private static int _problemas;

    public static void Mostrar(TipoAviso tipo, string texto, Window? janela = null)
    {
        if (tipo is TipoAviso.Erro or TipoAviso.Alerta && !string.IsNullOrWhiteSpace(texto)) Interlocked.Increment(ref _problemas);
        if (string.IsNullOrWhiteSpace(texto) || Application.Current is not { } app) return;
        if (!app.Dispatcher.CheckAccess())
        {
            app.Dispatcher.BeginInvoke(() => Mostrar(tipo, texto, janela));
            return;
        }
        janela ??= app.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? app.MainWindow;
        if (janela is null || !janela.IsLoaded || janela.Content is not UIElement raiz) return;
        if (AdornerLayer.GetAdornerLayer(raiz) is not { } camada) return;
        CamadaAvisos.Da(camada, raiz).Adicionar(tipo, texto.Trim());
    }
}

/// <summary>A pilha de avisos por cima da janela. Só ocupa o canto; o resto da tela continua recebendo os cliques.</summary>
internal sealed class CamadaAvisos : Adorner
{
    private const int Maximo = 4;
    private static readonly ConditionalWeakTable<UIElement, CamadaAvisos> Camadas = new();

    private readonly StackPanel _pilha = new()
    {
        Width = 340, Margin = new Thickness(16), VerticalAlignment = VerticalAlignment.Bottom,
        HorizontalAlignment = HorizontalAlignment.Right,
    };
    private readonly VisualCollection _filhos;

    private CamadaAvisos(UIElement raiz) : base(raiz)
    {
        _filhos = new VisualCollection(this) { _pilha };
    }

    public static CamadaAvisos Da(AdornerLayer camada, UIElement raiz)
    {
        if (Camadas.TryGetValue(raiz, out var existente)) return existente;
        var nova = new CamadaAvisos(raiz);
        camada.Add(nova);
        Camadas.Add(raiz, nova);
        return nova;
    }

    public void Adicionar(TipoAviso tipo, string texto)
    {
        // O mesmo aviso repetido (clicar Salvar duas vezes) não empilha: o antigo sai.
        foreach (var a in _pilha.Children.OfType<CartaoAviso>().Where(a => a.Texto == texto).ToList()) a.Sair();
        while (_pilha.Children.OfType<CartaoAviso>().Count(a => !a.Saindo) >= Maximo)
            _pilha.Children.OfType<CartaoAviso>().First(a => !a.Saindo).Sair();
        var cartao = new CartaoAviso(tipo, texto, c => _pilha.Children.Remove(c));
        _pilha.Children.Add(cartao);
        cartao.Entrar();
    }

    protected override int VisualChildrenCount => _filhos.Count;
    protected override Visual GetVisualChild(int index) => _filhos[index];

    protected override Size MeasureOverride(Size constraint)
    {
        var tamanho = AdornedElement.RenderSize;
        _pilha.Measure(tamanho);
        return tamanho;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _pilha.Arrange(new Rect(AdornedElement.RenderSize));
        return finalSize;
    }
}

/// <summary>Um aviso: ícone redondo com o gesto do tipo, título em negrito, o resto do texto embaixo.</summary>
public sealed class CartaoAviso : Border
{
    private static readonly Duration Entrada = TimeSpan.FromMilliseconds(450), Saida = TimeSpan.FromMilliseconds(350);

    public string Texto { get; }
    public bool Saindo { get; private set; }

    private readonly TipoAviso _tipo;
    private readonly Action<CartaoAviso> _remover;
    private readonly TranslateTransform _desliza = new();
    private readonly Border _icone;
    private readonly Path _marca;
    private readonly Rectangle _barra;
    private DispatcherTimer? _relogio;

    public CartaoAviso(TipoAviso tipo, string texto, Action<CartaoAviso> remover)
    {
        _tipo = tipo;
        _remover = remover;
        Texto = texto;

        var chaveCor = tipo switch
        {
            TipoAviso.Sucesso => "CorSucesso",
            TipoAviso.Erro => "CorPerigo",
            TipoAviso.Alerta => "CorAviso",
            _ => "CorPrimaria",
        };
        var cor = Application.Current.TryFindResource(chaveCor) as SolidColorBrush ?? Brushes.SteelBlue;

        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(12, 10, 12, 12);
        Margin = new Thickness(0, 8, 0, 0);
        BorderThickness = new Thickness(1);
        ClipToBounds = true;
        Cursor = Cursors.Hand;
        RenderTransform = _desliza;
        SetResourceReference(BackgroundProperty, "CorPainel");
        SetResourceReference(BorderBrushProperty, "CorBorda");
        Efeitos.SetTipo(this, "Suspenso");
        AutomationProperties.SetName(this, texto);
        ToolTip = tipo == TipoAviso.Erro ? "Clique para fechar" : null;

        // Ícone: círculo com o fundo na cor do tipo bem clarinha e o desenho em linha (igual à web aprovada).
        _marca = new Path
        {
            Data = Geometry.Parse(tipo switch
            {
                TipoAviso.Sucesso => "M5,12.5 L9.5,17 L19,7.5",
                TipoAviso.Erro => "M7,7 L17,17 M17,7 L7,17",
                TipoAviso.Alerta => "M12,6 L12,14 M12,18.5 L12,18.51",
                _ => "M12,11 L12,17 M12,7.5 L12,7.51",
            }),
            StrokeThickness = 2.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        };
        _marca.SetResourceReference(Shape.StrokeProperty, chaveCor);
        var desenho = new Canvas { Width = 24, Height = 24, Children = { _marca } };
        if (tipo == TipoAviso.Info)
        {
            var aro = new Ellipse { Width = 18, Height = 18, StrokeThickness = 1.6 };
            aro.SetResourceReference(Shape.StrokeProperty, chaveCor);
            Canvas.SetLeft(aro, 3);
            Canvas.SetTop(aro, 3);
            desenho.Children.Add(aro);
        }
        _icone = new Border
        {
            Width = 34, Height = 34, CornerRadius = new CornerRadius(17), VerticalAlignment = VerticalAlignment.Top,
            Background = new SolidColorBrush(Color.FromArgb(0x26, cor.Color.R, cor.Color.G, cor.Color.B)),
            RenderTransformOrigin = new Point(0.5, 0.5),
            Child = new Viewbox { Width = 20, Height = 20, Child = desenho },
        };

        var (titulo, resto) = Dividir(texto);
        var textos = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var tTitulo = new TextBlock { Text = titulo, FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        tTitulo.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        textos.Children.Add(tTitulo);
        if (resto.Length > 0)
        {
            var tResto = new TextBlock { Text = resto, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            tResto.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
            textos.Children.Add(tResto);
        }

        var grade = new Grid();
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grade.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grade.Children.Add(_icone);
        Grid.SetColumn(textos, 1);
        grade.Children.Add(textos);
        if (tipo == TipoAviso.Erro)
        {
            grade.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var fechar = new TextBlock { Text = "✕", FontSize = 12, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
            fechar.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
            Grid.SetColumn(fechar, 2);
            grade.Children.Add(fechar);
        }

        // Barrinha do tempo encostada embaixo (só nos que somem sozinhos).
        _barra = new Rectangle
        {
            Height = 3, Opacity = 0.5, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-12, 0, -12, -12),
            RenderTransform = new ScaleTransform(1, 1), Visibility = tipo == TipoAviso.Erro ? Visibility.Collapsed : Visibility.Visible,
        };
        _barra.SetResourceReference(Shape.FillProperty, chaveCor);
        var tudo = new Grid { Children = { grade, _barra } };
        Child = tudo;

        MouseLeftButtonUp += (_, _) => Sair();
    }

    /// <summary>"Produto salvo. O preço novo já vale no PDV." vira título + texto de apoio.</summary>
    private static (string Titulo, string Resto) Dividir(string texto)
    {
        for (var i = 0; i < texto.Length - 2; i++)
        {
            if (texto[i] is ('.' or '!' or '?') && texto[i + 1] == ' ' && i >= 8 && i <= 70)
                return (texto[..(i + 1)].TrimEnd('.'), texto[(i + 2)..].Trim());
        }
        return (texto, "");
    }

    public void Entrar()
    {
        var anima = GerenciadorDeDesempenho.AnimacoesAtivas;
        if (anima)
        {
            _desliza.X = 380;
            Opacity = 0;
            _desliza.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(0, Entrada) { EasingFunction = new CurvaCss(0.2, 0.9, 0.25, 1.2) });
            BeginAnimation(OpacityProperty, new DoubleAnimation(1, Entrada) { EasingFunction = new CurvaCss(0.2, 0.9, 0.25, 1.2) });
            Gesto();
        }

        if (_tipo == TipoAviso.Erro) return;
        if (anima)
        {
            _barra.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0, Avisos.Tempo));
        }
        _relogio = new DispatcherTimer { Interval = Avisos.Tempo };
        _relogio.Tick += (_, _) => Sair();
        _relogio.Start();
    }

    /// <summary>O movimento próprio de cada tipo, logo depois de o aviso chegar.</summary>
    private void Gesto()
    {
        var espera = TimeSpan.FromMilliseconds(300);
        switch (_tipo)
        {
            case TipoAviso.Sucesso:
                // O ✓ mede ~20 unidades = ~7,6 espessuras de 2,6: o tracejado de 8 o esconde e ele se desenha.
                _marca.StrokeDashArray = new DoubleCollection { 8, 8 };
                _marca.StrokeDashOffset = 8;
                _marca.BeginAnimation(Shape.StrokeDashOffsetProperty,
                    new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(450)) { BeginTime = espera, EasingFunction = new CurvaCss(0, 0, 0.58, 1) });
                break;
            case TipoAviso.Erro:
                var treme = new TranslateTransform();
                _icone.RenderTransform = treme;
                var k = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(350), Duration = TimeSpan.FromMilliseconds(400) };
                foreach (var (t, x) in new[] { (0.0, 0.0), (0.2, -4.0), (0.4, 4.0), (0.6, -4.0), (0.8, 4.0), (1.0, 0.0) })
                    k.KeyFrames.Add(new EasingDoubleKeyFrame(x, KeyTime.FromPercent(t), CurvaCss.Ease));
                treme.BeginAnimation(TranslateTransform.XProperty, k);
                break;
            case TipoAviso.Alerta:
                var escala = new ScaleTransform(1, 1);
                _icone.RenderTransform = escala;
                var pulso = new DoubleAnimation(1, 1.15, TimeSpan.FromMilliseconds(500))
                    { BeginTime = espera, AutoReverse = true, RepeatBehavior = new RepeatBehavior(2), EasingFunction = CurvaCss.Ease };
                escala.BeginAnimation(ScaleTransform.ScaleXProperty, pulso);
                escala.BeginAnimation(ScaleTransform.ScaleYProperty, pulso);
                break;
            default:
                var giro = new RotateTransform(-180);
                _icone.RenderTransform = giro;
                giro.BeginAnimation(RotateTransform.AngleProperty,
                    new DoubleAnimation(-180, 0, TimeSpan.FromSeconds(1)) { BeginTime = espera, EasingFunction = new CurvaCss(0.3, 0.7, 0.3, 1) });
                break;
        }
    }

    public void Sair()
    {
        if (Saindo) return;
        Saindo = true;
        _relogio?.Stop();
        if (!GerenciadorDeDesempenho.AnimacoesAtivas)
        {
            _remover(this);
            return;
        }
        IsHitTestVisible = false;
        var vai = new DoubleAnimation(380, Saida) { EasingFunction = new CurvaCss(0.42, 0, 1, 1) };
        vai.Completed += (_, _) => _remover(this);
        _desliza.BeginAnimation(TranslateTransform.XProperty, vai);
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, Saida) { EasingFunction = new CurvaCss(0.42, 0, 1, 1) });
    }
}
