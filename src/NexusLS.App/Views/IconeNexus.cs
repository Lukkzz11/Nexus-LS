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
/// Curvas e tempos iguais aos do CSS do protótipo (<see cref="CurvaCss"/>).
/// </summary>
public sealed class IconeNexus : Viewbox
{
    public static readonly DependencyProperty NomeProperty = DependencyProperty.Register(
        nameof(Nome), typeof(string), typeof(IconeNexus), new PropertyMetadata(null, (d, _) => ((IconeNexus)d).Montar()));

    /// <summary>inicio, pdv, caixa, trocas, orcamentos, maisvendidos, desempenho, resumo, estoqueloja, estoquefabrica,
    /// configuracoes, clientes, relatorios, estoque, pedidos, nuvemsalva, nuvemcortada, nuvemsincronizando.</summary>
    public string? Nome { get => (string?)GetValue(NomeProperty); set => SetValue(NomeProperty, value); }

    private readonly Canvas _tela = new() { Width = 24, Height = 24, ClipToBounds = false };
    private readonly List<Action> _gestos = new();
    private readonly List<Action<bool>> _estados = new();
    private Storyboard? _continuo;
    private UIElement? _gatilho;

    public IconeNexus()
    {
        Stretch = Stretch.Uniform;
        Child = _tela;
        SnapsToDevicePixels = true;
        Loaded += (_, _) => LigarMouse();
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true && Nome is "nuvemsalva" or "nuvemcortada") Tocar();
        };
        Unloaded += (_, _) =>
        {
            if (_gatilho is not null) { _gatilho.MouseEnter -= AoEntrarMouse; _gatilho.MouseLeave -= AoSairMouse; }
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

    /// <summary>Quadros-chave (tempo em s, valor); termina no ponto de partida. A curva vale para cada trecho, como no CSS.</summary>
    private static DoubleAnimationUsingKeyFrames Quadros(double atraso, double partida, IEasingFunction curva, (double t, double v)[] q)
    {
        var a = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromSeconds(atraso), FillBehavior = FillBehavior.Stop };
        a.KeyFrames.Add(new LinearDoubleKeyFrame(q.Length > 0 && q[0].t == 0 ? q[0].v : partida, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        foreach (var (t, v) in q.Where(x => x.t > 0))
            a.KeyFrames.Add(new EasingDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t)), curva));
        return a;
    }

    /// <summary>Gesto de uma vez (os ícones da 8.7: a gaveta abre e fecha, a agulha costura...).</summary>
    private void Gesto(IAnimatable alvo, DependencyProperty prop, double atraso, IEasingFunction curva, params (double t, double v)[] q) =>
        _gestos.Add(() => alvo.BeginAnimation(prop, Quadros(atraso, (double)alvo.GetAnimationBaseValue(prop), curva, q)));

    /// <summary>Gesto que fica enquanto o mouse está em cima e volta ao sair (os ícones do menu da 8.2 nº 8: o telhado
    /// sobe e fica levantado). Transição de 0,35 s com a mola do protótipo.</summary>
    private void Estado(IAnimatable alvo, DependencyProperty prop, double valor, double segundos = 0.35)
    {
        var curva = new CurvaCss(0.3, 1.6, 0.5, 1);
        _estados.Add(dentro => alvo.BeginAnimation(prop,
            new DoubleAnimation(dentro ? valor : (double)alvo.GetAnimationBaseValue(prop), TimeSpan.FromSeconds(segundos)) { EasingFunction = curva }));
    }

    private void Montar()
    {
        _tela.Children.Clear();
        _gestos.Clear();
        _estados.Clear();
        _continuo?.Stop();
        _continuo = null;
        _tela.RenderTransform = Transform.Identity;
        // Traço: 1,9 nos ícones do menu (animacoes.html) e 1,8 nos novos da 8.7 (animacoes-detalhes.html).
        const double menu = 1.9, novo = 1.8;
        var mola = new CurvaCss(0.3, 1.5, 0.5, 1);
        switch (Nome)
        {
            case "inicio":
            {
                var telhado = Parte();
                Linha("M3,11 L12,4 L21,11", telhado, menu);
                Linha("M5,10 V20 H19 V10 M10,20 V15 H14 V20", null, menu);
                Estado(Desloca(telhado), TranslateTransform.YProperty, -3);
                break;
            }
            case "pdv":
            {
                // origem no canto de cima à esquerda do carrinho, como o SVG faz por padrão
                var carro = Parte(3, 4);
                Linha("M3,4 H5 L7.4,15 H17.8 L19.8,7 H6.3", carro, menu);
                Linha(Circulo(9, 19, 1.6), carro, menu);
                Linha(Circulo(17, 19, 1.6), carro, menu);
                Gesto(Desloca(carro), TranslateTransform.XProperty, 0, CurvaCss.Ease, (0.15, 3), (0.3, -1), (0.5, 0));
                Gesto(Giro(carro), RotateTransform.AngleProperty, 0, CurvaCss.Ease, (0.15, -6), (0.3, 0), (0.5, 0));
                break;
            }
            case "caixa":
            {
                Linha(Retangulo(4, 3, 16, 9, 2) + " M8,7 H16", null, novo);
                var gaveta = Parte();
                Linha(Retangulo(3, 13, 18, 7, 1.5) + " M10,16.5 H14", gaveta, novo);
                Gesto(Desloca(gaveta), TranslateTransform.YProperty, 0, new CurvaCss(0.3, 1.4, 0.5, 1), (0.35, 2.5), (0.7, 0));
                break;
            }
            case "trocas":
            {
                Linha("M5,8 H19 L17.8,21 H6.2 Z M9,8 A3,3 0 0 1 15,8", null, novo);
                var setas = Parte(12, 15);
                Linha("M9.5,14.5 A2.5,2.5 0 0 1 14.1,13.2 M14.5,15.5 A2.5,2.5 0 0 1 9.9,16.8 M14.3,11.8 V13.4 H12.7 M9.7,18.2 V16.6 H11.3", setas, novo);
                Gesto(Giro(setas), RotateTransform.AngleProperty, 0, new CurvaCss(0.4, 0, 0.2, 1), (0.7, 180));
                break;
            }
            case "orcamentos":
            {
                var prancheta = Parte(12, 11.9);
                Linha(Retangulo(5, 4, 14, 17, 2) + " M9,4 V2.8 H15 V4", prancheta, novo);
                Linha("M14,10 H11 A1.5,1.5 0 0 0 11,13 H13 A1.5,1.5 0 0 1 13,16 H10 M12,8.8 V17.2", prancheta, novo);
                Gesto(Giro(prancheta), RotateTransform.AngleProperty, 0, CurvaCss.Ease, (0.18, -12), (0.42, 8), (0.6, 0));
                break;
            }
            case "maisvendidos":
            {
                Linha("M3,13 V6 H10 L19,15 L13,21 Z " + Circulo(7, 9.5, 1.2), null, novo);
                var estrela = Parte(18, 5.5);
                Linha("M18,2.5 L19,4.5 L21.2,4.8 L19.6,6.3 L20,8.5 L18,7.5 L16,8.5 L16.4,6.3 L14.8,4.8 L17,4.5 Z", estrela, novo);
                Gesto(Escala(estrela), ScaleTransform.ScaleXProperty, 0, mola, (0.35, 1.35), (0.7, 1));
                Gesto(Escala(estrela), ScaleTransform.ScaleYProperty, 0, mola, (0.35, 1.35), (0.7, 1));
                Gesto(Giro(estrela), RotateTransform.AngleProperty, 0, mola, (0.35, 72), (0.7, 0));
                break;
            }
            case "desempenho":
            {
                Linha("M3.5,17 A8.5,8.5 0 1 1 20.5,17 M6,17 L6.01,17 M18,17 L18.01,17 M12,8.5 L12,8.51 " + Circulo(12, 17, 1.3), null, novo);
                var agulha = Parte(12, 17);
                Linha("M12,17 L16.5,12", agulha, novo);
                Gesto(Giro(agulha), RotateTransform.AngleProperty, 0, new CurvaCss(0.3, 1.3, 0.5, 1), (0.36, -70), (0.9, 0));
                break;
            }
            case "resumo":
            {
                Linha(Retangulo(2.5, 13, 8, 8, 1) + " " + Retangulo(4.5, 5, 8, 8, 1), null, novo);
                var barras = Parte(18, 21);
                Linha("M15,21 V17 M18,21 V14 M21,21 V11", barras, novo);
                Gesto(Escala(barras), ScaleTransform.ScaleYProperty, 0, new CurvaCss(0.2, 0.8, 0.2, 1), (0, 0.2), (0.6, 1));
                break;
            }
            case "estoqueloja":
            {
                Linha("M3,4 H21 M5,4 V21 M19,4 V21", null, novo);
                var cabide1 = Parte(9.5, 4);
                Linha("M9.5,4 V6.2 L6,9.5 H13 L9.5,6.2 M6.5,9.5 V15.5 H12.5 V9.5", cabide1, novo);
                var cabide2 = Parte(15, 4);
                Linha("M15,4 V6.2 L12.4,8.8 H17.6 L15,6.2", cabide2, novo);
                Gesto(Giro(cabide1), RotateTransform.AngleProperty, 0, CurvaCss.Ease, (0.2, 12), (0.48, -8), (0.8, 0));
                Gesto(Giro(cabide2), RotateTransform.AngleProperty, 0.1, CurvaCss.Ease, (0.2, 12), (0.48, -8), (0.8, 0));
                break;
            }
            case "estoquefabrica":
            {
                Linha(Retangulo(2.5, 17.5, 19, 3, 1) + " M6,17.5 V7 A2,2 0 0 1 8,5 H17.5 A2.5,2.5 0 0 1 20,7.5 V10 H13.5 " + Circulo(17.5, 7.5, 1), null, novo);
                var agulha = Parte();
                Linha("M15,10 V14.5 M13.3,14.5 H16.7", agulha, novo);
                Gesto(Desloca(agulha), TranslateTransform.YProperty, 0, CurvaCss.Linear,
                    (0.125, 2.5), (0.25, 0), (0.375, 2.5), (0.5, 0), (0.625, 2.5), (0.75, 0));
                break;
            }
            case "configuracoes":
            {
                // a engrenagem do protótipo (animacoes.html, ideia 8)
                var engrenagem = Parte();
                Linha(Circulo(12, 12, 3), engrenagem, menu);
                Linha(Engrenagem, engrenagem, menu);
                Estado(Giro(engrenagem), RotateTransform.AngleProperty, 90, 0.6);
                break;
            }
            case "clientes":
            {
                Linha(Circulo(9, 8, 3) + " M3,20 C3,16.7 5.7,14 9,14 C12.3,14 15,16.7 15,20", null, menu);
                var outra = Parte(18.25, 13.3);
                Linha(Circulo(17, 9, 2.4) + " M15.5,14.3 C18.5,14.5 21,16.6 21,20", outra, menu);
                Estado(Desloca(outra), TranslateTransform.XProperty, 3);
                Estado(Escala(outra), ScaleTransform.ScaleXProperty, 1.1);
                Estado(Escala(outra), ScaleTransform.ScaleYProperty, 1.1);
                break;
            }
            case "gestao":
            {
                // painel de números aprovado em 08/12/2026: as barras sobem e descem quando o mouse entra
                Linha(Retangulo(3, 4, 18, 12.5, 2.2) + " M9,20.5 H15 M12,16.5 V20.5", null, menu);
                foreach (var (x, topo, alvo) in new[] { (7.5, 11.5, 1.7), (12.0, 8.0, 0.6), (16.5, 10.0, 1.4) })
                {
                    var barra = Parte(x, 13.5);
                    Linha(FormattableString.Invariant($"M{x},13.5 V{topo}"), barra, menu);
                    Estado(Escala(barra), ScaleTransform.ScaleYProperty, alvo);
                }
                break;
            }
            case "vendacliente":
            {
                // pessoa com sacola (aprovada em 08/12/2026): a sacola balança e a pessoa acena com a cabeça
                var pessoa = Parte();
                Linha(Circulo(8, 7, 3) + " M2.5,20 C2.5,16.5 5,14 8,14 C9.2,14 10.3,14.4 11.2,15", pessoa, menu);
                var sacola = Parte(17, 12);
                Linha("M13,12 H21 L20.2,20.5 H13.8 Z M15,12 V10.8 A2,2 0 0 1 19,10.8 V12", sacola, menu);
                Estado(Desloca(pessoa), TranslateTransform.YProperty, -0.8);
                Estado(Giro(sacola), RotateTransform.AngleProperty, -14);
                break;
            }
            case "pedidos":
            {
                // pacote com relógio (aprovado em 13/12/2026): ao passar o mouse o ponteiro dá uma volta
                Linha("M3.5,8 L12,3.5 L20.5,8 V16 L12,20.5 L3.5,16 Z M3.5,8 L12,12.5 L20.5,8 M12,12.5 V20.5", null, menu);
                var disco = Linha(Circulo(18, 18, 4.2), null, menu);
                disco.SetResourceReference(Shape.FillProperty, "CorMenu");   // tapa as linhas do pacote atrás do relógio
                var ponteiro = Parte(18, 18);
                Linha("M18,16 V18 H19.6", ponteiro, menu);
                Gesto(Giro(ponteiro), RotateTransform.AngleProperty, 0, new CurvaCss(0.4, 0, 0.2, 1), (0.9, 360));
                break;
            }
            case "relatorios":
            {
                Linha("M3,21 H21", null, menu);
                foreach (var (x, topo, alvo) in new[] { (6.0, 12.0, 1.5), (12.0, 6.0, 0.6), (18.0, 9.0, 1.35) })
                {
                    var barra = Parte(x, 18);
                    Linha(FormattableString.Invariant($"M{x},18 V{topo}"), barra, menu);
                    Estado(Escala(barra), ScaleTransform.ScaleYProperty, alvo);
                }
                break;
            }
            case "estoque":
            {
                Linha("M5,10 H19 V20 H5 Z M10,14 H14", null, menu);
                var tampa = Parte(4, 10);
                Linha("M4,6 H20 V10 H4 Z", tampa, menu);
                Estado(Giro(tampa), RotateTransform.AngleProperty, -28);
                break;
            }
            case "nuvemsalva":
            {
                Linha(Nuvem, null, novo);
                var visto = Parte(12.1, 14.1);
                Linha("M9.8,14 L11.4,15.6 L14.4,12.6", visto, novo);
                // o ✓ entra girando e crescendo (também quando a nuvem acaba de salvar)
                Gesto(Escala(visto), ScaleTransform.ScaleXProperty, 0, mola, (0, 0.3), (0.6, 1));
                Gesto(Escala(visto), ScaleTransform.ScaleYProperty, 0, mola, (0, 0.3), (0.6, 1));
                Gesto(Giro(visto), RotateTransform.AngleProperty, 0, mola, (0, -90), (0.6, 0));
                break;
            }
            case "nuvemcortada":
            {
                Linha(Nuvem, null, novo).Opacity = 0.6;
                var corte = Parte(4, 4);
                var traco = Linha("M4,4 L20,20", corte, novo);
                traco.ClearValue(Shape.StrokeProperty);
                traco.Stroke = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
                // o corte some e volta uma vez ("brilho" do protótipo)
                Gesto(corte, OpacityProperty, 0, CurvaCss.Ease, (0.35, 0), (0.7, 1));
                Gesto(Escala(corte), ScaleTransform.ScaleXProperty, 0, CurvaCss.Ease, (0.35, 0.4), (0.7, 1));
                Gesto(Escala(corte), ScaleTransform.ScaleYProperty, 0, CurvaCss.Ease, (0.35, 0.4), (0.7, 1));
                // Sem conexão, pulsa sem parar (a 112%, 1 s por pulso), como no rodapé do protótipo (animacoes2.html).
                _tela.RenderTransformOrigin = new Point(0.5, 0.5);
                _tela.RenderTransform = new ScaleTransform(1, 1);
                _continuo = new Storyboard();
                foreach (var eixo in new[] { "ScaleX", "ScaleY" })
                {
                    var pulsa = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(1), RepeatBehavior = RepeatBehavior.Forever };
                    pulsa.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromPercent(0)));
                    pulsa.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, KeyTime.FromPercent(0.5), CurvaCss.Ease));
                    pulsa.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1), CurvaCss.Ease));
                    Storyboard.SetTarget(pulsa, _tela);
                    Storyboard.SetTargetProperty(pulsa, new PropertyPath("RenderTransform." + eixo));
                    _continuo.Children.Add(pulsa);
                }
                if (IsLoaded && GerenciadorDeDesempenho.AnimacoesAtivas) _continuo.Begin();
                break;
            }
            case "nuvemsincronizando":
            {
                Linha(Nuvem, null, novo);
                var setas = Parte(12, 14);
                Linha("M10,13.5 A2,2 0 0 1 13.4,12.5 M14,14.5 A2,2 0 0 1 10.6,15.5", setas, novo);
                // Gira o tempo todo enquanto sincroniza, uma volta a cada 1,2 s, como no protótipo (animacoes2.html).
                _continuo = new Storyboard();
                var gira = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.2)) { RepeatBehavior = RepeatBehavior.Forever }; // protótipo: 1,2 s por volta
                Storyboard.SetTarget(gira, setas);
                Storyboard.SetTargetProperty(gira, new PropertyPath("RenderTransform.Children[1].Angle"));
                _continuo.Children.Add(gira);
                if (IsLoaded && GerenciadorDeDesempenho.AnimacoesAtivas) _continuo.Begin();
                break;
            }
        }
    }

    private const string Engrenagem = "M19.4,15 a1.65,1.65 0 0 0 .33,1.82 l.06,.06 a2,2 0 0 1 -2.83,2.83 l-.06,-.06 a1.65,1.65 0 0 0 -1.82,-.33 a1.65,1.65 0 0 0 -1,1.51 V21 a2,2 0 0 1 -4,0 v-.09 A1.65,1.65 0 0 0 9,19.4 a1.65,1.65 0 0 0 -1.82,.33 l-.06,.06 a2,2 0 0 1 -2.83,-2.83 l.06,-.06 A1.65,1.65 0 0 0 4.68,15 a1.65,1.65 0 0 0 -1.51,-1 H3 a2,2 0 0 1 0,-4 h.09 A1.65,1.65 0 0 0 4.6,9 a1.65,1.65 0 0 0 -.33,-1.82 l-.06,-.06 a2,2 0 0 1 2.83,-2.83 l.06,.06 A1.65,1.65 0 0 0 9,4.68 a1.65,1.65 0 0 0 1,-1.51 V3 a2,2 0 0 1 4,0 v.09 a1.65,1.65 0 0 0 1,1.51 a1.65,1.65 0 0 0 1.82,-.33 l.06,-.06 a2,2 0 0 1 2.83,2.83 l-.06,.06 A1.65,1.65 0 0 0 19.4,9 a1.65,1.65 0 0 0 1.51,1 H21 a2,2 0 0 1 0,4 h-.09 a1.65,1.65 0 0 0 -1.51,1 Z";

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
        _gatilho.MouseLeave += AoSairMouse;
    }

    private void AoEntrarMouse(object sender, System.Windows.Input.MouseEventArgs e) => Tocar();

    private void AoSairMouse(object sender, System.Windows.Input.MouseEventArgs e) => Soltar();

    /// <summary>O mouse saiu: o que ficou levantado volta ao lugar.</summary>
    public void Soltar()
    {
        foreach (var e in _estados) e(false);
    }

    /// <summary>Faz o gesto do ícone uma vez (também usado nas demonstrações).</summary>
    public void Tocar()
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return;
        foreach (var g in _gestos) g();
        foreach (var e in _estados) e(true);
    }
}
