using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace NexusLS.Atualizador;

/// <summary>
/// Painel flutuante (canto inferior direito) que acompanha as instalações e atualizações de apps, uma linha
/// por app: o ícone tem um anel que enche com o download, gira enquanto instala e, no fim, fica verde e
/// ganha um ✓ que se desenha. Não bloqueia o Hub e aguenta várias ao mesmo tempo ("Atualizar tudo").
/// Some sozinho pouco depois que tudo termina.
/// </summary>
public sealed class PainelInstalacoes : Border
{
    private static readonly Duration Rapido = new(TimeSpan.FromMilliseconds(260));
    private static readonly IEasingFunction Suave = new CubicEase { EasingMode = EasingMode.EaseOut };

    public event Action? Fechado;

    private readonly StackPanel _linhas = new();
    private readonly ScrollViewer _rolagem = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

    /// <summary>A área da lista nunca passa da janela onde o painel está (menos o título e as margens).</summary>
    private void AjustarAltura()
    {
        if (Parent is not FrameworkElement pai || pai.ActualHeight <= 0) return;
        var maximo = Math.Max(120, pai.ActualHeight - 48 - 70);
        if (Math.Abs(_rolagem.MaxHeight - maximo) > 0.5) _rolagem.MaxHeight = maximo;
    }

    /// <summary>Com mais de 2 apps, cada linha mostra só a etapa atual (sem a lista de passos): cabem todos sem bagunça.</summary>
    private void AplicarCompacto()
    {
        var compacto = _tarefas.Count > 2;
        foreach (var t in _tarefas) t.Compacto(compacto);
    }
    private readonly TextBlock _titulo;
    private readonly TextBlock _resumo;
    private readonly TranslateTransform _desloc = new(0, 30);
    private readonly List<TarefaInstalacao> _tarefas = new();
    private DispatcherTimer? _timerFechar;
    private bool _fechando;

    internal static bool Animado => SystemParameters.ClientAreaAnimation;

    public PainelInstalacoes()
    {
        Width = 360;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Bottom;
        Margin = new Thickness(0, 0, 24, 24);
        Background = Painel();
        BorderBrush = Pincel("#E2E8F0");
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(14);
        Padding = new Thickness(16, 14, 16, 8);
        Effect = new System.Windows.Media.Effects.DropShadowEffect
        {
            BlurRadius = 28, ShadowDepth = 6, Opacity = 0.18, Color = Color.FromRgb(15, 23, 42),
        };
        RenderTransform = _desloc;
        Opacity = 0;

        var raiz = new StackPanel();
        var topo = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        _resumo = new TextBlock { FontSize = 12, Foreground = Pincel("#64748B"), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(_resumo, Dock.Right);
        topo.Children.Add(_resumo);
        _titulo = new TextBlock { Text = "Instalações", FontSize = 14, FontWeight = FontWeights.Bold, Foreground = Pincel("#0F172A") };
        topo.Children.Add(_titulo);
        raiz.Children.Add(topo);
        // Com vários apps ao mesmo tempo as linhas não cabem: a lista rola dentro do painel e o painel nunca passa da janela.
        raiz.Children.Add(_rolagem);
        _rolagem.Content = _linhas;
        Child = raiz;

        Loaded += (_, _) => { AjustarAltura(); Entrar(); };
        LayoutUpdated += (_, _) => AjustarAltura();
    }

    private void Entrar()
    {
        if (!Animado) { Opacity = 1; _desloc.Y = 0; return; }
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, Rapido) { EasingFunction = Suave });
        _desloc.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, Rapido) { EasingFunction = Suave });
    }

    internal TarefaInstalacao Adicionar(FrameworkElement icone, Color cor, string nome)
    {
        _timerFechar?.Stop();
        var tarefa = new TarefaInstalacao(this, icone, cor, nome);
        _tarefas.Add(tarefa);
        _linhas.Children.Add(tarefa.Linha);
        AplicarCompacto();
        AtualizarResumo();
        _rolagem.ScrollToEnd();
        return tarefa;
    }

    internal void Remover(TarefaInstalacao tarefa)
    {
        _tarefas.Remove(tarefa);
        _linhas.Children.Remove(tarefa.Linha);
        AplicarCompacto();
        VerificarFim();
    }

    internal void VerificarFim()
    {
        AtualizarResumo();
        if (_tarefas.Any(t => !t.Terminada)) return;
        if (_tarefas.Count == 0) { Fechar(); return; }

        _titulo.Text = _tarefas.All(t => t.Sucesso) ? "Tudo pronto" : "Instalações";
        _timerFechar?.Stop();
        _timerFechar = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        _timerFechar.Tick += (_, _) => { _timerFechar.Stop(); Fechar(); };
        _timerFechar.Start();
    }

    private void AtualizarResumo()
    {
        var andamento = _tarefas.Count(t => !t.Terminada);
        _resumo.Text = andamento switch
        {
            0 => "",
            1 => "1 em andamento",
            _ => $"{andamento} em andamento",
        };
        if (andamento > 0) _titulo.Text = "Instalações";
    }

    private void Fechar()
    {
        if (_fechando) return;
        _fechando = true;
        if (!Animado) { Fechado?.Invoke(); return; }
        var saida = new DoubleAnimation(0, Rapido) { EasingFunction = Suave };
        saida.Completed += (_, _) => Fechado?.Invoke();
        BeginAnimation(OpacityProperty, saida);
        _desloc.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(24, Rapido) { EasingFunction = Suave });
    }

    /// <summary>Cores do tema (claro, escuro ou da empresa) para os tons de cinza e verde que o painel usa; as demais ficam como estão.</summary>
    private static readonly Dictionary<string, string> DoTema = new(StringComparer.OrdinalIgnoreCase)
    {
        ["#E2E8F0"] = "CorBorda", ["#CBD5E1"] = "CorBordaCampo", ["#64748B"] = "CorTextoSuave", ["#0F172A"] = "CorTexto",
        ["#334155"] = "CorTextoMedio", ["#15803D"] = "CorPositivo",
    };

    internal static SolidColorBrush Pincel(string hex) =>
        DoTema.TryGetValue(hex, out var chave) && Application.Current?.TryFindResource(chave) is SolidColorBrush doTema
            ? doTema
            : new((Color)ColorConverter.ConvertFromString(hex));

    /// <summary>Fundo de cartão do tema.</summary>
    internal static Brush Painel() => Application.Current?.TryFindResource("CorPainel") as Brush ?? Brushes.White;
}

/// <summary>Uma linha do painel. Use com <c>using</c>: se o fluxo sair no meio (cancelado), a linha some.</summary>
public sealed class TarefaInstalacao : IDisposable
{
    private const double Tamanho = 52, Raio = 23, Espessura = 4;

    internal Grid Linha { get; } = new() { Margin = new Thickness(0, 6, 0, 6) };
    internal bool Terminada { get; private set; }
    internal bool Sucesso { get; private set; }

    private readonly PainelInstalacoes _painel;
    private readonly Path _arco;
    private readonly RotateTransform _giro = new(0, Tamanho / 2, Tamanho / 2);
    private readonly ScaleTransform _escalaIcone = new(1, 1);
    private readonly Border _selo;
    private readonly ScaleTransform _escalaSelo = new(0, 0);
    private readonly Path _marca;
    private readonly TextBlock _etapa;
    private readonly Color _cor;
    private bool _baixando = true;
    private bool _girando;
    // 8.7: as etapas viram uma lista que ganha ✓ uma a uma; no fim, "O que mudou" entra em cascata.
    // As etapas do protótipo (animacoes-detalhes.html, "Atualizador"): cada uma gira enquanto roda e ganha ✓ quando termina.
    internal static readonly string[] NomesDasEtapas = { "Baixando", "Conferindo os arquivos", "Instalando", "Arrumando atalhos e ícones" };
    private readonly List<(Border bola, TextBlock nome)> _passos = new();
    private StackPanel? _listaPassos;

    internal void Compacto(bool sim)
    {
        if (_listaPassos is not null) _listaPassos.Visibility = sim ? Visibility.Collapsed : Visibility.Visible;
        Linha.Margin = sim ? new Thickness(0, 3, 0, 3) : new Thickness(0, 6, 0, 6);
    }
    private readonly StackPanel _novidades = new() { Margin = new Thickness(0, 6, 0, 0) };
    internal int EtapasFeitas { get; private set; }
    internal int NovidadesMostradas => _novidades.Children.Count;

    internal TarefaInstalacao(PainelInstalacoes painel, FrameworkElement icone, Color cor, string nome)
    {
        _painel = painel;
        _cor = cor;
        Linha.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Linha.ColumnDefinitions.Add(new ColumnDefinition());

        var areaIcone = new Grid { Width = Tamanho, Height = Tamanho, Margin = new Thickness(0, 0, 12, 0) };
        areaIcone.Children.Add(new Ellipse { Stroke = PainelInstalacoes.Pincel("#E2E8F0"), StrokeThickness = Espessura, Margin = new Thickness(Tamanho / 2 - Raio - Espessura / 2) });
        _arco = new Path
        {
            Stroke = new SolidColorBrush(cor), StrokeThickness = Espessura,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            RenderTransform = _giro,
        };
        areaIcone.Children.Add(_arco);
        icone.Width = icone.Height = 32;
        icone.HorizontalAlignment = HorizontalAlignment.Center;
        icone.VerticalAlignment = VerticalAlignment.Center;
        icone.RenderTransformOrigin = new Point(0.5, 0.5);
        icone.RenderTransform = _escalaIcone;
        areaIcone.Children.Add(icone);

        _marca = new Path
        {
            Data = Geometry.Parse("M5.5,10.5 L8.8,13.6 L14.8,7"), Stroke = Brushes.White, StrokeThickness = 2.4,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            StrokeDashArray = new DoubleCollection { 6, 6 }, StrokeDashOffset = 6,
        };
        _selo = new Border
        {
            Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = PainelInstalacoes.Pincel("#16A34A"),
            BorderBrush = Brushes.White, BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _escalaSelo,
            Child = new Canvas { Width = 16, Height = 16, Margin = new Thickness(-2), Children = { _marca } },
        };
        areaIcone.Children.Add(_selo);
        Linha.Children.Add(areaIcone);

        var textos = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        textos.Children.Add(new TextBlock { Text = nome, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = PainelInstalacoes.Pincel("#0F172A") });
        _etapa = new TextBlock { Text = "Consultando a nuvem…", FontSize = 12, Foreground = PainelInstalacoes.Pincel("#64748B"), Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        textos.Children.Add(_etapa);
        var lista = new StackPanel { Margin = new Thickness(0, 5, 0, 0) };
        foreach (var n in NomesDasEtapas)
        {
            var bola = new Border
            {
                Width = 13, Height = 13, CornerRadius = new CornerRadius(6.5), BorderThickness = new Thickness(1.5),
                BorderBrush = PainelInstalacoes.Pincel("#CBD5E1"), Background = PainelInstalacoes.Painel(), VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new TransformGroup { Children = { new ScaleTransform(1, 1), new RotateTransform() } },
            };
            var nomeEtapa = new TextBlock { Text = n, FontSize = 11, Margin = new Thickness(6, 0, 0, 0), Foreground = PainelInstalacoes.Pincel("#94A3B8"), VerticalAlignment = VerticalAlignment.Center };
            var linhaEtapa = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 0, 1) };
            linhaEtapa.Children.Add(bola);
            linhaEtapa.Children.Add(nomeEtapa);
            lista.Children.Add(linhaEtapa);
            _passos.Add((bola, nomeEtapa));
        }
        _listaPassos = lista;
        textos.Children.Add(lista);
        textos.Children.Add(_novidades);
        Grid.SetColumn(textos, 1);
        Linha.Children.Add(textos);

        Girar();

        if (PainelInstalacoes.Animado)
        {
            var desloc = new TranslateTransform(0, 10);
            Linha.RenderTransform = desloc;
            Linha.Opacity = 0;
            var d = new Duration(TimeSpan.FromMilliseconds(240));
            Linha.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, d));
            desloc.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, d) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
    }

    /// <summary>Download de 0 a 1: o anel enche.</summary>
    public void Progresso(double p)
    {
        if (Terminada || !_baixando) return;
        PararGiro();
        DesenharArco(Math.Clamp(p, 0, 1));
        _etapa.Text = $"Baixando… {p:P0}";
        MarcarAtual(0);
    }

    /// <summary>Etapa sem porcentagem (instalando, conferindo): o anel gira.</summary>
    public void Etapa(string texto)
    {
        if (Terminada) return;
        _baixando = false;
        _etapa.Text = texto;
        Girar();
        // Baixou e conferiu: as duas primeiras ganham ✓ e "Instalando" passa a girar.
        if (texto.StartsWith("Instal", StringComparison.OrdinalIgnoreCase)) { Feitas(2); MarcarAtual(2); }
        else if (texto.StartsWith("Arrum", StringComparison.OrdinalIgnoreCase)) { Feitas(3); MarcarAtual(3); }
    }

    /// <param name="novidades">"O que mudou" (até 3 linhas): entram em cascata depois do ✓.</param>
    public void Concluir(string texto, IEnumerable<string>? novidades = null)
    {
        if (Terminada) return;
        Feitas(NomesDasEtapas.Length);
        MostrarNovidades(novidades);
        Terminada = Sucesso = true;
        PararGiro();
        var verde = PainelInstalacoes.Pincel("#16A34A");
        _arco.Stroke = verde;
        DesenharArco(1);
        _etapa.Text = texto;
        _etapa.Foreground = PainelInstalacoes.Pincel("#15803D");
        Carimbar();
        _painel.VerificarFim();
    }

    public void Falhar(string texto = "Não foi possível concluir")
    {
        if (Terminada) return;
        Terminada = true;
        PararGiro();
        foreach (var (bola, _) in _passos)
            if (bola.RenderTransform is TransformGroup { Children: [_, RotateTransform g] }) { g.BeginAnimation(RotateTransform.AngleProperty, null); g.Angle = 0; }
        var vermelho = PainelInstalacoes.Pincel("#DC2626");
        _arco.Stroke = vermelho;
        DesenharArco(1);
        _selo.Background = vermelho;
        _marca.Data = Geometry.Parse("M6.5,6.5 L13.5,13.5 M13.5,6.5 L6.5,13.5");
        _marca.StrokeDashArray = new DoubleCollection { 10, 10 };
        _marca.StrokeDashOffset = 10;
        _etapa.Text = texto;
        _etapa.Foreground = vermelho;
        Carimbar();
        _painel.VerificarFim();
    }

    /// <summary>A etapa em andamento fica azul e gira (o anel sem o pedaço de cima, 0,7 s por volta).</summary>
    private void MarcarAtual(int i)
    {
        if (i < EtapasFeitas || i >= _passos.Count) return;
        var (bola, nome) = _passos[i];
        bola.BorderBrush = Brushes.Transparent;
        bola.Child = new Path
        {
            // Centro (6,5; 6,5) = centro da rotação da bolinha de 13 px; raio 5,75 = raio do aro. Arco de 270°.
            Data = Geometry.Parse("M0.75,6.5 A5.75,5.75 0 1 0 6.5,0.75"), Stroke = new SolidColorBrush(_cor), StrokeThickness = 1.5,
            Stretch = Stretch.None, Margin = new Thickness(-1.5),
        };
        if (PainelInstalacoes.Animado && bola.RenderTransform is TransformGroup { Children: [_, RotateTransform giro] })
            giro.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.7)) { RepeatBehavior = RepeatBehavior.Forever });
        nome.Foreground = PainelInstalacoes.Pincel("#334155");
    }

    /// <summary>As etapas até <paramref name="ate"/> ganham ✓, uma depois da outra (90 ms entre elas).</summary>
    private void Feitas(int ate)
    {
        var verde = PainelInstalacoes.Pincel("#16A34A");
        for (var i = EtapasFeitas; i < Math.Min(ate, _passos.Count); i++)
        {
            var (bola, nome) = _passos[i];
            bola.Background = verde;
            bola.BorderBrush = verde;
            bola.Child = new Path
            {
                Data = Geometry.Parse("M2.5,5 L4.4,6.9 L8,3.2"), Stroke = Brushes.White, StrokeThickness = 1.6, Stretch = Stretch.None,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 0),
            };
            nome.Foreground = PainelInstalacoes.Pincel("#15803D");
            if (bola.RenderTransform is TransformGroup { Children: [_, RotateTransform parado] })
            {
                parado.BeginAnimation(RotateTransform.AngleProperty, null);
                parado.Angle = 0;
            }
            if (PainelInstalacoes.Animado && bola.RenderTransform is TransformGroup { Children: [ScaleTransform e, _] })
            {
                var pop = new DoubleAnimation(0.4, 1, TimeSpan.FromMilliseconds(220))
                {
                    BeginTime = TimeSpan.FromMilliseconds(90 * (i - EtapasFeitas)),
                    EasingFunction = new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut },
                };
                e.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
                e.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
            }
        }
        EtapasFeitas = Math.Max(EtapasFeitas, Math.Min(ate, _passos.Count));
    }

    private void MostrarNovidades(IEnumerable<string>? novidades)
    {
        var linhas = novidades?.Where(n => !string.IsNullOrWhiteSpace(n)).Take(3).ToList() ?? new();
        if (linhas.Count == 0) return;
        _novidades.Children.Add(new TextBlock { Text = "O que mudou", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = PainelInstalacoes.Pincel("#475569") });
        foreach (var n in linhas)
            _novidades.Children.Add(new TextBlock
            {
                Text = "• " + n.Trim(), FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxHeight = 30, TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = PainelInstalacoes.Pincel("#64748B"), Margin = new Thickness(0, 2, 0, 0),
            });
        if (!PainelInstalacoes.Animado) return;
        for (var i = 0; i < _novidades.Children.Count; i++)
        {
            var t = (FrameworkElement)_novidades.Children[i];
            var desloc = new TranslateTransform(0, 6);
            t.RenderTransform = desloc;
            t.Opacity = 0;
            var inicio = TimeSpan.FromMilliseconds(380 + 160 * i); // protótipo: uma linha a cada 160 ms, 0,25 s cada
            t.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)) { BeginTime = inicio });
            desloc.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(5, 0, TimeSpan.FromMilliseconds(250)) { BeginTime = inicio, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
    }

    /// <summary>Saiu sem concluir nem falhar (ex.: o usuário não fechou o app): a linha some.</summary>
    public void Dispose()
    {
        if (Terminada) return;
        Terminada = true;
        PararGiro();
        _painel.Remover(this);
    }

    private void Carimbar()
    {
        var offsetFinal = 0d;
        if (!PainelInstalacoes.Animado)
        {
            _escalaSelo.ScaleX = _escalaSelo.ScaleY = 1;
            _marca.StrokeDashOffset = offsetFinal;
            return;
        }
        var pop = new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(320))) { EasingFunction = new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut } };
        _escalaSelo.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        _escalaSelo.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        _marca.BeginAnimation(Shape.StrokeDashOffsetProperty, new DoubleAnimation(offsetFinal, new Duration(TimeSpan.FromMilliseconds(260)))
        {
            BeginTime = TimeSpan.FromMilliseconds(200), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
        // O ícone dá um "pulinho" de comemoração.
        var pulo = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(380) };
        pulo.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(160)), new CubicEase { EasingMode = EasingMode.EaseOut }));
        pulo.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(380)), new CubicEase { EasingMode = EasingMode.EaseInOut }));
        _escalaIcone.BeginAnimation(ScaleTransform.ScaleXProperty, pulo);
        _escalaIcone.BeginAnimation(ScaleTransform.ScaleYProperty, pulo);
    }

    private void Girar()
    {
        DesenharArco(0.28);
        if (_girando || !PainelInstalacoes.Animado) return;
        _girando = true;
        _giro.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, new Duration(TimeSpan.FromSeconds(0.9))) { RepeatBehavior = RepeatBehavior.Forever });
    }

    private void PararGiro()
    {
        if (!_girando) return;
        _girando = false;
        _giro.BeginAnimation(RotateTransform.AngleProperty, null);
        _giro.Angle = 0;
    }

    private void DesenharArco(double fracao)
    {
        const double c = Tamanho / 2;
        if (fracao >= 0.999)
        {
            _arco.Data = new EllipseGeometry(new Point(c, c), Raio, Raio);
            return;
        }
        if (fracao <= 0.001) { _arco.Data = null; return; }
        var fim = -Math.PI / 2 + fracao * 2 * Math.PI;
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(c, c - Raio), false, false);
            ctx.ArcTo(new Point(c + Raio * Math.Cos(fim), c + Raio * Math.Sin(fim)), new Size(Raio, Raio), 0, fracao > 0.5, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        _arco.Data = g;
    }
}
