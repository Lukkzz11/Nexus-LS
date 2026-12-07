using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace NexusLS.App.Views;

/// <summary>
/// Abertura animada do Nexus PDV (roteiro "Teste animaçao 2", aprovado na web em docs/estudo-visual/web/abertura-polvo-2.html).
/// Ato 1: a operação da loja se monta em isométrico (caixa, loja, celular, caminhão, notebook, entrega), cada peça com um
/// "pum", e as rotas se desenham entre elas. Ato 2: do mais longe para o mais perto, cada peça voa em arco para o centro,
/// onde um núcleo azul cresce e pulsa. Ato 3: pum (clarão + anel) e a logo do Nexus PDV aparece grande. Depois desbota.
/// O mesmo palco serve de "vitrine" viva no painel da janela de entrada (peças montadas, rotas com movimento).
/// Linha do tempo em segundos no método Quadro, igual ao protótipo web. Clique ou tecla pula.
/// </summary>
public sealed class AberturaPdv : Grid
{
    private const double LarguraPalco = 1280, AlturaPalco = 720;
    private static readonly Point Logo = new(640, 330);

    // Ritmo (segundos), o mesmo do protótipo
    private const double JuntaIni = 1.75, Passo = 0.17, Viagem = 0.52, Pum = 3.32, LogoFim = 3.75, SaidaIni = 4.35, Fim = 4.75;
    private const double LogoEscala = 1.45, DuracaoPulo = 0.25;
    private const double InicioVitrine = 1.9;

    public event Action? Concluida;

    private readonly Canvas _palco = new() { Width = LarguraPalco, Height = AlturaPalco, ClipToBounds = false };
    private readonly Stopwatch _relogio = new();
    private readonly bool _vitrine, _reduzido;
    private double? _puloEm;
    private bool _encerrada, _rodando;

    private readonly List<Estacao> _estacoes = new();
    private readonly List<Rota> _rotas = new();
    private Ellipse _nucleo = null!, _halo = null!, _flash = null!, _anel = null!;
    private Ator _logo = null!;

    /// <param name="vitrine">true = fundo vivo da janela de entrada (não junta, não termina).</param>
    public AberturaPdv(bool vitrine = false)
    {
        _vitrine = vitrine;
        _reduzido = !NexusLS.App.Aparencia.GerenciadorDeDesempenho.AnimacoesAtivas;
        Background = vitrine ? Brushes.Transparent : Cor("#F3F6FB");
        Children.Add(new Viewbox { Stretch = Stretch.Uniform, Margin = new Thickness(vitrine ? 0 : 24), Child = _palco });
        MontarCena();
        Quadro(vitrine ? 3.0 : 0);
        if (!vitrine)
        {
            Focusable = true;
            Cursor = Cursors.Hand;
            MouseDown += (_, e) => { Pular(); e.Handled = true; };
            PreviewKeyDown += (_, e) => { Pular(); e.Handled = true; };
        }
        Unloaded += (_, _) => Parar();
    }

    // ==================== QUANDO MOSTRAR ====================

    /// <summary>Toda vez que o balcão abre do zero. --sem-abertura pula (atalhos, testes).</summary>
    public static bool DeveMostrar(IEnumerable<string> args) =>
        !args.Any(a => a.Equals("--sem-abertura", StringComparison.OrdinalIgnoreCase));

    /// <summary>Mostra a abertura numa janela sem borda no centro da tela e espera ela acabar.</summary>
    public static void Mostrar()
    {
        var area = SystemParameters.WorkArea;
        var largura = Math.Min(1180, area.Width * 0.72);
        var abertura = new AberturaPdv();
        var janela = new Window
        {
            Title = "Nexus",
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = true,
            Width = largura + 40,
            Height = largura * 0.5625 + 40,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new Border
            {
                Margin = new Thickness(20),
                CornerRadius = new CornerRadius(14),
                Background = Cor("#F3F6FB"),
                Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Opacity = 0.22, Color = Color.FromRgb(13, 21, 38) },
                Child = new Border { CornerRadius = new CornerRadius(14), ClipToBounds = true, Child = abertura },
            },
        };
        try { janela.Icon = new BitmapImage(new Uri("pack://application:,,,/Assets/nexus.ico")); } catch { /* sem ícone, segue */ }
        abertura.Concluida += () => janela.Close();
        janela.ContentRendered += (_, _) => abertura.Iniciar();
        janela.ShowDialog();
    }

    // ==================== CICLO ====================

    public void Iniciar()
    {
        if (_rodando) return;
        _rodando = true;
        if (!_vitrine) { Focus(); Keyboard.Focus(this); }
        CompositionTarget.Rendering += AoRenderizar;
    }

    public void Parar()
    {
        if (!_rodando) return;
        _rodando = false;
        CompositionTarget.Rendering -= AoRenderizar;
        _relogio.Stop();
    }

    private void AoRenderizar(object? sender, EventArgs e)
    {
        // O relógio só começa no primeiro quadro desenhado: o carregamento não "come" a abertura.
        if (!_relogio.IsRunning) _relogio.Start();
        var t = _relogio.Elapsed.TotalSeconds;

        if (_vitrine)
        {
            Quadro(InicioVitrine + t);
            return;
        }
        if (_puloEm is { } pulo)
        {
            var p = Fase(t, pulo, DuracaoPulo);
            Opacity = 1 - p;
            if (p >= 1) Encerrar();
            return;
        }
        if (_reduzido)
        {
            // Animações do Windows desligadas: só a logo, parada, e um desbotar curto.
            Quadro(LogoFim + 0.2);
            Opacity = 1 - Fase(t, 0.9, 0.3);
            if (t >= 1.2) Encerrar();
            return;
        }
        Quadro(t);
        if (t >= Fim) Encerrar();
    }

    private void Pular()
    {
        if (_puloEm is null && _relogio.IsRunning) _puloEm = _relogio.Elapsed.TotalSeconds;
    }

    private void Encerrar()
    {
        if (_encerrada) return;
        _encerrada = true;
        Parar();
        Concluida?.Invoke();
    }

    /// <summary>Desenha quadros da abertura em PNG, sem abrir janela (para conferir a cena): --capturar-abertura [pasta].</summary>
    public static void SalvarQuadros(string pasta)
    {
        Directory.CreateDirectory(pasta);
        var abertura = new AberturaPdv();
        var tamanho = new Size(1280, 720);
        abertura.Measure(tamanho);
        abertura.Arrange(new Rect(tamanho));
        for (var t = 0.0; t <= Fim + 0.001; t += 0.25)
        {
            abertura.Quadro(t);
            abertura.UpdateLayout();
            Salvar(abertura, tamanho, System.IO.Path.Combine(pasta, $"abertura_{(int)(t * 1000):D4}.png"));
        }
    }

    internal static void Salvar(FrameworkElement e, Size tamanho, string arquivo)
    {
        var bmp = new RenderTargetBitmap((int)tamanho.Width, (int)tamanho.Height, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(e);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var saida = File.Create(arquivo);
        png.Save(saida);
    }

    // ==================== LINHA DO TEMPO ====================

    private void Quadro(double t)
    {
        var chegaram = 0;
        var ultimaChegada = -9.0;
        foreach (var e in _estacoes)
        {
            var k = Fase(t, e.Pop, 0.42);
            var s = k <= 0 ? 0 : EaseOutBack(k);
            double x = 0, y = 0, rot = 0, op = k > 0 ? 1 : 0;
            if (!_vitrine)
            {
                // antecipação: encolhe um pouquinho antes de sair
                if (t < e.Vai) s *= 1 - Math.Sin(Fase(t, e.Vai - 0.12, 0.12) * Math.PI / 2) * 0.06;
                if (t >= e.Vai)
                {
                    var g = EaseInOut(Fase(t, e.Vai, Viagem));
                    x = (Logo.X - e.X) * g;
                    y = (Logo.Y - e.Y) * g - Math.Sin(g * Math.PI) * 60;   // sobe um pouco no meio da viagem
                    s = Lerp(0.94, 0.08, g);
                    rot = g * (e.X < Logo.X ? 1 : -1) * 25;
                    if (g >= 1) { op = 0; chegaram++; ultimaChegada = Math.Max(ultimaChegada, e.Vai + Viagem); }
                }
            }
            e.Ator.Mover(x, y);
            e.Ator.Giro.Angle = rot;
            e.Ator.Tamanho(Math.Max(s, 0.0001));
            e.Ator.Opacidade(op);
            for (var j = 0; j < e.Selos.Count; j++)
            {
                var (selo, escala, desloc) = e.Selos[j];
                var ks = Fase(t, e.Pop + 0.22 + j * 0.1, 0.35);
                var ss = ks <= 0 ? 0.0001 : EaseOutBack(ks);
                escala.ScaleX = escala.ScaleY = ss;
                desloc.Y = Math.Sin((t + j) * 3) * 3;
                selo.Opacity = ks > 0 ? 1 : 0;
            }
        }

        // núcleo no centro: cresce a cada peça que chega, com um pulso
        var pulso = Math.Max(0, 1 - (t - ultimaChegada) / 0.18);
        var rn = chegaram > 0 ? 10 + chegaram * 4 + pulso * 6 : 0;
        var antesDoPum = !_vitrine && t < Pum && chegaram > 0;
        Circulo(_nucleo, Logo, antesDoPum ? rn : 0);
        _nucleo.Opacity = antesDoPum ? 0.9 : 0;
        Circulo(_halo, Logo, rn + (1 - pulso) * 26);
        _halo.Opacity = antesDoPum ? pulso * 0.6 : 0;

        // rotas: se desenham depois das duas pontas; recolhem quando uma das pontas sai
        foreach (var r in _rotas)
        {
            var des = EaseOut(Fase(t, r.Inicio, 0.45));
            var rec = _vitrine ? 0 : EaseInOut(Fase(t, Math.Min(r.A.Vai, r.B.Vai), 0.25));
            var f = des * (1 - rec);
            var unid = r.Comprimento / r.Linha.StrokeThickness;
            r.Linha.StrokeDashOffset = (1 - f) * unid;
            r.Linha.Opacity = f > 0 ? 1 : 0;
            var vivo = des >= 1 && rec <= 0;
            if (vivo)
            {
                var u = ((t - r.Inicio - 0.45) * 0.9) % 1;
                var p = r.Ponto(u);
                Canvas.SetLeft(r.Bolinha, p.X - 4.5);
                Canvas.SetTop(r.Bolinha, p.Y - 4.5);
            }
            r.Bolinha.Opacity = vivo ? 0.85 : 0;
        }

        if (_vitrine)
        {
            _logo.Opacidade(0);
            _flash.Opacity = _anel.Opacity = 0;
            return;
        }

        // pum: clarão + anel + logo grande
        var kf = Fase(t, Pum, 0.45);
        var noFlash = t >= Pum && kf < 1;
        Circulo(_flash, Logo, EaseOut(kf) * 340);
        _flash.Opacity = noFlash ? 1 - kf : 0;
        Circulo(_anel, Logo, 20 + EaseOut(kf) * 240);
        _anel.Opacity = noFlash ? 1 - kf : 0;
        var kl = Fase(t, Pum, LogoFim - Pum);
        _logo.Opacidade(kl > 0 ? 1 : 0);
        _logo.Tamanho(Math.Max(EaseOutBack(kl), 0.0001) * LogoEscala);

        // saída
        Opacity = 1 - EaseInOut(Fase(t, SaidaIni, Fim - SaidaIni));
    }

    // ==================== CENA ====================

    private static readonly string[] Plat = { "#F7FAFE", "#DDE9F8", "#C5D8F0" };
    private static readonly string[] Bld = { "#EAF2FC", "#D3E3F6", "#B7CEEC" };
    private static readonly string[] Azul = { "#4C8FE0", "#2667C7", "#1A52A6" };
    private static readonly string[] Cx = { "#BCD3F1", "#2C6FC6", "#1D5AAA" };
    private static readonly string[] Claro = { "#E3EEFB", "#BCD3F1", "#9DBEE8" };
    private const string Esc = "#0D1526", Pele = "#F0C2A0", Det = "#0067B8";

    private void MontarCena()
    {
        var caixa = NovaEstacao("caixa", 290, 330, 0.15, (c, e) =>
        {
            Plataforma(c, 150, 130);
            CaixaIso(c, -48, -35, 12, 10, 74, 92, Claro);
            Poligono(c, Cor("#FFFFFF"), (-38, -27, 42), (-38, 30, 42), (-38, 30, 96), (-38, -27, 96));
            Carrinho(c, P(-38, 1, 72), Det);
            CaixaIso(c, 0, -5, 12, 30, 30, 24, Cx); CaixaIso(c, 8, 28, 12, 24, 24, 20, Cx); CaixaIso(c, 6, -2, 36, 24, 24, 18, Cx);
            Selo(e, c, -70, -95, "ok"); Selo(e, c, -10, -150, "moeda");
        });
        var loja = NovaEstacao("loja", 600, 215, 0.35, (c, e) =>
        {
            Plataforma(c, 200, 160);
            CaixaIso(c, -75, -60, 12, 115, 82, 86, Bld);
            CaixaIso(c, -79, -64, 98, 123, 90, 7, Azul);
            Poligono(c, Cor("#C9DCF3"), (-58, 22, 12), (-20, 22, 12), (-20, 22, 60), (-58, 22, 60));
            for (var i = 1; i < 6; i++)
                Poligono(c, Cor("#A9C5EA"), (-58, 22, 12 + i * 8), (-20, 22, 12 + i * 8), (-20, 22, 13 + i * 8), (-58, 22, 13 + i * 8));
            Poligono(c, Cor("#DCEAFB"), (40, -48, 44), (40, -12, 44), (40, -12, 76), (40, -48, 76));
            for (var i = 0; i < 6; i++)
            {
                double x0 = -64 + i * 16, x1 = x0 + 16;
                Poligono(c, Cor(i % 2 == 1 ? "#FFFFFF" : "#2667C7"), (x0, 22, 88), (x1, 22, 88), (x1, 44, 66), (x0, 44, 66));
            }
            CaixaIso(c, 4, 34, 12, 24, 24, 20, Cx); CaixaIso(c, 32, 38, 12, 22, 22, 18, Cx);
            CaixaIso(c, 16, 40, 32, 20, 20, 16, Cx); CaixaIso(c, -70, 44, 12, 20, 20, 15, Cx);
            Selo(e, c, -120, -60, "moeda"); Selo(e, c, 90, -120, "carrinho");
        });
        var celular = NovaEstacao("celular", 640, 410, 0.55, (c, e) =>
        {
            Plataforma(c, 150, 124);
            CaixaIso(c, -34, -44, 12, 44, 12, 98, Claro);
            Poligono(c, Cor("#FFFFFF"), (-30, -32, 50), (6, -32, 50), (6, -32, 104), (-30, -32, 104));
            Carrinho(c, P(-12, -32, 80), Det);
            Pessoa(c, P(26, 12, 12), "#2667C7", celular: true);
            Selo(e, c, -60, -150, "estrelas");
        });
        var caminhao = NovaEstacao("caminhao", 960, 300, 0.75, (c, e) =>
        {
            Plataforma(c, 230, 150);
            CaixaIso(c, -62, -42, 12, 112, 72, 74, Cx);
            Poligono(c, Cor("#BCD3F1"), (-62, 30, 40), (50, 30, 40), (50, 30, 42), (-62, 30, 42));
            CaixaIso(c, 50, -42, 12, 44, 72, 52, new[] { "#9DBEE8", "#4C8FE0", "#2667C7" });
            Poligono(c, Cor("#E3EEFB"), (94, -32, 42), (94, 22, 42), (94, 22, 60), (94, -32, 60));
            foreach (var x in new[] { -35.0, 25, 75 })
            {
                var p = P(x, 30, 10);
                var roda = new Ellipse { Width = 20, Height = 24, Fill = Cor(Esc), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(-30) };
                Por(c, roda, p.X - 10, p.Y - 12);
            }
            Pessoa(c, P(-92, 12, 12), "#4C8FE0", bone: true, carrega: true);
            Selo(e, c, 70, -140, "ok");
        });
        var notebook = NovaEstacao("notebook", 420, 540, 0.95, (c, e) =>
        {
            Sombra(c, (-40, -28, 0), (60, -28, 0), (60, 42, 0), (-40, 42, 0));
            Poligono(c, Cor("#2667C7"), (-50, -35, 6), (50, -35, 6), (50, -62, 72), (-50, -62, 72));
            Poligono(c, Cor("#EAF2FC"), (-44, -37, 12), (44, -37, 12), (44, -60, 66), (-44, -60, 66));
            CaixaIso(c, -50, -35, 0, 100, 70, 6, Claro);
            for (var i = 0; i < 4; i++)
                Poligono(c, Cor("#CFE0F5"), (-40, -26 + i * 10, 6.5), (40, -26 + i * 10, 6.5), (40, -21 + i * 10, 6.5), (-40, -21 + i * 10, 6.5));
        });
        var entrega = NovaEstacao("entrega", 930, 520, 1.15, (c, e) =>
        {
            Plataforma(c, 180, 136);
            Pessoa(c, P(-34, 6, 12), "#2667C7", bone: true, carrega: true);
            Pessoa(c, P(18, 22, 12), "#4C8FE0", vira: true);
            Selo(e, c, 70, -120, "estrelas"); Selo(e, c, -90, -110, "coracao");
        });

        // rotas (atrás das peças)
        foreach (var (a, b) in new[] { (caixa, loja), (loja, celular), (loja, caminhao), (celular, caminhao), (celular, notebook), (caminhao, entrega), (celular, entrega) })
            _rotas.Add(new Rota(a, b, _palco));

        // peças: de trás para a frente
        foreach (var e in _estacoes.OrderBy(e => e.Y)) _palco.Children.Add(e.Ator.Raiz);

        // ordem de ir para o centro: quem está mais longe sai primeiro
        var i0 = 0;
        foreach (var e in _estacoes.OrderByDescending(e => (new Point(e.X, e.Y) - Logo).Length))
            e.Vai = JuntaIni + i0++ * Passo;

        _nucleo = new Ellipse { Fill = Cor(Det), Opacity = 0 };
        _halo = new Ellipse { Stroke = Cor(Det), StrokeThickness = 2, Opacity = 0 };
        var gradFlash = new RadialGradientBrush();
        gradFlash.GradientStops.Add(new GradientStop(Colors.White, 0));
        gradFlash.GradientStops.Add(new GradientStop(Color.FromArgb(191, 0xDC, 0xEB, 0xFA), 0.55));
        gradFlash.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
        _flash = new Ellipse { Fill = gradFlash, Opacity = 0 };
        _anel = new Ellipse { Stroke = Cor(Det), StrokeThickness = 3, Opacity = 0 };
        foreach (var el in new UIElement[] { _nucleo, _halo, _flash, _anel }) _palco.Children.Add(el);

        _logo = new Ator(Logo.X, Logo.Y);
        var imagem = new Image
        {
            Width = 200, Height = 200,
            Source = new BitmapImage(new Uri("pack://application:,,,/Assets/logo-pdv.png")),
            Effect = new DropShadowEffect { BlurRadius = 32, ShadowDepth = 14, Opacity = 0.28, Color = Color.FromRgb(13, 21, 38), Direction = 270 },
        };
        RenderOptions.SetBitmapScalingMode(imagem, BitmapScalingMode.HighQuality);
        _logo.Add(imagem, -100, -100);
        _logo.Opacidade(0);
        _palco.Children.Add(_logo.Raiz);
    }

    private Estacao NovaEstacao(string nome, double x, double y, double pop, Action<Canvas, Estacao> desenho)
    {
        var e = new Estacao(nome, x, y, pop);
        desenho(e.Ator.Raiz, e);
        _estacoes.Add(e);
        return e;
    }

    // ---- geometria isométrica ----
    private const double Co = 0.8660254, Se = 0.5;
    private static Point P(double x, double y, double z = 0) => new((x - y) * Co, (x + y) * Se - z);

    private static void Poligono(Canvas c, Brush cor, params (double x, double y, double z)[] pts)
    {
        var poly = new Polygon { Fill = cor };
        foreach (var (x, y, z) in pts) poly.Points.Add(P(x, y, z));
        c.Children.Add(poly);
    }

    private static void Sombra(Canvas c, params (double x, double y, double z)[] pts)
    {
        var poly = new Polygon { Fill = Cor(Esc), Opacity = 0.1, Effect = new BlurEffect { Radius = 12 } };
        foreach (var (x, y, z) in pts) poly.Points.Add(P(x, y, z));
        c.Children.Add(poly);
    }

    private static void CaixaIso(Canvas c, double x, double y, double z, double w, double d, double h, string[] cores)
    {
        Poligono(c, Cor(cores[1]), (x, y + d, z), (x + w, y + d, z), (x + w, y + d, z + h), (x, y + d, z + h));
        Poligono(c, Cor(cores[2]), (x + w, y, z), (x + w, y + d, z), (x + w, y + d, z + h), (x + w, y, z + h));
        Poligono(c, Cor(cores[0]), (x, y, z + h), (x + w, y, z + h), (x + w, y + d, z + h), (x, y + d, z + h));
    }

    private static void Plataforma(Canvas c, double w, double d, double h = 12)
    {
        Sombra(c, (-w / 2 + 14, -d / 2 + 14, 0), (w / 2 + 14, -d / 2 + 14, 0), (w / 2 + 14, d / 2 + 14, 0), (-w / 2 + 14, d / 2 + 14, 0));
        CaixaIso(c, -w / 2, -d / 2, 0, w, d, h, Plat);
    }

    private static void Pessoa(Canvas c, Point pe, string cor, bool bone = false, bool carrega = false, bool celular = false, bool vira = false)
    {
        var g = new Canvas { Width = 0, Height = 0 };
        if (vira) g.RenderTransform = new ScaleTransform(-1, 1);
        Por(c, g, pe.X, pe.Y);
        var roupa = Cor(cor);
        Por(g, new Ellipse { Width = 26, Height = 8, Fill = Cor(Esc), Opacity = 0.12 }, -13, -4);
        Por(g, new Rectangle { Width = 7, Height = 36, RadiusX = 3.5, RadiusY = 3.5, Fill = Cor("#1E2B45") }, -8, -36);
        Por(g, new Rectangle { Width = 7, Height = 36, RadiusX = 3.5, RadiusY = 3.5, Fill = Cor("#1E2B45") }, 1, -36);
        Por(g, new Rectangle { Width = 24, Height = 35, RadiusX = 10, RadiusY = 10, Fill = roupa }, -12, -67);
        Por(g, new Ellipse { Width = 18, Height = 18, Fill = Cor(Pele) }, -9, -86);
        if (bone) g.Children.Add(new Path { Fill = Cor(Esc), Data = Geometry.Parse("M-9.5,-78 A9.5,9.5 0 0 1 9.5,-78 H14.5 V-75 H-9.5 Z") });
        else
        {
            g.Children.Add(new Path { Fill = Cor(Esc), Data = Geometry.Parse("M-10,-77 A10,10 0 0 1 10,-77 V-75 H-10 Z") });
            Por(g, new Rectangle { Width = 7, Height = 24, RadiusX = 3.5, RadiusY = 3.5, Fill = Cor(Esc) }, 4, -80);
        }
        if (carrega)
        {
            Por(g, new Rectangle { Width = 24, Height = 20, RadiusX = 2, RadiusY = 2, Fill = Cor("#2C6FC6") }, 4, -62);
            Por(g, new Rectangle { Width = 24, Height = 5, Fill = Cor("#BCD3F1") }, 4, -62);
            Por(g, new Rectangle { Width = 16, Height = 6, RadiusX = 3, RadiusY = 3, Fill = roupa }, 2, -60);
        }
        else if (celular)
        {
            Por(g, new Rectangle { Width = 6, Height = 22, RadiusX = 3, RadiusY = 3, Fill = roupa, RenderTransform = new RotateTransform(-25, 3, 20) }, 6, -80);
            Por(g, new Rectangle { Width = 9, Height = 14, RadiusX = 2, RadiusY = 2, Fill = Cor(Esc) }, 11, -92);
        }
        else Por(g, new Rectangle { Width = 6, Height = 24, RadiusX = 3, RadiusY = 3, Fill = roupa }, -15, -62);
    }

    private static Canvas Carrinho(Canvas c, Point centro, string cor)
    {
        var g = new Canvas { Width = 0, Height = 0 };
        var traco = Cor(cor);
        g.Children.Add(new Path
        {
            Data = Geometry.Parse("M0,0 H3 L6,11 H16 L18,3 H4"), Stroke = traco, StrokeThickness = 2,
            StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        });
        Por(g, new Ellipse { Width = 3, Height = 3, Fill = traco }, 5.5, 13.5);
        Por(g, new Ellipse { Width = 3, Height = 3, Fill = traco }, 13.5, 13.5);
        Por(c, g, centro.X - 9, centro.Y - 8);
        return g;
    }

    private static void Selo(Estacao e, Canvas c, double x, double y, string tipo)
    {
        var escala = new ScaleTransform(0.0001, 0.0001);
        var desloc = new TranslateTransform();
        var tg = new TransformGroup();
        tg.Children.Add(escala);
        tg.Children.Add(desloc);
        var s = new Canvas { Width = 0, Height = 0, RenderTransform = tg, Opacity = 0 };
        var corpo = new Canvas { Width = 0, Height = 0, Effect = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 3, Direction = 270, Opacity = 0.16, Color = Color.FromRgb(13, 21, 38) } };
        s.Children.Add(corpo);
        if (tipo == "moeda")
        {
            Por(corpo, new Ellipse { Width = 30, Height = 30, Fill = Cor(Det) }, -15, -15);
            Por(corpo, new Ellipse { Width = 22, Height = 22, Stroke = Cor("#7FB2E6"), StrokeThickness = 2 }, -11, -11);
            Por(corpo, new TextBlock { Text = "$", FontSize = 14, FontWeight = FontWeights.Bold, Foreground = Brushes.White, Width = 20, TextAlignment = TextAlignment.Center }, -10, -10);
        }
        else
        {
            Por(corpo, new Rectangle { Width = 48, Height = 30, RadiusX = 8, RadiusY = 8, Fill = Brushes.White }, -24, -15);
            switch (tipo)
            {
                case "ok":
                    Por(corpo, new Ellipse { Width = 14, Height = 14, Fill = Cor("#16A34A") }, -17, -7);
                    corpo.Children.Add(new Path { Data = Geometry.Parse("M-13.5,0 L-11,2.5 L-6,-2.5"), Stroke = Brushes.White, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                    Por(corpo, new Rectangle { Width = 16, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = Cor("#9DBEE8") }, 1, -5);
                    Por(corpo, new Rectangle { Width = 11, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = Cor("#CFE0F5") }, 1, 2);
                    break;
                case "estrelas":
                    Por(corpo, new TextBlock { Text = "★★★★★", FontSize = 11, Foreground = Cor(Det), Width = 48, TextAlignment = TextAlignment.Center, FontFamily = new FontFamily("Segoe UI Symbol") }, -24, -8);
                    break;
                case "coracao":
                    corpo.Children.Add(new Path { Fill = Cor(Det), Data = Geometry.Parse("M0,7 C-12,-1 -9,-11 -3,-9 C-1,-8 0,-6 0,-5 C0,-6 1,-8 3,-9 C9,-11 12,-1 0,7 Z") });
                    break;
                case "carrinho":
                    Carrinho(corpo, new Point(0, 0), Det);
                    break;
            }
        }
        Por(c, s, x, y);
        e.Selos.Add((s, escala, desloc));
    }

    // ==================== AUXILIARES ====================

    private static void Circulo(Ellipse e, Point centro, double r)
    {
        r = Math.Max(0, r);
        e.Width = e.Height = r * 2;
        Canvas.SetLeft(e, centro.X - r);
        Canvas.SetTop(e, centro.Y - r);
    }

    private static double Fase(double t, double inicio, double duracao) => Math.Clamp((t - inicio) / duracao, 0, 1);
    private static double Lerp(double a, double b, double k) => a + (b - a) * k;
    private static double EaseOut(double p) => 1 - Math.Pow(1 - p, 3);
    private static double EaseInOut(double p) => p < 0.5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2;
    private static double EaseOutBack(double p)
    {
        const double c1 = 1.70158, c3 = c1 + 1;
        return 1 + c3 * Math.Pow(p - 1, 3) + c1 * Math.Pow(p - 1, 2);
    }

    private static readonly Dictionary<string, SolidColorBrush> Pinceis = new();
    private static SolidColorBrush Cor(string hex)
    {
        if (Pinceis.TryGetValue(hex, out var b)) return b;
        b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        Pinceis[hex] = b;
        return b;
    }

    private static void Por(Canvas c, UIElement e, double x, double y)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        c.Children.Add(e);
    }

    // ==================== TIPOS ====================

    /// <summary>Um elemento do palco com centro fixo (X, Y) e transformações em volta desse centro.</summary>
    private sealed class Ator
    {
        public readonly Canvas Raiz = new() { Width = 0, Height = 0 };
        public readonly ScaleTransform Escala = new();
        public readonly RotateTransform Giro = new();
        public readonly TranslateTransform Desloc = new();

        public Ator(double x, double y)
        {
            Canvas.SetLeft(Raiz, x);
            Canvas.SetTop(Raiz, y);
            var g = new TransformGroup();
            g.Children.Add(Escala);
            g.Children.Add(Giro);
            g.Children.Add(Desloc);
            Raiz.RenderTransform = g;
        }

        public void Add(UIElement e, double left, double top) => Por(Raiz, e, left, top);
        public void Mover(double x, double y) { Desloc.X = x; Desloc.Y = y; }
        public void Tamanho(double s) { Escala.ScaleX = s; Escala.ScaleY = s; }
        public void Opacidade(double o) => Raiz.Opacity = o;
    }

    private sealed class Estacao(string nome, double x, double y, double pop)
    {
        public string Nome { get; } = nome;
        public double X { get; } = x;
        public double Y { get; } = y;
        public double Pop { get; } = pop;
        public double Vai { get; set; } = double.MaxValue;
        public Ator Ator { get; } = new(x, y);
        public List<(Canvas selo, ScaleTransform escala, TranslateTransform desloc)> Selos { get; } = new();
    }

    /// <summary>Rota em "L" pelas direções da grade isométrica, com uma bolinha que anda por ela.</summary>
    private sealed class Rota
    {
        public Estacao A { get; }
        public Estacao B { get; }
        public Path Linha { get; }
        public Ellipse Bolinha { get; }
        public double Inicio { get; }
        public double Comprimento { get; }
        private readonly Point _a, _m, _b;
        private readonly double _l1;

        public Rota(Estacao a, Estacao b, Canvas palco)
        {
            A = a; B = b;
            Inicio = Math.Max(a.Pop, b.Pop) + 0.12;
            double dx = b.X - a.X, dy = b.Y - a.Y, k = (dx / Co + dy / Se) / 2;
            _a = new Point(a.X, a.Y);
            _m = new Point(a.X + k * Co, a.Y + k * Se);
            _b = new Point(b.X, b.Y);
            _l1 = (_m - _a).Length;
            Comprimento = _l1 + (_b - _m).Length;
            var geo = new PathGeometry(new[] { new PathFigure(_a, new PathSegment[] { new LineSegment(_m, true), new LineSegment(_b, true) }, false) });
            geo.Freeze();
            const double espessura = 2.5;
            var unid = Comprimento / espessura;
            Linha = new Path
            {
                Data = geo, Stroke = Cor("#B9CFEA"), StrokeThickness = espessura,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeDashArray = new DoubleCollection { unid, unid + 2 }, StrokeDashOffset = unid, Opacity = 0,
            };
            Bolinha = new Ellipse { Width = 9, Height = 9, Fill = Cor(Det), Opacity = 0 };
            palco.Children.Add(Linha);
            palco.Children.Add(Bolinha);
        }

        public Point Ponto(double u)
        {
            var d = Math.Clamp(u, 0, 1) * Comprimento;
            return d <= _l1 ? _a + (_m - _a) * (d / _l1) : _m + (_b - _m) * ((d - _l1) / (Comprimento - _l1));
        }
    }
}
