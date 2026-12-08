using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace NexusLS.App.Views;

/// <summary>
/// Cena da entrada da Gestão, em ciclo até entrar: um painel de faturamento se monta (barras, linha de tendência, valor contando), cartões de
/// relatórios, estoque, agenda e financeiro chegam em volta, depois some e recomeça.
/// Desenhada em código e movida por UMA função de tempo, <see cref="Quadro"/>, para dar para ver qualquer instante.
/// </summary>
public sealed class CenaGestao : Canvas
{
    public const double Largura = 600, Altura = 520;
    private const double Ciclo = 7.5, Parado = 4.2;
    private const double CentroX = 300, CentroY = 250;

    private static readonly Brush Teal = Cor("#0876A0"), Azul = Cor("#4F7BF7"), AzulMedio = Cor("#7F9CF9"), AzulClaro = Cor("#C9D8FB"),
        Tinta = Cor("#0D1526"), Branco = Brushes.White, Verde = Cor("#16A36B");

    private sealed class Peca
    {
        public Canvas Elemento = null!;
        public ScaleTransform Escala = null!;
        public RotateTransform Gira = null!;
        public TranslateTransform Move = null!;
        public double Cx, Cy, Entra, Dur = 0.5, Fase, Opac = 1, GiroPorSegundo;
    }

    private readonly List<Peca> _pecas = new();
    private readonly List<Rectangle> _barras = new();
    private readonly List<RotateTransform> _rosca = new();
    private readonly RectangleGeometry _recorteLinha = new(new Rect(0, 0, 0, 200));
    private readonly TextBlock _valor = new();
    private System.Windows.Threading.DispatcherTimer? _relogio;
    private DateTime _inicio;

    public CenaGestao()
    {
        Width = Largura;
        Height = Altura;
        ClipToBounds = true;
        Background = Brushes.Transparent;
        Montar();
        Quadro(0);
    }

    // ============================== desenho ==============================

    private static Brush Cor(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }

    private static Path Forma(Geometry g, Brush? preenche, Brush? contorno = null, double largura = 0)
    {
        var p = new Path { Data = g, Fill = preenche, Stroke = contorno, StrokeThickness = largura, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        return p;
    }

    private static Path Forma(string dados, Brush? preenche, Brush? contorno = null, double largura = 0) => Forma(Geometry.Parse(dados), preenche, contorno, largura);

    private static Rectangle Ret(double x, double y, double w, double h, Brush? preenche, double raio = 0)
    {
        var r = new Rectangle { Width = w, Height = h, Fill = preenche, RadiusX = raio, RadiusY = raio };
        SetLeft(r, x); SetTop(r, y);
        return r;
    }

    private static Ellipse Bola(double cx, double cy, double r, Brush? preenche, Brush? contorno = null, double largura = 0)
    {
        var e = new Ellipse { Width = r * 2, Height = r * 2, Fill = preenche, Stroke = contorno, StrokeThickness = largura };
        SetLeft(e, cx - r); SetTop(e, cy - r);
        return e;
    }

    private static Rectangle Cartao(double cx, double cy, double lado)
    {
        var r = Ret(cx - lado / 2, cy - lado / 2, lado, lado, Branco, 16);
        r.Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Direction = 270, Opacity = 0.16, Color = Color.FromRgb(8, 118, 158) };
        return r;
    }

    private Canvas NovaPeca(double cx, double cy, double entra, double fase = 0, double giro = 0, double opac = 1)
    {
        var c = new Canvas { Width = Largura, Height = Altura, IsHitTestVisible = false };
        var escala = new ScaleTransform(1, 1, cx, cy);
        var gira = new RotateTransform(0, cx, cy);
        var move = new TranslateTransform();
        c.RenderTransform = new TransformGroup { Children = { escala, gira, move } };
        _pecas.Add(new Peca { Elemento = c, Escala = escala, Gira = gira, Move = move, Cx = cx, Cy = cy, Entra = entra, Fase = fase, GiroPorSegundo = giro, Opac = opac });
        Children.Add(c);
        return c;
    }

    private static Geometry Engrenagem(double cx, double cy, double rFora, double rDentro, int dentes)
    {
        var g = new StreamGeometry { FillRule = FillRule.EvenOdd };
        using (var ctx = g.Open())
        {
            var passo = 2 * Math.PI / dentes;
            Point P(double ang, double r) => new(cx + r * Math.Cos(ang), cy + r * Math.Sin(ang));
            for (var i = 0; i < dentes; i++)
            {
                var a = i * passo;
                if (i == 0) ctx.BeginFigure(P(a - passo * 0.22, rDentro), true, true);
                ctx.LineTo(P(a - passo * 0.22, rDentro), true, false);
                ctx.LineTo(P(a - passo * 0.14, rFora), true, false);
                ctx.LineTo(P(a + passo * 0.14, rFora), true, false);
                ctx.LineTo(P(a + passo * 0.22, rDentro), true, false);
            }
        }
        g.Freeze();
        return g;
    }

    private void Montar()
    {
        // engrenagem grande, de fundo, girando devagar
        var eng = NovaPeca(CentroX, CentroY, 0.0, 0, 14, 0.55);
        eng.Children.Add(Forma(Engrenagem(CentroX, CentroY, 215, 190, 14), Cor("#DCEBF3")));
        eng.Children.Add(Bola(CentroX, CentroY, 165, Cor("#E4F4EB")));
        var eng2 = NovaPeca(470, 120, 0.2, 0, -45, 0.9);
        eng2.Children.Add(Forma(Engrenagem(470, 120, 34, 27, 8), AzulClaro));
        eng2.Children.Add(Bola(470, 120, 10, Cor("#E4F4EB")));

        // painel de faturamento
        var painel = NovaPeca(CentroX, 235, 0.1, 0.0);
        var fundo = Ret(185, 140, 230, 190, Branco, 18);
        fundo.Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 7, Direction = 270, Opacity = 0.2, Color = Color.FromRgb(8, 118, 158) };
        painel.Children.Add(fundo);
        painel.Children.Add(Ret(205, 158, 70, 8, AzulClaro, 4));
        _valor.FontFamily = new FontFamily("Segoe UI"); _valor.FontWeight = FontWeights.Bold; _valor.FontSize = 26; _valor.Foreground = Teal;
        SetLeft(_valor, 204); SetTop(_valor, 166);
        painel.Children.Add(_valor);
        painel.Children.Add(Forma("M205,306 L395,306", null, AzulClaro, 2));
        var alturas = new[] { 34.0, 54, 44, 72, 88 };
        for (var i = 0; i < alturas.Length; i++)
        {
            var b = Ret(210 + i * 36, 306 - alturas[i], 24, alturas[i], i == alturas.Length - 1 ? Teal : AzulClaro, 4);
            b.RenderTransform = new ScaleTransform(1, 0, 0, alturas[i]);
            _barras.Add(b);
            painel.Children.Add(b);
        }
        var pts = Enumerable.Range(0, alturas.Length).Select(i => new Point(222 + i * 36, 306 - alturas[i] - 16)).ToArray();
        var linha = new Canvas { Width = Largura, Height = Altura, Clip = _recorteLinha };
        linha.Children.Add(Forma("M" + string.Join(" L", pts.Select(p => FormattableString.Invariant($"{p.X},{p.Y}"))), null, Azul, 3));
        foreach (var p in pts) linha.Children.Add(Bola(p.X, p.Y, 5, Branco, Azul, 3));
        painel.Children.Add(linha);

        // cartões: relatórios, estoque, agenda, financeiro
        var rel = NovaPeca(120, 120, 1.7, 0.0);
        rel.Children.Add(Cartao(120, 120, 84));
        rel.Children.Add(Bola(120, 120, 22, AzulClaro));
        var giraRosca = new RotateTransform(0, 120, 120);
        _rosca.Add(giraRosca);
        var arco = Forma("M120,98 A22,22 0 0 1 142,120 L130,120 A10,10 0 0 0 120,110 Z", Teal);
        arco.RenderTransform = giraRosca;
        rel.Children.Add(arco);
        rel.Children.Add(Bola(120, 120, 10, Branco));

        var est = NovaPeca(480, 120, 1.9, 1.3);
        est.Children.Add(Cartao(480, 120, 84));
        est.Children.Add(Forma("M480,98 L504,110 L504,134 L480,146 L456,134 L456,110 Z", AzulClaro));
        est.Children.Add(Forma("M456,110 L480,122 L504,110 M480,122 L480,146", null, Teal, 3));

        var agenda = NovaPeca(120, 390, 2.1, 2.4);
        agenda.Children.Add(Cartao(120, 390, 84));
        agenda.Children.Add(Ret(98, 368, 44, 44, Branco, 6));
        agenda.Children.Add(Forma("M98,374 Q98,368 104,368 L136,368 Q142,368 142,374 L142,380 L98,380 Z", Teal));
        for (var l = 0; l < 2; l++)
            for (var c = 0; c < 3; c++)
                agenda.Children.Add(Ret(102 + c * 13, 386 + l * 13, 9, 9, l == 1 && c == 1 ? Teal : AzulClaro, 2));

        var fin = NovaPeca(480, 390, 2.3, 3.5);
        fin.Children.Add(Cartao(480, 390, 84));
        fin.Children.Add(Bola(480, 390, 25, Verde));
        var cifrao = new TextBlock { Text = "$", FontFamily = new FontFamily("Segoe UI"), FontWeight = FontWeights.Bold, FontSize = 32, Foreground = Branco, Width = 50, TextAlignment = TextAlignment.Center };
        SetLeft(cifrao, 455); SetTop(cifrao, 367);
        fin.Children.Add(cifrao);

        // pontinhos de brilho
        var br = NovaPeca(300, 100, 1.0, 0.7);
        br.Children.Add(Bola(300, 95, 4, AzulMedio));
        br.Children.Add(Bola(60, 255, 3.5, AzulMedio));
        br.Children.Add(Bola(545, 265, 4, AzulMedio));
    }

    // ============================== tempo ==============================

    private static double Lim(double v) => Math.Clamp(v, 0, 1);
    private static double Suave(double t) => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
    private static double Sai(double t) => 1 - Math.Pow(1 - t, 3);
    private static double Pulo(double t) { const double s = 1.9; t -= 1; return t * t * ((s + 1) * t + s) + 1; }
    private static readonly CultureInfo Pt = new("pt-BR");

    /// <summary>Põe a cena como ela está no instante <paramref name="t"/> (segundos desde o começo).</summary>
    public void Quadro(double t)
    {
        var tc = t % Ciclo;
        for (var i = 0; i < _barras.Count; i++)
            ((ScaleTransform)_barras[i].RenderTransform).ScaleY = Sai(Lim((tc - 0.7 - 0.14 * i) / 0.55));
        _recorteLinha.Rect = new Rect(200, 90, 200 * Suave(Lim((tc - 1.1) / 1.0)), 230);
        _valor.Text = "R$ " + (12480 * Sai(Lim((tc - 0.9) / 1.3))).ToString("N0", Pt);
        foreach (var r in _rosca) r.Angle = t * 90;

        var apaga = 1 - Lim((tc - (Ciclo - 0.6)) / 0.6); // no fim do ciclo some, para recomeçar
        foreach (var p in _pecas)
        {
            var e = Suave(Lim((tc - p.Entra) / p.Dur));
            var flutua = 4 * Math.Sin(t * 2.2 + p.Fase) * e;
            var esc = 0.88 + 0.12 * e;
            p.Escala.ScaleX = p.Escala.ScaleY = esc;
            p.Move.Y = 26 * (1 - e) + flutua;
            p.Gira.Angle = p.GiroPorSegundo * t;
            p.Elemento.Opacity = p.Opac * e * apaga;
        }
    }

    /// <summary>Toca a cena em ciclo, sem parar (até a janela fechar).</summary>
    public void Iniciar()
    {
        Parar();
        _inicio = DateTime.UtcNow;
        _relogio = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _relogio.Tick += (_, _) => Quadro((DateTime.UtcNow - _inicio).TotalSeconds);
        _relogio.Start();
    }

    public void Parar() { _relogio?.Stop(); _relogio = null; }

    /// <summary>Sem animação (modo leve): só a imagem montada, parada.</summary>
    public void MostrarEstatica() => Quadro(Parado);
}
