using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using NexusLS.App.Aparencia;
using Path = System.Windows.Shapes.Path;

namespace NexusLS.App.Views;

/// <summary>
/// Os ícones próprios do Nexus (seção 8.7 do VISUAL_NOVO, protótipo em docs/estudo-visual/web/animacoes-detalhes.html):
/// linha arredondada na cor do texto, desenhados em partes. Ao passar o mouse no botão em volta, a parte que importa se
/// mexe uma vez (~0,3 a 0,8 s): o telhado sobe, o carrinho anda, a gaveta abre, a agulha costura... (seção 8.2, nº 8).
/// Parado, fica quieto. No modo leve não mexe. Venda Cliente e Gestão continuam com os ícones antigos (a refazer).
/// </summary>
public sealed class IconeNexus : Viewbox
{
    public static readonly DependencyProperty NomeProperty = DependencyProperty.Register(
        nameof(Nome), typeof(string), typeof(IconeNexus), new PropertyMetadata(null, (d, _) => ((IconeNexus)d).Montar()));

    /// <summary>inicio, pdv, caixa, trocas, orcamentos, maisvendidos, desempenho, resumo, estoqueloja, estoquefabrica,
    /// configuracoes, clientes, relatorios, estoque, nuvemsalva, nuvemcortada, nuvemsincronizando.</summary>
    public string? Nome { get => (string?)GetValue(NomeProperty); set => SetValue(NomeProperty, value); }

    private readonly Canvas _tela = new() { Width = 24, Height = 24, ClipToBounds = false };
    private readonly List<Action> _gestos = new();
    private Storyboard? _continuo;
    private UIElement? _gatilho;

    public IconeNexus()
    {
        Stretch = Stretch.Uniform;
        Child = _tela;
        SnapsToDevicePixels = true;
        Loaded += (_, _) => LigarMouse();
        Unloaded += (_, _) =>
        {
            if (_gatilho is not null) _gatilho.MouseEnter -= AoEntrarMouse;
            _gatilho = null;
            _continuo?.Stop();
        };
    }

    // ===================== desenho =====================

    private Path Linha(string dados, Panel? em = null, double espessura = 1.9)
    {
        var p = new Path
        {
            Data = Geometry.Parse(dados), StrokeThickness = espessura, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        };
        // A cor do traço é a cor do texto do botão (muda com o hover e com o item aberto).
        p.SetBinding(Shape.StrokeProperty, new Binding { Path = new PropertyPath(TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self });
        (em ?? _tela).Children.Add(p);
        return p;
    }

    private static string Circulo(double cx, double cy, double r) =>
        FormattableString.Invariant($"M{cx - r},{cy} A{r},{r} 0 1 1 {cx + r},{cy} A{r},{r} 0 1 1 {cx - r},{cy} Z");

    private static string Retangulo(double x, double y, double w, double h, double r) => FormattableString.Invariant(
        $"M{x + r},{y} H{x + w - r} A{r},{r} 0 0 1 {x + w},{y + r} V{y + h - r} A{r},{r} 0 0 1 {x + w - r},{y + h} H{x + r} A{r},{r} 0 0 1 {x},{y + h - r} V{y + r} A{r},{r} 0 0 1 {x + r},{y} Z");

    /// <summary>Uma parte que se mexe: um Canvas do tamanho do ícone com a própria transformação.</summary>
    private Canvas Parte(double origemX = 12, double origemY = 12)
    {
        var c = new Canvas { Width = 24, Height = 24, RenderTransformOrigin = new Point(origemX / 24, origemY / 24) };
        var grupo = new TransformGroup { Children = { new ScaleTransform(), new RotateTransform(), new TranslateTransform() } };
        c.RenderTransform = grupo;
        _tela.Children.Add(c);
        return c;
    }

    private static ScaleTransform Escala(Canvas c) => (ScaleTransform)((TransformGroup)c.RenderTransform).Children[0];
    private static RotateTransform Giro(Canvas c) => (RotateTransform)((TransformGroup)c.RenderTransform).Children[1];
    private static TranslateTransform Desloca(Canvas c) => (TranslateTransform)((TransformGroup)c.RenderTransform).Children[2];

    /// <summary>Quadros-chave (tempo em s, valor) de ida e volta; termina no ponto de partida.</summary>
    private static DoubleAnimationUsingKeyFrames Quadros(double atraso, double partida, (double t, double v)[] q)
    {
        var a = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromSeconds(atraso), FillBehavior = FillBehavior.Stop };
        a.KeyFrames.Add(new LinearDoubleKeyFrame(q.Length > 0 && q[0].t == 0 ? q[0].v : partida, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        foreach (var (t, v) in q.Where(x => x.t > 0))
            a.KeyFrames.Add(new EasingDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t)), new SineEase { EasingMode = EasingMode.EaseInOut }));
        return a;
    }

    private void Gesto(Animatable alvo, DependencyProperty prop, double atraso, params (double t, double v)[] q) =>
        _gestos.Add(() => alvo.BeginAnimation(prop, Quadros(atraso, (double)alvo.GetAnimationBaseValue(prop), q)));

    private void Montar()
    {
        _tela.Children.Clear();
        _gestos.Clear();
        _continuo?.Stop();
        _continuo = null;
        switch (Nome)
        {
            case "inicio":
            {
                Linha("M5,10 V20 H19 V10 M10,20 V15 H14 V20");
                var telhado = Parte();
                Linha("M3,11 L12,4 L21,11", telhado);
                Gesto(Desloca(telhado), TranslateTransform.YProperty, 0, (0.15, -3), (0.45, 0));
                break;
            }
            case "pdv":
            {
                var carro = Parte();
                Linha("M3,4 H5 L7.4,15 H17.8 L19.8,7 H6.3", carro);
                Linha(Circulo(9, 19, 1.6), carro);
                Linha(Circulo(17, 19, 1.6), carro);
                Gesto(Desloca(carro), TranslateTransform.XProperty, 0, (0.15, 3), (0.3, -1), (0.5, 0));
                Gesto(Giro(carro), RotateTransform.AngleProperty, 0, (0.15, -6), (0.5, 0));
                break;
            }
            case "caixa":
            {
                Linha(Retangulo(4, 3, 16, 9, 2) + " M8,7 H16");
                var gaveta = Parte();
                Linha(Retangulo(3, 13, 18, 7, 1.5) + " M10,16.5 H14", gaveta);
                Gesto(Desloca(gaveta), TranslateTransform.YProperty, 0, (0.3, 2.5), (0.7, 0));
                break;
            }
            case "trocas":
            {
                Linha("M5,8 H19 L17.8,21 H6.2 Z M9,8 A3,3 0 0 1 15,8");
                var setas = Parte(12, 15.5);
                Linha("M9.5,14.5 A2.5,2.5 0 0 1 14.1,13.2 M14.5,15.5 A2.5,2.5 0 0 1 9.9,16.8 M14.3,11.8 V13.4 H12.7 M9.7,18.2 V16.6 H11.3", setas);
                Gesto(Giro(setas), RotateTransform.AngleProperty, 0, (0.7, 180));
                break;
            }
            case "orcamentos":
            {
                var prancheta = Parte(12, 12.5);
                Linha(Retangulo(5, 4, 14, 17, 2) + " M9,4 V2.8 H15 V4", prancheta);
                Linha("M14,10 H11 A1.5,1.5 0 0 0 11,13 H13 A1.5,1.5 0 0 1 13,16 H10 M12,8.8 V17.2", prancheta);
                Gesto(Giro(prancheta), RotateTransform.AngleProperty, 0, (0.18, -12), (0.42, 8), (0.6, 0));
                break;
            }
            case "maisvendidos":
            {
                Linha("M3,13 V6 H10 L19,15 L13,21 Z " + Circulo(7, 9.5, 1.2));
                var estrela = Parte(18, 5.5);
                Linha("M18,2.5 L19,4.5 L21.2,4.8 L19.6,6.3 L20,8.5 L18,7.5 L16,8.5 L16.4,6.3 L14.8,4.8 L17,4.5 Z", estrela, 1.5);
                Gesto(Escala(estrela), ScaleTransform.ScaleXProperty, 0, (0.35, 1.35), (0.7, 1));
                Gesto(Escala(estrela), ScaleTransform.ScaleYProperty, 0, (0.35, 1.35), (0.7, 1));
                Gesto(Giro(estrela), RotateTransform.AngleProperty, 0, (0.35, 72), (0.7, 0));
                break;
            }
            case "desempenho":
            {
                Linha("M3.5,17 A8.5,8.5 0 1 1 20.5,17 M6,17 L6.01,17 M18,17 L18.01,17 M12,8.5 L12,8.51 " + Circulo(12, 17, 1.3));
                var agulha = Parte(12, 17);
                Linha("M12,17 L16.5,12", agulha);
                Gesto(Giro(agulha), RotateTransform.AngleProperty, 0, (0.36, -70), (0.9, 0));
                break;
            }
            case "resumo":
            {
                Linha(Retangulo(2.5, 13, 8, 8, 1) + " " + Retangulo(4.5, 5, 8, 8, 1));
                var barras = Parte(18, 21);
                Linha("M15,21 V17 M18,21 V14 M21,21 V11", barras);
                Gesto(Escala(barras), ScaleTransform.ScaleYProperty, 0, (0, 0.2), (0.6, 1));
                break;
            }
            case "estoqueloja":
            {
                Linha("M3,4 H21 M5,4 V21 M19,4 V21");
                var cabide1 = Parte(9.5, 4);
                Linha("M9.5,4 V6.2 L6,9.5 H13 L9.5,6.2 M6.5,9.5 V15.5 H12.5 V9.5", cabide1);
                var cabide2 = Parte(15, 4);
                Linha("M15,4 V6.2 L12.4,8.8 H17.6 L15,6.2", cabide2);
                Gesto(Giro(cabide1), RotateTransform.AngleProperty, 0, (0.2, 12), (0.48, -8), (0.8, 0));
                Gesto(Giro(cabide2), RotateTransform.AngleProperty, 0.1, (0.2, 12), (0.48, -8), (0.8, 0));
                break;
            }
            case "estoquefabrica":
            {
                Linha(Retangulo(2.5, 17.5, 19, 3, 1) + " M6,17.5 V7 A2,2 0 0 1 8,5 H17.5 A2.5,2.5 0 0 1 20,7.5 V10 H13.5 " + Circulo(17.5, 7.5, 1));
                var agulha = Parte();
                Linha("M15,10 V14.5 M13.3,14.5 H16.7", agulha);
                Gesto(Desloca(agulha), TranslateTransform.YProperty, 0,
                    (0.125, 2.5), (0.25, 0), (0.375, 2.5), (0.5, 0), (0.625, 2.5), (0.75, 0));
                break;
            }
            case "configuracoes":
            {
                var engrenagem = Parte();
                Linha(Circulo(12, 12, 3) + " " + Circulo(12, 12, 6.8), engrenagem);
                var dentes = string.Join(" ", Enumerable.Range(0, 8).Select(i =>
                {
                    var a = i * Math.PI / 4;
                    return FormattableString.Invariant($"M{12 + 6.8 * Math.Cos(a):0.##},{12 + 6.8 * Math.Sin(a):0.##} L{12 + 9.2 * Math.Cos(a):0.##},{12 + 9.2 * Math.Sin(a):0.##}");
                }));
                Linha(dentes, engrenagem, 2.6);
                Gesto(Giro(engrenagem), RotateTransform.AngleProperty, 0, (0.6, 90));
                break;
            }
            case "clientes":
            {
                Linha(Circulo(9, 8, 3) + " M3,20 A6,6 0 0 1 15,20");
                var outra = Parte(17, 14);
                Linha(Circulo(17, 9, 2.4) + " M15.5,14.3 C18.5,14.5 21,16.6 21,20", outra);
                Gesto(Desloca(outra), TranslateTransform.XProperty, 0, (0.18, 3), (0.45, 0));
                Gesto(Escala(outra), ScaleTransform.ScaleXProperty, 0, (0.18, 1.1), (0.45, 1));
                Gesto(Escala(outra), ScaleTransform.ScaleYProperty, 0, (0.18, 1.1), (0.45, 1));
                break;
            }
            case "relatorios":
            {
                Linha("M3,21 H21");
                foreach (var (x, topo, alvo) in new[] { (6.0, 12.0, 1.5), (12.0, 6.0, 0.6), (18.0, 9.0, 1.35) })
                {
                    var barra = Parte(x, 18);
                    Linha(FormattableString.Invariant($"M{x},18 V{topo}"), barra, 2.2);
                    Gesto(Escala(barra), ScaleTransform.ScaleYProperty, 0, (0.18, alvo), (0.45, 1));
                }
                break;
            }
            case "estoque":
            {
                Linha("M5,10 H19 V20 H5 Z M10,14 H14");
                var tampa = Parte(4, 10);
                Linha("M4,6 H20 V10 H4 Z", tampa);
                Gesto(Giro(tampa), RotateTransform.AngleProperty, 0, (0.18, -28), (0.5, 0));
                break;
            }
            case "nuvemsalva":
            {
                Linha(Nuvem);
                var visto = Parte();
                Linha("M9.8,14 L11.4,15.6 L14.4,12.6", visto);
                Gesto(Escala(visto), ScaleTransform.ScaleXProperty, 0, (0, 0.3), (0.5, 1));
                Gesto(Escala(visto), ScaleTransform.ScaleYProperty, 0, (0, 0.3), (0.5, 1));
                break;
            }
            case "nuvemcortada":
            {
                Linha(Nuvem).Opacity = 0.6;
                var corte = Linha("M4,4 L20,20");
                corte.ClearValue(Shape.StrokeProperty);
                corte.Stroke = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
                break;
            }
            case "nuvemsincronizando":
            {
                Linha(Nuvem);
                var setas = Parte(12, 14);
                Linha("M10,13.5 A2,2 0 0 1 13.4,12.5 M14,14.5 A2,2 0 0 1 10.6,15.5", setas);
                // Gira devagar o tempo todo enquanto sincroniza (é o único que se mexe parado).
                _continuo = new Storyboard();
                var gira = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.6)) { RepeatBehavior = RepeatBehavior.Forever };
                Storyboard.SetTarget(gira, setas);
                Storyboard.SetTargetProperty(gira, new PropertyPath("RenderTransform.Children[1].Angle"));
                _continuo.Children.Add(gira);
                if (IsLoaded && GerenciadorDeDesempenho.AnimacoesAtivas) _continuo.Begin();
                break;
            }
        }
    }

    private const string Nuvem = "M7,18 H17 A4,4 0 0 0 17.5,10 A6,6 0 0 0 6,11.5 A3.5,3.5 0 0 0 7,18 Z";

    // ===================== mouse =====================

    private void LigarMouse()
    {
        if (_continuo is not null && GerenciadorDeDesempenho.AnimacoesAtivas) _continuo.Begin();
        if (_gatilho is not null) return;
        // O gesto toca quando o mouse entra no botão (ou item) em volta, não só no desenho pequeno.
        DependencyObject? atual = this;
        while (atual is not null and not ButtonBase) atual = VisualTreeHelper.GetParent(atual);
        _gatilho = atual as UIElement ?? this;
        _gatilho.MouseEnter += AoEntrarMouse;
    }

    private void AoEntrarMouse(object sender, System.Windows.Input.MouseEventArgs e) => Tocar();

    /// <summary>Faz o gesto do ícone uma vez (também usado nas demonstrações).</summary>
    public void Tocar()
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return;
        foreach (var g in _gestos) g();
    }
}
