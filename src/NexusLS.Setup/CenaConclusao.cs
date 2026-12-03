using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace NexusLS.Setup;

/// <summary>
/// Cena da tela "Instalação concluída" (~1,8 s): os ícones dos apps instalados chegam voando de vários
/// lados e se encaixam numa fila, cada um ganha um ✓ verde ao pousar, e uma linha verde corre por baixo
/// ligando todos. Depois o título e o texto da tela aparecem (<see cref="TextosDaTela"/>).
/// Com as animações do Windows desligadas, mostra o quadro final direto.
/// </summary>
public sealed class CenaConclusao : Canvas
{
    private const double Largura = 480, Altura = 130, Icone = 60, Passo = 80, LinhaY = 104;
    private const double InicioIcones = 0.05, Escalonamento = 0.12, Voo = 0.55;

    /// <summary>Elementos da tela que entram depois da cena (título, texto, opção de abrir o Hub).</summary>
    public List<UIElement> TextosDaTela { get; } = new();

    private readonly List<Item> _itens = new();
    private readonly Line _trilho, _linha;
    private readonly Stopwatch _relogio = new();
    private double _fim;
    private bool _rodando;

    private sealed class Item
    {
        public required FrameworkElement Icone;
        public required ScaleTransform Escala;
        public required RotateTransform Giro;
        public required TranslateTransform Desloc;
        public required ScaleTransform EscalaSelo;
        public required Path Marca;
        public double Inicio, DeX, DeY, DeGiro;
    }

    public CenaConclusao(IReadOnlyList<FrameworkElement> icones)
    {
        Width = Largura;
        Height = Altura;
        ClipToBounds = false;

        var larguraFila = (icones.Count - 1) * Passo;
        var x0 = (Largura - larguraFila) / 2;

        _trilho = new Line { X1 = x0, X2 = x0 + larguraFila, Y1 = LinhaY, Y2 = LinhaY, Stroke = Pincel("#E2E8F0"), StrokeThickness = 4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        _linha = new Line { X1 = x0, X2 = x0, Y1 = LinhaY, Y2 = LinhaY, Stroke = Pincel("#16A34A"), StrokeThickness = 4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        if (icones.Count > 1) { Children.Add(_trilho); Children.Add(_linha); }

        // De onde cada ícone vem: alternando lados, de baixo e com um giro.
        double[] origensX = { -170, 150, -120, 190, -200, 130 };
        double[] origensY = { 90, 110, -70, 80, -60, 100 };
        double[] giros = { -28, 24, -18, 30, -22, 16 };

        for (var i = 0; i < icones.Count; i++)
        {
            var icone = icones[i];
            icone.Width = icone.Height = Icone;

            var escala = new ScaleTransform(1, 1);
            var giro = new RotateTransform();
            var desloc = new TranslateTransform();
            var grupo = new TransformGroup();
            grupo.Children.Add(escala);
            grupo.Children.Add(giro);
            grupo.Children.Add(desloc);

            var marca = new Path
            {
                Data = Geometry.Parse("M5.5,10.5 L8.8,13.6 L14.8,7"), Stroke = Brushes.White, StrokeThickness = 2.4,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                StrokeDashArray = new DoubleCollection { 6, 6 }, StrokeDashOffset = 6,
            };
            var escalaSelo = new ScaleTransform(0, 0);
            var selo = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = Pincel("#16A34A"),
                BorderBrush = Brushes.White, BorderThickness = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, -6, -6),
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = escalaSelo,
                Child = new Canvas { Width = 18, Height = 18, Margin = new Thickness(-1), Children = { marca } },
            };

            var caixa = new Grid { Width = Icone, Height = Icone, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = grupo };
            caixa.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = 0.18, Color = Color.FromRgb(15, 23, 42) };
            caixa.Children.Add(icone);
            caixa.Children.Add(selo);
            SetLeft(caixa, x0 + i * Passo - Icone / 2);
            SetTop(caixa, LinhaY - 22 - Icone);
            Children.Add(caixa);

            _itens.Add(new Item
            {
                Icone = caixa, Escala = escala, Giro = giro, Desloc = desloc, EscalaSelo = escalaSelo, Marca = marca,
                Inicio = InicioIcones + i * Escalonamento,
                DeX = origensX[i % origensX.Length], DeY = origensY[i % origensY.Length], DeGiro = giros[i % giros.Length],
            });
        }

        _fim = InicioIcones + (icones.Count - 1) * Escalonamento + Voo + 0.9;
        Quadro(0);
    }

    // ==================== CICLO ====================

    public void Iniciar()
    {
        if (!SystemParameters.ClientAreaAnimation) { Quadro(_fim); return; }
        if (_rodando) return;
        _rodando = true;
        _relogio.Restart();
        CompositionTarget.Rendering += AoRenderizar;
    }

    private void AoRenderizar(object? sender, EventArgs e)
    {
        var t = _relogio.Elapsed.TotalSeconds;
        Quadro(t);
        if (t >= _fim)
        {
            CompositionTarget.Rendering -= AoRenderizar;
            _rodando = false;
        }
    }

    private void Quadro(double t)
    {
        foreach (var item in _itens)
        {
            var p = Fase(t, item.Inicio, Voo);
            var b = EaseOutBack(p);
            var o = EaseOut(p);
            item.Desloc.X = item.DeX * (1 - o);
            item.Desloc.Y = item.DeY * (1 - b);
            item.Giro.Angle = item.DeGiro * (1 - o);
            var s = 0.45 + 0.55 * b;
            item.Escala.ScaleX = item.Escala.ScaleY = s;
            item.Icone.Opacity = Math.Min(1, p * 3);

            // Ao pousar: o ✓ estoura e se desenha.
            var ps = Fase(t, item.Inicio + Voo * 0.75, 0.3);
            item.EscalaSelo.ScaleX = item.EscalaSelo.ScaleY = EaseOutBack(ps);
            item.Marca.StrokeDashOffset = 6 * (1 - EaseOut(Fase(t, item.Inicio + Voo * 0.75 + 0.15, 0.25)));
        }

        // Linha verde liga todos depois que o último pousa.
        var ultimo = _itens.Count == 0 ? 0 : _itens[^1].Inicio + Voo * 0.7;
        var pl = EaseInOut(Fase(t, ultimo, 0.45));
        _linha.X2 = _trilho.X1 + (_trilho.X2 - _trilho.X1) * pl;
        _linha.Opacity = pl > 0 ? 1 : 0;
        _trilho.Opacity = EaseOut(Fase(t, 0, 0.4));

        // Título, texto e opção sobem e aparecem em seguida.
        for (var i = 0; i < TextosDaTela.Count; i++)
        {
            var pt = EaseOut(Fase(t, ultimo + 0.15 + 0.08 * i, 0.4));
            var el = TextosDaTela[i];
            el.Opacity = pt;
            if (el.RenderTransform is not TranslateTransform tt) el.RenderTransform = tt = new TranslateTransform();
            tt.Y = 12 * (1 - pt);
        }
    }

    // ==================== CONFERÊNCIA ====================

    /// <summary>Salva quadros da cena em PNG, sem abrir janela: --capturar-conclusao [pasta].</summary>
    public static void SalvarQuadros(string pasta, IReadOnlyList<FrameworkElement> icones)
    {
        Directory.CreateDirectory(pasta);
        var cena = new CenaConclusao(icones);
        var titulo = new TextBlock { Text = "Instalação Concluída com Sucesso!", FontSize = 21, FontWeight = FontWeights.ExtraBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) };
        cena.TextosDaTela.Add(titulo);
        var raiz = new StackPanel { Background = Brushes.White, Width = 560 };
        raiz.Children.Add(new Border { Height = 30 });
        raiz.Children.Add(new Viewbox { Stretch = Stretch.None, Child = cena });
        raiz.Children.Add(titulo);
        raiz.Children.Add(new Border { Height = 30 });
        var tamanho = new Size(560, 260);
        raiz.Measure(tamanho);
        raiz.Arrange(new Rect(tamanho));
        for (var t = 0.0; t <= cena._fim + 0.001; t += 0.12)
        {
            cena.Quadro(t);
            raiz.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)tamanho.Width, (int)tamanho.Height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(raiz);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using var arquivo = File.Create(System.IO.Path.Combine(pasta, $"conclusao_{(int)(t * 1000):D4}.png"));
            png.Save(arquivo);
        }
    }

    // ==================== AUXILIARES ====================

    /// <summary>Ícone com a imagem oficial do app (Assets).</summary>
    public static FrameworkElement IconeImagem(string arquivo)
    {
        var img = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/Assets/" + arquivo)), Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        return new Border { CornerRadius = new CornerRadius(14), ClipToBounds = true, Child = img };
    }

    /// <summary>Ícone desenhado: símbolo branco sobre o fundo do app.</summary>
    public static FrameworkElement IconeDesenhado(Brush fundo, Geometry simbolo) => new Border
    {
        CornerRadius = new CornerRadius(14), Background = fundo,
        Child = new Path { Data = simbolo, Fill = Brushes.White, Stretch = Stretch.Uniform, Margin = new Thickness(16) },
    };

    private static double Fase(double t, double inicio, double duracao) => Math.Clamp((t - inicio) / duracao, 0, 1);
    private static double EaseOut(double p) => 1 - Math.Pow(1 - p, 3);
    private static double EaseInOut(double p) => p < 0.5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2;
    private static double EaseOutBack(double p)
    {
        const double c1 = 1.70158, c3 = c1 + 1;
        return 1 + c3 * Math.Pow(p - 1, 3) + c1 * Math.Pow(p - 1, 2);
    }

    private static SolidColorBrush Pincel(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}
