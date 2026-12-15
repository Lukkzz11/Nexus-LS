using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using NexusLS.BarTender.Aparencia;
using Path = System.Windows.Shapes.Path;

namespace NexusLS.BarTender.Views;

/// <summary>
/// Abertura animada do Nexus Etiquetas (modelo aprovado em 13/12/2026, ~4 s): uma impressora no alto imprime para baixo
/// uma tira de etiquetas, a câmera dá zoom na do meio, a logo se desenha nela e a etiqueta encolhe revelando o programa.
/// Fica por cima da janela enquanto o programa carrega por baixo. Clique ou tecla pula.
/// Modo leve ou animações do Windows desligadas: só a etiqueta com a logo, por um instante.
/// </summary>
public sealed class AberturaEtiquetas : Grid
{
    private const double Largura = 800, Altura = 450;
    private static readonly Point Origem = new(400, 311);
    private const double FimCompleta = 4.2, FimLeve = 1.2, DuracaoPulo = 0.2;

    public event Action? Concluida;

    private readonly bool _leve;
    private readonly double _fim;
    private readonly Stopwatch _relogio = new();
    private double? _puloEm;
    private bool _encerrada;

    private readonly Canvas _palco = new() { Width = Largura, Height = Altura, ClipToBounds = false };
    private readonly Rectangle _fundo = new();
    private readonly Canvas _fimGrupo = new() { Width = Largura, Height = Altura };
    private readonly Canvas _cena = new() { Width = Largura, Height = Altura };
    private readonly ScaleTransform _zoom = new(1, 1, Origem.X, Origem.Y);
    private readonly TranslateTransform _sobe = new();
    private readonly ScaleTransform _encolhe = new(1, 1, Origem.X, Origem.Y);
    private readonly Canvas _fita = new() { Width = Largura, Height = Altura };
    private readonly TranslateTransform _fitaY = new();
    private readonly Canvas _impressora = new() { Width = Largura, Height = Altura };
    private readonly TranslateTransform _impX = new(), _impY = new();
    private readonly ScaleTransform _impEscala = new(1, 1, 400, 120);
    private readonly Ellipse _led = new(), _halo = new();
    private readonly ScaleTransform _haloEscala = new(1, 1, 288, 76);
    private readonly UIElement _liner;
    private readonly List<UIElement> _vizinhos = new();
    private readonly List<UIElement> _contVizinhos = new();
    private readonly Canvas _contCentral = new() { Width = Largura, Height = Altura };
    private readonly List<(ScaleTransform escala, double atraso)> _barras = new();
    private readonly Canvas _logo = new() { Width = Largura, Height = Altura };
    private readonly List<(Path traco, double comprimento)> _tracos = new();
    private readonly TextBlock _nome = new();

    public AberturaEtiquetas()
    {
        _leve = DesempenhoEtiquetas.Leve || !SystemParameters.ClientAreaAnimation;
        _fim = _leve ? FimLeve : FimCompleta;
        Focusable = true;
        Cursor = Cursors.Hand;
        Background = Brushes.Transparent;

        _fundo.Fill = Pincel("#0D1526");
        Children.Add(_fundo);

        _liner = Retangulo(312, -120, 176, 620, "#33415C", 4);
        MontarCena();
        Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = _palco });

        MouseDown += (_, e) => { Pular(); e.Handled = true; };
        PreviewKeyDown += (_, e) => { Pular(); e.Handled = true; };
        Quadro(0);
    }

    // ==================== DESENHO ====================

    private static Color Cor(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    private static SolidColorBrush Pincel(string hex) { var p = new SolidColorBrush(Cor(hex)); p.Freeze(); return p; }

    private static Rectangle Retangulo(double x, double y, double w, double h, string cor, double raio = 0, string? borda = null, double espessura = 0)
    {
        var r = new Rectangle { Width = w, Height = h, RadiusX = raio, RadiusY = raio, Fill = Pincel(cor), IsHitTestVisible = false };
        if (borda is not null) { r.Stroke = Pincel(borda); r.StrokeThickness = espessura; }
        Canvas.SetLeft(r, x); Canvas.SetTop(r, y);
        return r;
    }

    private static LinearGradientBrush Degrade(string de, string ate) =>
        new(Cor(de), Cor(ate), new Point(0, 0), new Point(0, 1));

    private void MontarCena()
    {
        _palco.Children.Add(_fimGrupo);
        _fimGrupo.RenderTransform = _encolhe;
        _fimGrupo.Children.Add(_cena);
        _cena.RenderTransform = new TransformGroup { Children = { _zoom, _sobe } };

        // Tira de etiquetas: só aparece a partir da boca da impressora (nunca antes, nem atrás dela).
        var boca = new Canvas { Width = Largura, Height = Altura, Clip = new RectangleGeometry(new Rect(0, 174, Largura, 400)) };
        _cena.Children.Add(boca);
        _fita.RenderTransform = _fitaY;
        boca.Children.Add(_fita);
        _fita.Children.Add(_liner);

        // Três etiquetas: de cima para baixo, a de cima, a do meio (com a logo) e a de baixo. A de baixo imprime primeiro.
        EtiquetaDaTira(196, 1.55, vizinha: true);
        EtiquetaDaTira(276, 1.10, vizinha: false);
        EtiquetaDaTira(356, 0.70, vizinha: true);

        // Logo do Nexus Etiquetas, desenhada em cima da etiqueta do meio.
        _fita.Children.Add(_logo);
        var azul = Pincel("#0067B8");
        _tracos.Add(Traco("M386,284 H414 L424,294 V316 H386 Z", azul));
        _tracos.Add(Traco("M394,312 V292 L406,312 V292", azul));
        var ponto = new Ellipse { Width = 3.2, Height = 3.2, Fill = azul };
        Canvas.SetLeft(ponto, 418 - 1.6); Canvas.SetTop(ponto, 290 - 1.6);
        _logo.Children.Add(ponto);
        _nome.Text = "Nexus Etiquetas";
        _nome.FontFamily = new FontFamily("Segoe UI");
        _nome.FontWeight = FontWeights.Bold;
        _nome.FontSize = 9.5;
        _nome.Foreground = Pincel("#0D1526");
        _nome.Width = 150;
        _nome.TextAlignment = TextAlignment.Center;
        Canvas.SetLeft(_nome, 325); Canvas.SetTop(_nome, 322);
        _fita.Children.Add(_nome);

        MontarImpressora();
    }

    private (Path, double) Traco(string dados, Brush cor)
    {
        const double espessura = 3;
        var p = new Path
        {
            Data = Geometry.Parse(dados), Stroke = cor, StrokeThickness = espessura, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false,
        };
        var comprimento = 140 / espessura;   // em múltiplos da espessura (como o traço do modelo: 140)
        p.StrokeDashArray = new DoubleCollection { comprimento, comprimento };
        p.StrokeDashCap = PenLineCap.Flat;
        _logo.Children.Add(p);
        return (p, comprimento);
    }

    private void EtiquetaDaTira(double y, double inicioBarras, bool vizinha)
    {
        var folha = Retangulo(325, y, 150, 70, "#FFFFFF", 6);
        _fita.Children.Add(folha);
        if (vizinha) _vizinhos.Add(folha);
        var conteudo = vizinha ? new Canvas { Width = Largura, Height = Altura } : _contCentral;
        _fita.Children.Add(conteudo);
        if (vizinha) _contVizinhos.Add(conteudo);
        conteudo.Children.Add(Retangulo(338, y + 10, 54, 7, "#0D1526", 3));
        conteudo.Children.Add(Retangulo(338, y + 21, 34, 5, "#94A3B8", 2.5));
        conteudo.Children.Add(Retangulo(424, y + 8, 38, 14, "#0D1526", 3));
        int[][] barras =
        {
            new[] { 338, 3 }, new[] { 344, 2 }, new[] { 349, 4 }, new[] { 356, 2 }, new[] { 361, 3 }, new[] { 367, 5 }, new[] { 375, 2 }, new[] { 380, 3 },
            new[] { 386, 4 }, new[] { 393, 2 }, new[] { 398, 3 }, new[] { 404, 5 }, new[] { 412, 2 }, new[] { 417, 3 }, new[] { 423, 4 }, new[] { 430, 2 },
        };
        for (var i = 0; i < barras.Length; i++)
        {
            var b = Retangulo(barras[i][0], y + 34, barras[i][1], 26, "#0D1526");
            var escala = new ScaleTransform(1, 0);
            b.RenderTransformOrigin = new Point(0.5, 0);
            b.RenderTransform = escala;
            conteudo.Children.Add(b);
            _barras.Add((escala, inicioBarras + i * 0.04));
        }
    }

    private void MontarImpressora()
    {
        _cena.Children.Add(_impressora);
        _impressora.RenderTransform = new TransformGroup { Children = { _impEscala, _impX, _impY } };

        _impressora.Children.Add(new Ellipse { Width = 350, Height = 18, Fill = new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)), Margin = new Thickness(225, 181, 0, 0) });
        var corpo = new Rectangle { Width = 336, Height = 136, RadiusX = 22, RadiusY = 22, Fill = Degrade("#2A3650", "#1B2438"), Stroke = Pincel("#3E4C6E"), StrokeThickness = 2 };
        Canvas.SetLeft(corpo, 232); Canvas.SetTop(corpo, 48);
        _impressora.Children.Add(corpo);
        var tampa = new Path
        {
            Data = Geometry.Parse("M254,48 H546 A18,18 0 0 1 564,66 V92 H236 V66 A18,18 0 0 1 254,48 Z"),
            Fill = Degrade("#34425F", "#27324A"), Stroke = Pincel("#4A5A80"), StrokeThickness = 2,
        };
        _impressora.Children.Add(tampa);
        _impressora.Children.Add(Retangulo(262, 58, 276, 5, "#22FFFFFF", 2.5));

        _halo.Width = 20; _halo.Height = 20; _halo.Fill = Pincel("#4ADE80"); _halo.Opacity = 0; _halo.RenderTransform = _haloEscala;
        Canvas.SetLeft(_halo, 278); Canvas.SetTop(_halo, 66);
        _impressora.Children.Add(_halo);
        _led.Width = 10; _led.Height = 10; _led.Fill = Pincel("#3E4C6E");
        Canvas.SetLeft(_led, 283); Canvas.SetTop(_led, 71);
        _impressora.Children.Add(_led);
        var luz2 = new Ellipse { Width = 10, Height = 10, Fill = Pincel("#3E4C6E") };
        Canvas.SetLeft(luz2, 301); Canvas.SetTop(luz2, 71);
        _impressora.Children.Add(luz2);

        var marca = new TextBlock
        {
            Text = "NEXUS", FontFamily = new FontFamily("Segoe UI"), FontWeight = FontWeights.Bold, FontSize = 11,
            Foreground = Pincel("#93A0B8"), Width = 100, TextAlignment = TextAlignment.Right,
        };
        Canvas.SetLeft(marca, 412); Canvas.SetTop(marca, 66);
        _impressora.Children.Add(marca);
        _impressora.Children.Add(Retangulo(262, 108, 276, 22, "#8C0D1526", 8));
        _impressora.Children.Add(Retangulo(262, 136, 130, 5, "#14FFFFFF", 2.5));
        _impressora.Children.Add(Retangulo(250, 160, 300, 18, "#0A1020", 9, "#3E4C6E", 2));
        _impressora.Children.Add(Retangulo(258, 172, 284, 5, "#554C9BE8", 2.5));
    }

    // ==================== TEMPO ====================

    private static double Fase(double t, double inicio, double duracao) => Math.Clamp((t - inicio) / duracao, 0, 1);
    private static double SaidaCubica(double p) => 1 - Math.Pow(1 - p, 3);
    private static double EntradaSaida(double p) => p < 0.5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2;
    private static double Pop(double p) { const double s = 2.2; var q = p - 1; return 1 + (s + 1) * q * q * q + s * q * q; }   // "pop" leve que passa de 1 e volta

    /// <summary>Desenha o quadro do instante <paramref name="t"/> (segundos). Público para os quadros de conferência.</summary>
    public void Quadro(double t)
    {
        if (_leve)
        {
            QuadroLeve(t);
            return;
        }

        // 2,0 a 2,9 s: a câmera dá zoom nas etiquetas do meio.
        var z = EntradaSaida(Fase(t, 2.0, 0.9));
        var escala = 1 + 2.2 * z;
        _zoom.ScaleX = _zoom.ScaleY = escala;
        _sobe.Y = -86 * z;

        // 0 a 0,6 s: a impressora surge no alto; depois vibra enquanto imprime; some durante o zoom.
        var surge = Fase(t, 0, 0.6);
        var vibra = Fase(t, 0.6, 1.5);
        var sumir = 1 - Fase(t, 2.4, 0.5);
        _impressora.Opacity = Math.Clamp(surge * 1.6, 0, 1) * sumir;
        _impEscala.ScaleX = _impEscala.ScaleY = 0.85 + 0.15 * Pop(surge);
        _impY.Y = -26 * (1 - Pop(surge));
        _impX.X = vibra is > 0 and < 1 ? Math.Sin(vibra * 38) * 1.6 * (1 - vibra * 0.5) : 0;

        // Luzinha: apagada, âmbar piscando enquanto imprime, verde (com brilho) quando termina.
        var pisca = t is >= 0.65 and < 2.05 ? 0.35 + 0.65 * (0.5 + 0.5 * Math.Cos((t - 0.65) / 0.35 * Math.PI)) : 1;
        _led.Opacity = pisca;
        _led.Fill = Pincel(t < 0.65 ? "#3E4C6E" : t < 2.05 ? "#F5B73B" : "#4ADE80");
        var h = Fase(t, 2.05, 0.5);
        _halo.Opacity = h <= 0 ? 0 : h < 0.4 ? 0.55 * (h / 0.4) : 0.55 * (1 - (h - 0.4) / 0.6);
        _haloEscala.ScaleX = _haloEscala.ScaleY = 0.4 + 1.4 * h;

        // 0,65 a 2,05 s: a tira desce para fora da boca.
        _fitaY.Y = -290 * (1 - SaidaCubica(Fase(t, 0.65, 1.4)));
        _fita.Opacity = t >= 0.65 ? 1 : 0;   // a tira só existe a partir da hora em que a impressora começa

        // As barras se desenham de cima para baixo, uma depois da outra.
        foreach (var (e, atraso) in _barras) e.ScaleY = SaidaCubica(Fase(t, atraso, 0.4));

        // As vizinhas e o fundo da tira apagam enquanto o zoom chega.
        var apaga = 1 - Fase(t, 2.1, 0.5);
        _liner.Opacity = apaga;
        foreach (var v in _vizinhos) v.Opacity = apaga;
        foreach (var v in _contVizinhos) v.Opacity = apaga;

        // 2,9 s: o conteúdo da etiqueta do meio some e a logo se desenha, com o nome embaixo.
        _contCentral.Opacity = 1 - Fase(t, 2.9, 0.4);
        DesenharLogo(Fase(t, 2.9, 0.7), Fase(t, 2.9, 0.4), Fase(t, 3.3, 0.4));

        Final(t, 3.7);
    }

    private void QuadroLeve(double t)
    {
        _impressora.Visibility = Visibility.Collapsed;
        _liner.Visibility = Visibility.Collapsed;
        foreach (var v in _vizinhos) v.Visibility = Visibility.Collapsed;
        foreach (var v in _contVizinhos) v.Visibility = Visibility.Collapsed;
        _contCentral.Visibility = Visibility.Collapsed;
        _zoom.ScaleX = _zoom.ScaleY = 2.2;
        _sobe.Y = -86;
        _fitaY.Y = 0;
        DesenharLogo(1, 1, 1);
        Final(t, 0.9);
    }

    private void DesenharLogo(double traco, double logo, double nome)
    {
        _logo.Opacity = logo;
        foreach (var (p, comprimento) in _tracos) p.StrokeDashOffset = comprimento * (1 - SaidaCubica(traco));
        _nome.Opacity = nome;
    }

    /// <summary>"Pum, entrou": a etiqueta encolhe e some e o programa aparece por baixo.</summary>
    private void Final(double t, double inicio)
    {
        var p = Fase(t, inicio, 0.5);
        var fim = p * p * p;
        _encolhe.ScaleX = _encolhe.ScaleY = Math.Max(0.01, 1 - fim);
        _fimGrupo.Opacity = 1 - fim;
        _fundo.Opacity = 1 - EntradaSaida(p);
    }

    // ==================== CICLO ====================

    public void Iniciar()
    {
        Focus();
        Keyboard.Focus(this);
        CompositionTarget.Rendering += AoRenderizar;
    }

    private void AoRenderizar(object? sender, EventArgs e)
    {
        // O relógio só começa no primeiro quadro desenhado: o carregamento do programa não "come" a abertura.
        if (!_relogio.IsRunning) _relogio.Start();
        var t = _relogio.Elapsed.TotalSeconds;
        if (_puloEm is { } pulo)
        {
            Opacity = 1 - Fase(t, pulo, DuracaoPulo);
            if (t >= pulo + DuracaoPulo) Encerrar();
            return;
        }
        Quadro(t);
        if (t >= _fim) Encerrar();
    }

    private void Pular()
    {
        if (_puloEm is null && _relogio.IsRunning) _puloEm = _relogio.Elapsed.TotalSeconds;
    }

    private void Encerrar()
    {
        if (_encerrada) return;
        _encerrada = true;
        CompositionTarget.Rendering -= AoRenderizar;
        _relogio.Stop();
        Concluida?.Invoke();
    }
}
