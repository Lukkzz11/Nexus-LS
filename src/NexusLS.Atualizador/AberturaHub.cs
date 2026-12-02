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
using NexusLS.Core.Diagnostico;

namespace NexusLS.Atualizador;

/// <summary>
/// Abertura animada do Hub, mostrada na primeira vez que ele abre no dia. Conta em ~4 s que os apps da
/// empresa se juntam num lugar só: a tela acende, os cartões dos apps chegam em volta dela, são puxados
/// em espiral para o centro, sai um flash e nasce a logo do Nexus Hub, que desbota revelando o Hub.
/// Fica por cima da janela enquanto o Hub carrega por baixo. Clique ou tecla pula.
/// </summary>
public sealed class AberturaHub : Grid
{
    // Palco em coordenadas fixas (as da ilustração de referência); o Viewbox escala para a janela.
    private const double LarguraPalco = 1180, AlturaPalco = 1040;
    private static readonly Point Centro = new(580, 485);

    private const double FimDaCena = 4.05;
    private const double DuracaoPulo = 0.25;

    public event Action? Concluida;

    private readonly Canvas _palco = new() { Width = LarguraPalco, Height = AlturaPalco };
    private readonly Stopwatch _relogio = new();
    private readonly bool _reduzido;
    private double? _puloEm;
    private bool _encerrada;

    // Atores
    private Ator _circulo = null!, _tela = null!, _wifi = null!;
    private Border _telaAcesa = null!;
    private readonly List<Path> _arcosWifi = new();
    private Ellipse _pontoWifi = null!;
    private readonly List<(Ator ator, double sentido, double inicio)> _engrenagens = new();
    private readonly List<Cartao> _cartoes = new();
    private Canvas _tracos = null!;
    private Ellipse _flash = null!, _anel = null!;
    private Ator _logo = null!;
    private TextBlock _slogan = null!;
    private const string TextoSlogan = "Central de Aplicativos e Atualizações";

    // Micro-ações dos cartões
    private TranslateTransform _fatiaPizza = null!;
    private ScaleTransform _giroMoeda = null!;
    private ScaleTransform _meridiano = null!;
    private readonly List<ScaleTransform> _barras = new();
    private Polyline _linhaGrafico = null!;
    private double _comprimentoLinha;
    private RotateTransform _engCartao1 = null!, _engCartao2 = null!;
    private readonly List<ScaleTransform> _pessoas = new();

    public AberturaHub()
    {
        Background = Cor("#F3F6FB");
        Focusable = true;
        Cursor = Cursors.Hand;
        ToolTip = null;
        _reduzido = !SystemParameters.ClientAreaAnimation;

        Children.Add(new Viewbox
        {
            Stretch = Stretch.Uniform,
            Margin = new Thickness(40),
            Child = _palco,
        });

        MontarCena();
        Quadro(0);

        MouseDown += (_, e) => { Pular(); e.Handled = true; };
        PreviewKeyDown += (_, e) => { Pular(); e.Handled = true; };
    }

    // ==================== QUANDO MOSTRAR ====================

    private static string ArquivoUltimaAbertura => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NexusLS", "hub-abertura.txt");

    /// <summary>Primeira abertura do dia (ou forçada com --abertura). Já marca o dia como visto.</summary>
    public static bool DeveMostrarHoje(string[] args)
    {
        if (args.Any(a => a.Equals("--capturar-prints", StringComparison.OrdinalIgnoreCase))) return false;
        var forcar = args.Any(a => a.Equals("--abertura", StringComparison.OrdinalIgnoreCase));
        var hoje = DateTime.Today.ToString("yyyy-MM-dd");
        try
        {
            if (!forcar && File.Exists(ArquivoUltimaAbertura) && File.ReadAllText(ArquivoUltimaAbertura).Trim() == hoje)
                return false;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ArquivoUltimaAbertura)!);
            File.WriteAllText(ArquivoUltimaAbertura, hoje);
        }
        catch (Exception ex)
        {
            // Sem conseguir guardar a data, melhor não repetir a abertura a cada vez que o Hub abre.
            RegistroDeLog.Erro("Hub: falha ao registrar a abertura do dia.", ex);
            return forcar;
        }
        return true;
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
        // O relógio só começa no primeiro quadro desenhado: o carregamento do Hub não "come" a abertura.
        if (!_relogio.IsRunning) _relogio.Start();
        var t = _relogio.Elapsed.TotalSeconds;

        if (_puloEm is { } pulo)
        {
            var p = Fase(t, pulo, DuracaoPulo);
            Opacity = 1 - p;
            if (p >= 1) Encerrar();
            return;
        }

        if (_reduzido)
        {
            QuadroReduzido(t);
            return;
        }

        Quadro(t);
        if (t >= FimDaCena) Encerrar();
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

    /// <summary>
    /// Desenha quadros da abertura em PNG, sem abrir janela (para conferir a cena): --capturar-abertura [pasta].
    /// </summary>
    public static void SalvarQuadros(string pasta)
    {
        Directory.CreateDirectory(pasta);
        var abertura = new AberturaHub();
        var tamanho = new Size(1340, 740);
        abertura.Measure(tamanho);
        abertura.Arrange(new Rect(tamanho));
        for (var t = 0.0; t <= FimDaCena + 0.001; t += 0.15)
        {
            abertura.Quadro(t);
            abertura.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)tamanho.Width, (int)tamanho.Height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(abertura);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using var arquivo = File.Create(System.IO.Path.Combine(pasta, $"abertura_{(int)(t * 1000):D4}.png"));
            png.Save(arquivo);
        }
    }

    // ==================== LINHA DO TEMPO ====================

    private void QuadroReduzido(double t)
    {
        // Animações do Windows desligadas: só a logo, parada, e um desbotar curto.
        foreach (UIElement filho in _palco.Children) filho.Opacity = 0;
        _logo.Raiz.Opacity = 1;
        _logo.Escala.ScaleX = _logo.Escala.ScaleY = 1;
        _slogan.Text = TextoSlogan;
        _slogan.Opacity = 1;
        Opacity = 1 - Fase(t, 0.9, 0.3);
        if (t >= 1.2) Encerrar();
    }

    private void Quadro(double t)
    {
        // Ato 3 (convergência): tudo é puxado em espiral para o centro.
        var conv = EaseIn(Fase(t, 1.95, 0.7));
        var someConv = Fase(t, 2.4, 0.25);

        // ---- Ato 1: a tela acende ----
        var pc = EaseOut(Fase(t, 0, 0.5));
        _circulo.Opacidade(pc * (1 - EaseOut(Fase(t, 1.95, 0.6))));
        _circulo.Tamanho((0.92 + 0.08 * pc) * (1 - 0.3 * conv));

        var pt = EaseOut(Fase(t, 0.15, 0.6));
        _tela.Opacidade(pt * (1 - Fase(t, 2.25, 0.35)));
        _tela.Mover(0, 30 * (1 - pt));
        _tela.Tamanho(1 - 0.95 * conv);
        _telaAcesa.Opacity = EaseOut(Fase(t, 0.45, 0.35));

        _pontoWifi.Opacity = EaseOut(Fase(t, 0.5, 0.2));
        for (var i = 0; i < _arcosWifi.Count; i++)
        {
            var inicio = 0.6 + 0.1 * i;
            var acende = EaseOut(Fase(t, inicio, 0.2));
            // Depois de acender, o sinal pulsa de baixo para cima.
            var pulso = t > 1.0 ? 0.65 + 0.35 * (0.5 + 0.5 * Math.Cos((t - 1.0) * 5 - i * 0.9)) : 1;
            _arcosWifi[i].Opacity = acende * pulso;
        }
        Espiral(_wifi, conv);
        _wifi.Opacidade(1 - someConv);

        _tracos.Opacity = EaseOut(Fase(t, 0.5, 0.5)) * (1 - EaseOut(Fase(t, 1.95, 0.35)));
        foreach (UIElement traco in _tracos.Children)
            if (traco is Line l && l.RenderTransform is TranslateTransform tt)
                tt.X = 8 * Math.Sin(t * 2.2 + l.X1 * 0.01);

        // Engrenagens soltas: giram o tempo todo e aceleram quando são puxadas.
        foreach (var (ator, sentido, inicio) in _engrenagens)
        {
            var pe = Fase(t, inicio, 0.45);
            ator.Opacidade(Math.Min(1, pe * 2) * (1 - someConv));
            ator.Tamanho(EaseOutBack(pe) * (1 - 0.85 * conv));
            var tempo = Math.Max(0, t - inicio);
            var acel = Math.Max(0, t - 1.95);
            ator.Giro.Angle = sentido * (45 * tempo + 500 * acel * acel);
            Espiral(ator, conv);
        }

        // ---- Ato 2: os apps chegam, no sentido do relógio ----
        foreach (var c in _cartoes)
        {
            var pa = Fase(t, c.Inicio, 0.5);
            var chegou = EaseOut(pa);
            var escala = 0.4 + 0.6 * EaseOutBack(pa);
            var (ux, uy) = DirecaoDoCentro(c.Ator);
            var entrada = 50 * (1 - chegou);

            // Flutua de leve depois de assentar, cada um no seu tempo.
            var flutua = 5 * Math.Sin((t - c.Inicio) * 2.9 + c.Fase) * EaseOut(Fase(t, c.Inicio + 0.4, 0.3));

            var (sx, sy) = DeslocamentoEspiral(c.Ator, conv);
            c.Ator.Mover(ux * entrada + sx, uy * entrada + flutua * (1 - conv) + sy);
            c.Ator.Tamanho(escala * (1 - 0.85 * conv));
            c.Ator.Giro.Angle = 90 * conv;
            c.Ator.Opacidade(Math.Min(1, pa * 2.5) * (1 - someConv));
            c.Acao?.Invoke(t - c.Inicio);
        }

        // ---- Ato 4: flash e a marca ----
        var pf = Fase(t, 2.6, 0.55);
        _flash.Opacity = pf > 0 ? 0.95 * (1 - pf) : 0;
        _flash.RenderTransform = new ScaleTransform(0.2 + 6 * EaseOut(pf), 0.2 + 6 * EaseOut(pf));
        _anel.Opacity = pf > 0 ? 1 - pf : 0;
        _anel.RenderTransform = new ScaleTransform(0.2 + 9 * EaseOut(pf), 0.2 + 9 * EaseOut(pf));

        var pl = Fase(t, 2.62, 0.55);
        var saida = EaseIn(Fase(t, 3.6, 0.45));
        _logo.Opacidade(EaseOut(pl));
        _logo.Tamanho((0.86 + 0.14 * EaseOutBack(pl)) * (1 + 0.05 * saida));

        var ps = Fase(t, 2.95, 0.5);
        _slogan.Text = TextoSlogan[..(int)Math.Round(TextoSlogan.Length * ps)];
        _slogan.Opacity = ps > 0 ? 1 : 0;

        // Segura a logo ~0,4 s e desbota tudo, revelando o Hub por baixo.
        Opacity = 1 - saida;
    }

    // ==================== MONTAGEM DA CENA ====================

    private void MontarCena()
    {
        // Fundo: círculo claro
        _circulo = new Ator(590, 495, _palco);
        _circulo.Add(new Ellipse { Width = 960, Height = 960, Fill = Cor("#E6ECF5") }, -480, -480);

        // Engrenagem só de contorno, atrás de tudo
        AdicionarEngrenagem(967, 278, 10, 150, 125, 62, null, Cor("#1E2A78"), sentido: -1, inicio: 0.6);

        // Tela central
        _tela = new Ator(Centro.X, Centro.Y, _palco);
        var tela = new Grid { Width = 650, Height = 600 };
        tela.Children.Add(new Border { Background = Cor("#0B2540"), CornerRadius = new CornerRadius(6) });
        _telaAcesa = new Border { Background = Cor("#00AEEF"), CornerRadius = new CornerRadius(6) };
        tela.Children.Add(_telaAcesa);
        var barra = new Border
        {
            Height = 50, VerticalAlignment = VerticalAlignment.Top, Background = Cor("#0B6FA4"),
            CornerRadius = new CornerRadius(6, 6, 0, 0),
        };
        barra.Child = new Ellipse { Width = 12, Height = 12, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(152, 0, 0, 0) };
        tela.Children.Add(barra);
        _tela.Add(tela, -325, -300);

        // Engrenagens pretas e azuis
        AdicionarEngrenagem(205, 705, 9, 150, 118, 66, Cor("#111827"), null, sentido: 1, inicio: 0.7);
        AdicionarEngrenagem(220, 58, 8, 58, 44, 25, Cor("#0E8FD8"), null, sentido: 1, inicio: 0.62);
        AdicionarEngrenagem(130, 152, 8, 58, 44, 25, Cor("#0E8FD8"), null, sentido: -1, inicio: 0.68);

        // Traços de "dados passando"
        _tracos = new Canvas();
        foreach (var (x1, x2, y) in new[]
                 {
                     (360.0, 452.0, 78.0), (408.0, 485.0, 104.0), (113.0, 160.0, 343.0), (185.0, 232.0, 343.0),
                     (160.0, 240.0, 363.0), (940.0, 1012.0, 630.0), (968.0, 1000.0, 655.0), (1025.0, 1068.0, 655.0),
                     (672.0, 708.0, 919.0), (718.0, 818.0, 919.0), (712.0, 778.0, 944.0),
                 })
        {
            _tracos.Children.Add(new Line
            {
                X1 = x1, X2 = x2, Y1 = y, Y2 = y, Stroke = Cor("#0E90D2"), StrokeThickness = 3,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                RenderTransform = new TranslateTransform(),
            });
        }
        _palco.Children.Add(_tracos);

        // Wi-Fi
        _wifi = new Ator(578, 105, _palco);
        _pontoWifi = new Ellipse { Width = 26, Height = 26, Fill = Cor("#0E8FD8") };
        _wifi.Add(_pontoWifi, -13, -13);
        foreach (var raio in new[] { 34.0, 60.0, 86.0 })
        {
            var arco = new Path
            {
                Data = Arco(0, 0, raio, -140, -40),
                Stroke = Cor("#0E8FD8"), StrokeThickness = 9,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            };
            _arcosWifi.Add(arco);
            _wifi.Root(arco);
        }

        // Cartões dos apps, na ordem em que chegam (sentido do relógio a partir do alto à esquerda).
        // A ordem no palco segue a ilustração: o gráfico fica atrás do carrinho.
        var ordem = new List<(Cartao c, int chegada)>
        {
            (CartaoGrafico(), 6),
            (CartaoCodigo(), 7),
            (CartaoMoedas(), 0),
            (CartaoPizza(), 1),
            (CartaoGlobo(), 2),
            (CartaoEngrenagens(), 3),
            (CartaoPessoas(), 4),
            (CartaoCarrinho(), 5),
        };
        foreach (var (c, chegada) in ordem)
        {
            c.Inicio = 0.85 + 0.09 * chegada;
            c.Fase = chegada * 0.8;
            _cartoes.Add(c);
        }

        // Engrenagem preta pequena, por cima do cartão das pessoas
        AdicionarEngrenagem(943, 910, 9, 72, 56, 30, Cor("#111827"), null, sentido: -1, inicio: 1.3);

        // Flash e anel
        _flash = new Ellipse { Width = 120, Height = 120, Fill = new RadialGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255)), Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5) };
        Canvas.SetLeft(_flash, Centro.X - 60); Canvas.SetTop(_flash, Centro.Y - 60);
        _palco.Children.Add(_flash);
        _anel = new Ellipse { Width = 80, Height = 80, Stroke = Cor("#3B82F6"), StrokeThickness = 3, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5) };
        Canvas.SetLeft(_anel, Centro.X - 40); Canvas.SetTop(_anel, Centro.Y - 40);
        _palco.Children.Add(_anel);

        // Logo e slogan
        _logo = new Ator(Centro.X, Centro.Y - 30, _palco);
        var imagem = new Image
        {
            Width = 320, Height = 320,
            Source = new BitmapImage(new Uri("pack://application:,,,/Assets/app-hub.png")),
            Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 10, Opacity = 0.28, Color = Color.FromRgb(15, 23, 42) },
        };
        RenderOptions.SetBitmapScalingMode(imagem, BitmapScalingMode.HighQuality);
        _logo.Add(imagem, -160, -160);

        _slogan = new TextBlock
        {
            Width = 900, TextAlignment = TextAlignment.Center, FontSize = 34, FontWeight = FontWeights.SemiBold,
            FontFamily = new FontFamily("Segoe UI"), Foreground = Cor("#334155"), Opacity = 0,
        };
        Canvas.SetLeft(_slogan, Centro.X - 450);
        Canvas.SetTop(_slogan, Centro.Y + 160);
        _palco.Children.Add(_slogan);
    }

    private void AdicionarEngrenagem(double x, double y, int dentes, double rExt, double rInt, double rFuro,
        Brush? preenchimento, Brush? contorno, double sentido, double inicio)
    {
        var ator = new Ator(x, y, _palco);
        ator.Root(new Path
        {
            Data = Engrenagem(dentes, rExt, rInt, rFuro),
            Fill = preenchimento, Stroke = contorno, StrokeThickness = contorno is null ? 0 : 1.3,
        });
        _engrenagens.Add((ator, sentido, inicio));
    }

    // ---------- Cartões ----------

    private Cartao NovoCartao(double cx, double cy, double largura, double altura, string cor, out Canvas desenho)
    {
        var ator = new Ator(cx, cy, _palco);
        // Sombra deslocada para o lado da tela, como na ilustração
        var (ux, uy) = (Centro.X - cx, Centro.Y - cy);
        var n = Math.Sqrt(ux * ux + uy * uy);
        var sombra = new Border { Width = largura, Height = altura, CornerRadius = new CornerRadius(24), Background = Cor("#DDE3EC") };
        ator.Add(sombra, -largura / 2 + 20 * ux / n, -altura / 2 + 20 * uy / n);

        desenho = new Canvas { Width = largura, Height = altura };
        var corpo = new Border { Width = largura, Height = altura, CornerRadius = new CornerRadius(24), Background = Cor(cor), Child = desenho };
        ator.Add(corpo, -largura / 2, -altura / 2);
        return new Cartao(ator);
    }

    private Cartao CartaoMoedas()
    {
        var c = NovoCartao(265, 198, 210, 200, "#0A4D68", out var d);
        for (var k = 0; k < 4; k++)
        {
            var camada = new Rectangle { Width = 98, Height = 24, RadiusX = 49, RadiusY = 9, Fill = Cor("#FCC24C"), Stroke = Brushes.White, StrokeThickness = 3 };
            Por(d, camada, 24, 152 - 21 * k);
        }
        var moeda = new Grid { Width = 96, Height = 96, RenderTransformOrigin = new Point(0.5, 0.5) };
        _giroMoeda = new ScaleTransform();
        moeda.RenderTransform = _giroMoeda;
        moeda.Children.Add(new Ellipse { Fill = Cor("#FCC24C"), Stroke = Cor("#F4B63A"), StrokeThickness = 2 });
        moeda.Children.Add(new Ellipse { Margin = new Thickness(11), Stroke = Brushes.White, StrokeThickness = 4 });
        moeda.Children.Add(new TextBlock
        {
            Text = "$", FontSize = 50, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -6, 0, 0),
        });
        Por(d, moeda, 92, 18);
        c.Acao = dt =>
        {
            var q = Fase(dt, 0.3, 0.7);
            _giroMoeda.ScaleX = q is > 0 and < 1 ? Math.Abs(Math.Cos(Math.PI * 2 * q)) : 1;
        };
        return c;
    }

    private Cartao CartaoPizza()
    {
        var c = NovoCartao(676, 241, 212, 202, "#2563EB", out var d);
        Por(d, new Path { Data = Setor(106, 104, 68, 6, 280), Fill = Cor("#A99CFF") }, 0, 0);
        var fatia = new Path { Data = Setor(106, 104, 66, -72, 0), Fill = Cor("#FCC24C") };
        _fatiaPizza = new TranslateTransform(8, -6);
        fatia.RenderTransform = _fatiaPizza;
        Por(d, fatia, 0, 0);
        var (mx, my) = (Math.Cos(-36 * Math.PI / 180), Math.Sin(-36 * Math.PI / 180));
        c.Acao = dt =>
        {
            var q = Fase(dt, 0.35, 0.6);
            var destaque = 10 + 16 * Math.Sin(Math.PI * q);
            _fatiaPizza.X = mx * destaque;
            _fatiaPizza.Y = my * destaque;
        };
        return c;
    }

    private Cartao CartaoGlobo()
    {
        var c = NovoCartao(845, 137, 240, 230, "#0A4D68", out var d);
        var branco = Brushes.White;
        const double cx = 120, cy = 115, r = 78;
        Por(d, new Ellipse { Width = 2 * r, Height = 2 * r, Stroke = branco, StrokeThickness = 6 }, cx - r, cy - r);
        var meridiano = new Ellipse { Width = 84, Height = 2 * r, Stroke = branco, StrokeThickness = 5, RenderTransformOrigin = new Point(0.5, 0.5) };
        _meridiano = new ScaleTransform();
        meridiano.RenderTransform = _meridiano;
        Por(d, meridiano, cx - 42, cy - r);
        d.Children.Add(new Line { X1 = cx, X2 = cx, Y1 = cy - r, Y2 = cy + r, Stroke = branco, StrokeThickness = 5 });
        foreach (var dy in new[] { -45.0, 0.0, 45.0 })
        {
            var meia = Math.Sqrt(r * r - dy * dy);
            d.Children.Add(new Line { X1 = cx - meia, X2 = cx + meia, Y1 = cy + dy, Y2 = cy + dy, Stroke = branco, StrokeThickness = 5 });
        }
        c.Acao = dt => _meridiano.ScaleX = dt > 0 ? Math.Cos(dt * 2.4) : 1;
        return c;
    }

    private Cartao CartaoEngrenagens()
    {
        var c = NovoCartao(989, 473, 242, 230, "#2563EB", out var d);
        var g1 = new Path { Data = Engrenagem(8, 48, 37, 17), Fill = Brushes.White };
        _engCartao1 = new RotateTransform();
        g1.RenderTransform = _engCartao1;
        Por(d, g1, 88, 88);
        var g2 = new Path { Data = Engrenagem(8, 37, 28, 13), Fill = Brushes.White };
        _engCartao2 = new RotateTransform();
        g2.RenderTransform = _engCartao2;
        Por(d, g2, 160, 152);
        c.Acao = dt =>
        {
            var a = Math.Max(0, dt) * 70;
            _engCartao1.Angle = a;
            _engCartao2.Angle = -a * 48 / 37 + 12;
        };
        return c;
    }

    private Cartao CartaoPessoas()
    {
        var c = NovoCartao(845, 776, 240, 230, "#0B6C99", out var d);
        var cor = Cor("#EEF2F7");
        foreach (var (x, y) in new[] { (52.0, 0.0), (188.0, 0.0), (120.0, -12.0) })
        {
            var pessoa = new Canvas { Width = 70, Height = 110, RenderTransformOrigin = new Point(0.5, 1) };
            pessoa.Children.Add(new Ellipse { Width = 44, Height = 44, Fill = cor, Stroke = Cor("#0B6C99"), StrokeThickness = 4 });
            Canvas.SetLeft(pessoa.Children[0], 13);
            var corpo = new Border { Width = 70, Height = 48, Background = cor, CornerRadius = new CornerRadius(32, 32, 0, 0) };
            Canvas.SetTop(corpo, 46);
            pessoa.Children.Add(corpo);
            var escala = new ScaleTransform();
            pessoa.RenderTransform = escala;
            _pessoas.Add(escala);
            Por(d, pessoa, x - 35, 62 + y);
        }
        c.Acao = dt =>
        {
            for (var k = 0; k < _pessoas.Count; k++)
            {
                var s = 0.5 + 0.5 * EaseOutBack(Fase(dt, 0.15 + 0.08 * k, 0.35));
                _pessoas[k].ScaleX = _pessoas[k].ScaleY = s;
            }
        };
        return c;
    }

    private Cartao CartaoCarrinho()
    {
        var c = NovoCartao(501, 882, 222, 212, "#2563EB", out var d);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(36, 56), false, false);
            ctx.LineTo(new Point(58, 54), true, true);
            ctx.LineTo(new Point(84, 138), true, true);
            ctx.LineTo(new Point(170, 138), true, true);
            ctx.BeginFigure(new Point(60, 60), false, true);
            ctx.LineTo(new Point(178, 74), true, true);
            ctx.LineTo(new Point(172, 138), true, true);
            ctx.BeginFigure(new Point(70, 98), false, false);
            ctx.LineTo(new Point(175, 104), true, true);
            foreach (var x in new[] { 100.0, 128.0, 152.0 })
            {
                ctx.BeginFigure(new Point(x, 64), false, false);
                ctx.LineTo(new Point(x - 4, 138), true, true);
            }
            ctx.BeginFigure(new Point(84, 138), false, false);
            ctx.LineTo(new Point(72, 160), true, true);
            ctx.LineTo(new Point(176, 160), true, true);
        }
        var carrinho = new Canvas { Width = 222, Height = 212, RenderTransformOrigin = new Point(0.45, 0.8) };
        carrinho.Children.Add(new Path { Data = g, Stroke = Brushes.White, StrokeThickness = 7, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        foreach (var x in new[] { 84.0, 158.0 })
        {
            var roda = new Ellipse { Width = 20, Height = 20, Fill = Brushes.White };
            Canvas.SetLeft(roda, x - 10); Canvas.SetTop(roda, 172);
            carrinho.Children.Add(roda);
        }
        var balanco = new RotateTransform();
        carrinho.RenderTransform = balanco;
        d.Children.Add(carrinho);
        c.Acao = dt =>
        {
            var q = Fase(dt, 0.3, 0.8);
            balanco.Angle = -7 * Math.Sin(q * Math.PI * 3) * (1 - q);
        };
        return c;
    }

    private Cartao CartaoGrafico()
    {
        var c = NovoCartao(318, 813, 240, 230, "#0A4D68", out var d);
        var branco = Brushes.White;
        d.Children.Add(new Polyline { Points = new PointCollection { new(46, 36), new(46, 186), new(208, 186) }, Stroke = branco, StrokeThickness = 3 });
        var alturas = new[] { 40.0, 58, 38, 82, 104 };
        for (var j = 0; j < alturas.Length; j++)
        {
            var barra = new Rectangle { Width = 17, Height = alturas[j], Fill = branco, RenderTransformOrigin = new Point(0.5, 1) };
            var escala = new ScaleTransform(1, 0);
            barra.RenderTransform = escala;
            _barras.Add(escala);
            Por(d, barra, 64 + 27 * j, 174 - alturas[j]);
        }
        var pontos = new PointCollection { new(66, 102), new(96, 76), new(122, 96), new(168, 44), new(196, 66) };
        _comprimentoLinha = 0;
        for (var k = 1; k < pontos.Count; k++) _comprimentoLinha += (pontos[k] - pontos[k - 1]).Length;
        const double espessura = 3;
        _linhaGrafico = new Polyline
        {
            Points = pontos, Stroke = branco, StrokeThickness = espessura, StrokeLineJoin = PenLineJoin.Round,
            StrokeDashArray = new DoubleCollection { _comprimentoLinha / espessura, _comprimentoLinha / espessura },
            StrokeDashOffset = _comprimentoLinha / espessura,
        };
        d.Children.Add(_linhaGrafico);
        c.Acao = dt =>
        {
            for (var j = 0; j < _barras.Count; j++)
                _barras[j].ScaleY = EaseOutBack(Fase(dt, 0.2 + 0.06 * j, 0.35));
            _linhaGrafico.StrokeDashOffset = _comprimentoLinha / espessura * (1 - EaseOut(Fase(dt, 0.45, 0.45)));
        };
        return c;
    }

    private Cartao CartaoCodigo()
    {
        var c = NovoCartao(159, 519, 222, 214, "#2563EB", out var d);
        Por(d, new Rectangle { Width = 88, Height = 15, Fill = Brushes.White }, 22, 18);
        for (var k = 0; k < 3; k++)
            Por(d, new Rectangle { Width = 12, Height = 15, Fill = Cor("#FCC24C") }, 146 + 18 * k, 18);
        var codigo = new TextBlock
        {
            Text = "</>", FontSize = 84, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
            Width = 222, TextAlignment = TextAlignment.Center,
        };
        Por(d, codigo, 0, 64);
        var cursor = new Rectangle { Width = 5, Height = 62, Fill = Cor("#FCC24C") };
        Por(d, cursor, 186, 80);
        c.Acao = dt => cursor.Opacity = dt > 0 && Math.Sin(dt * 9) > 0 ? 1 : 0;
        return c;
    }

    // ==================== GEOMETRIA ====================

    private static Geometry Engrenagem(int dentes, double rExt, double rInt, double rFuro)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            var passo = 2 * Math.PI / dentes;
            Point P(double r, double a) => new(r * Math.Cos(a), r * Math.Sin(a));
            for (var i = 0; i < dentes; i++)
            {
                var a = i * passo;
                var pontos = new[]
                {
                    P(rInt, a - passo * 0.30), P(rExt, a - passo * 0.20),
                    P(rExt, a + passo * 0.20), P(rInt, a + passo * 0.30),
                };
                if (i == 0) ctx.BeginFigure(pontos[0], true, true);
                else ctx.LineTo(pontos[0], true, true);
                ctx.LineTo(pontos[1], true, true);
                ctx.LineTo(pontos[2], true, true);
                ctx.LineTo(pontos[3], true, true);
                // Fundo entre os dentes acompanha o círculo interno
                ctx.ArcTo(P(rInt, a + passo * 0.70), new Size(rInt, rInt), 0, false, SweepDirection.Clockwise, true, true);
            }
        }
        var grupo = new GeometryGroup { FillRule = FillRule.EvenOdd };
        grupo.Children.Add(g);
        grupo.Children.Add(new EllipseGeometry(new Point(0, 0), rFuro, rFuro));
        grupo.Freeze();
        return grupo;
    }

    private static Geometry Setor(double cx, double cy, double r, double grauInicio, double grauFim)
    {
        Point P(double grau) => new(cx + r * Math.Cos(grau * Math.PI / 180), cy + r * Math.Sin(grau * Math.PI / 180));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(cx, cy), true, true);
            ctx.LineTo(P(grauInicio), true, true);
            ctx.ArcTo(P(grauFim), new Size(r, r), 0, grauFim - grauInicio > 180, SweepDirection.Clockwise, true, true);
        }
        g.Freeze();
        return g;
    }

    private static Geometry Arco(double cx, double cy, double r, double grauInicio, double grauFim)
    {
        Point P(double grau) => new(cx + r * Math.Cos(grau * Math.PI / 180), cy + r * Math.Sin(grau * Math.PI / 180));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(grauInicio), false, false);
            ctx.ArcTo(P(grauFim), new Size(r, r), 0, false, SweepDirection.Clockwise, true, true);
        }
        g.Freeze();
        return g;
    }

    // ==================== MOVIMENTO ====================

    private static (double x, double y) DirecaoDoCentro(Ator a)
    {
        var (dx, dy) = (a.X - Centro.X, a.Y - Centro.Y);
        var n = Math.Sqrt(dx * dx + dy * dy);
        return n < 1 ? (0, 0) : (dx / n, dy / n);
    }

    /// <summary>Deslocamento que leva o ator, em espiral, até o centro (e = 0 parado, 1 no centro).</summary>
    private static (double x, double y) DeslocamentoEspiral(Ator a, double e)
    {
        if (e <= 0) return (0, 0);
        var (rx, ry) = (a.X - Centro.X, a.Y - Centro.Y);
        var ang = 1.2 * e;
        var f = 1 - e;
        var nx = (rx * Math.Cos(ang) - ry * Math.Sin(ang)) * f;
        var ny = (rx * Math.Sin(ang) + ry * Math.Cos(ang)) * f;
        return (Centro.X + nx - a.X, Centro.Y + ny - a.Y);
    }

    private static void Espiral(Ator a, double e)
    {
        var (x, y) = DeslocamentoEspiral(a, e);
        a.Mover(x, y);
    }

    private static double Fase(double t, double inicio, double duracao) => Math.Clamp((t - inicio) / duracao, 0, 1);
    private static double EaseOut(double p) => 1 - Math.Pow(1 - p, 3);
    private static double EaseIn(double p) => p * p * p;
    private static double EaseOutBack(double p)
    {
        const double c1 = 1.70158, c3 = c1 + 1;
        return 1 + c3 * Math.Pow(p - 1, 3) + c1 * Math.Pow(p - 1, 2);
    }

    private static SolidColorBrush Cor(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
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
        public readonly double X, Y;

        public Ator(double x, double y, Canvas palco)
        {
            X = x; Y = y;
            Canvas.SetLeft(Raiz, x);
            Canvas.SetTop(Raiz, y);
            var g = new TransformGroup();
            g.Children.Add(Escala);
            g.Children.Add(Giro);
            g.Children.Add(Desloc);
            Raiz.RenderTransform = g;
            palco.Children.Add(Raiz);
        }

        public void Add(UIElement e, double left, double top) => Por(Raiz, e, left, top);
        public void Root(UIElement e) => Raiz.Children.Add(e);
        public void Mover(double x, double y) { Desloc.X = x; Desloc.Y = y; }
        public void Tamanho(double s) { Escala.ScaleX = s; Escala.ScaleY = s; }
        public void Opacidade(double o) => Raiz.Opacity = o;
    }

    private sealed class Cartao(Ator ator)
    {
        public Ator Ator { get; } = ator;
        public double Inicio { get; set; }
        public double Fase { get; set; }
        public Action<double>? Acao { get; set; }
    }
}
