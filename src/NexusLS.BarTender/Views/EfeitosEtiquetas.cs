using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using NexusLS.BarTender.Aparencia;

namespace NexusLS.BarTender.Views;

/// <summary>Animações pequenas e soltas do Nexus Etiquetas (8.5). Todas desligam no modo leve e com as animações do Windows desligadas.</summary>
public static class EfeitosEtiquetas
{
    public static bool Ligados => !DesempenhoEtiquetas.Leve && SystemParameters.ClientAreaAnimation;

    private static readonly DependencyProperty CamadaProp = DependencyProperty.RegisterAttached("CamadaEfeitos", typeof(Canvas), typeof(EfeitosEtiquetas));

    /// <summary>Camada transparente por cima de tudo, onde as animações voam (criada na primeira vez).</summary>
    private static Canvas Camada(Grid raiz)
    {
        if (raiz.GetValue(CamadaProp) is Canvas c) return c;
        c = new Canvas { IsHitTestVisible = false };
        Panel.SetZIndex(c, 900);
        if (raiz.ColumnDefinitions.Count > 1) Grid.SetColumnSpan(c, raiz.ColumnDefinitions.Count);
        if (raiz.RowDefinitions.Count > 1) Grid.SetRowSpan(c, raiz.RowDefinitions.Count);
        raiz.Children.Add(c);
        raiz.SetValue(CamadaProp, c);
        return c;
    }

    private static Point Centro(FrameworkElement e, Visual raiz) =>
        e.TransformToVisual(raiz).Transform(new Point(e.ActualWidth / 2, e.ActualHeight / 2));

    /// <summary>8.5, "Padronizar": as linhas da fila viram para o modelo novo em onda, uma depois da outra.</summary>
    public static void OndaNasLinhas(DataGrid? grade)
    {
        if (!Ligados || grade is null || !grade.IsVisible) return;
        var quantas = Math.Min(grade.Items.Count, 14);
        for (var i = 0; i < quantas; i++)
        {
            if (grade.ItemContainerGenerator.ContainerFromIndex(i) is not DataGridRow linha) continue;
            var escala = new ScaleTransform(1, 1);
            linha.RenderTransformOrigin = new Point(0.5, 0.5);
            linha.RenderTransform = escala;
            var vira = new DoubleAnimation(1, 0.15, TimeSpan.FromMilliseconds(150))
            {
                BeginTime = TimeSpan.FromMilliseconds(i * 55), AutoReverse = true,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            escala.BeginAnimation(ScaleTransform.ScaleYProperty, vira);
        }
    }

    /// <summary>8.5, "Puxar estoque": o ícone dá uma volta enquanto a fila se enche.</summary>
    public static void Girar(FrameworkElement? icone)
    {
        if (!Ligados || icone is null) return;
        var giro = new RotateTransform(0);
        icone.RenderTransformOrigin = new Point(0.5, 0.5);
        icone.RenderTransform = giro;
        giro.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(700)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
    }

    /// <summary>8.5, "Puxar estoque": as linhas da fila entram em cascata, deslizando da direita.</summary>
    public static void CascataNasLinhas(DataGrid? grade)
    {
        if (!Ligados || grade is null || !grade.IsVisible) return;
        var quantas = Math.Min(grade.Items.Count, 14);
        for (var i = 0; i < quantas; i++)
        {
            if (grade.ItemContainerGenerator.ContainerFromIndex(i) is not DataGridRow linha) continue;
            var mover = new TranslateTransform(28, 0);
            linha.RenderTransform = mover;
            var atraso = TimeSpan.FromMilliseconds(i * 45);
            mover.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(28, 0, TimeSpan.FromMilliseconds(260)) { BeginTime = atraso, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            linha.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { BeginTime = atraso });
        }
    }

    /// <summary>Os itens da etiqueta (os que têm dono no desenho) surgem um depois do outro, de cima para baixo.</summary>
    public static void EntrarUmAUm(Canvas? tela)
    {
        if (!Ligados || tela is null || !tela.IsVisible) return;
        var itens = tela.Children.OfType<FrameworkElement>().Where(f => f.Tag is Models.Designer.ElementoDesign).OrderBy(f => Canvas.GetTop(f)).Take(14).ToList();
        for (var i = 0; i < itens.Count; i++)
            itens[i].BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240))
            {
                BeginTime = TimeSpan.FromMilliseconds(i * 60), FillBehavior = FillBehavior.Stop, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
    }

    /// <summary>Desfazer/refazer: quem mudou de lugar desliza da posição antiga (mm) até a nova; quem apareceu surge suave.</summary>
    public static void DeslizarParaOLugar(Canvas? tela, IReadOnlyDictionary<string, (double X, double Y)> antes)
    {
        if (!Ligados || tela is null || !tela.IsVisible) return;
        var curva = new CubicEase { EasingMode = EasingMode.EaseOut };
        foreach (var f in tela.Children.OfType<FrameworkElement>())
        {
            if (f.Tag is not Models.Designer.ElementoDesign el) continue;
            if (!antes.TryGetValue(el.Id, out var p))
            {
                f.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { FillBehavior = FillBehavior.Stop, EasingFunction = curva });
                continue;
            }
            // Canvas.Left/Top ficam em unidades do desenho (o zoom é uma transformação do painel).
            var dx = Services.EditorDesenhoService.Dip(p.X);
            var dy = Services.EditorDesenhoService.Dip(p.Y);
            var x = Canvas.GetLeft(f); var y = Canvas.GetTop(f);
            var de = new Point(dx, dy);
            if (Math.Abs(de.X - x) > 0.5)
                f.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(de.X, x, TimeSpan.FromMilliseconds(320)) { FillBehavior = FillBehavior.Stop, EasingFunction = curva });
            if (Math.Abs(de.Y - y) > 0.5)
                f.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(de.Y, y, TimeSpan.FromMilliseconds(320)) { FillBehavior = FillBehavior.Stop, EasingFunction = curva });
        }
    }

    /// <summary>O elemento treme uma vez para os lados (aviso de que algo não está certo).</summary>
    public static void Tremer(FrameworkElement? alvo)
    {
        if (!Ligados || alvo is null || alvo.RenderTransform is not TranslateTransform mover) return;
        var tremor = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(380) };
        double[] passos = { -6, 6, -4, 4, -2, 0 };
        for (var i = 0; i < passos.Length; i++)
            tremor.KeyFrames.Add(new LinearDoubleKeyFrame(passos[i], KeyTime.FromPercent((i + 1) / (double)passos.Length)));
        mover.BeginAnimation(TranslateTransform.XProperty, tremor);
    }

    /// <summary>O texto da caixa aparece linha por linha (a ligação com os dados continua: o texto final é sempre o completo).</summary>
    public static void RevelarLinhas(TextBox? caixa)
    {
        if (!Ligados || caixa is null) return;
        var completo = caixa.Text ?? "";
        var linhas = completo.Replace("\r\n", "\n").Split('\n');
        if (linhas.Length < 3) return;
        var passo = Math.Max(1, linhas.Length / 18);
        var mostradas = 0;
        var relogio = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
        relogio.Tick += (_, _) =>
        {
            mostradas = Math.Min(linhas.Length, mostradas + passo);
            if (mostradas >= linhas.Length || !caixa.IsVisible)
            {
                relogio.Stop();
                caixa.SetCurrentValue(TextBox.TextProperty, completo);
                return;
            }
            caixa.SetCurrentValue(TextBox.TextProperty, string.Join("\n", linhas.Take(mostradas)));
        };
        caixa.SetCurrentValue(TextBox.TextProperty, "");
        relogio.Start();
    }

    /// <summary>Barras de código desenhadas da esquerda para a direita logo abaixo de <paramref name="origem"/>, com um ✓ no fim.</summary>
    public static void DesenharBarras(Grid raiz, FrameworkElement origem)
    {
        if (!Ligados || !origem.IsVisible) return;
        var topoEsq = origem.TransformToVisual(raiz).Transform(new Point(0, origem.ActualHeight + 4));
        var camada = Camada(raiz);
        var cor = (Brush)Application.Current.FindResource("CorTexto");
        var painel = new Canvas { Width = 150, Height = 26 };
        int[] larguras = { 3, 2, 4, 2, 3, 5, 2, 3, 4, 2, 3, 5, 2, 3, 4, 2 };
        double x = 0;
        for (var i = 0; i < larguras.Length; i++)
        {
            var barra = new Rectangle { Width = larguras[i], Height = 22, Fill = cor, RenderTransformOrigin = new Point(0.5, 0) };
            var escala = new ScaleTransform(1, 0);
            barra.RenderTransform = escala;
            Canvas.SetLeft(barra, x);
            painel.Children.Add(barra);
            escala.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160))
            {
                BeginTime = TimeSpan.FromMilliseconds(i * 38), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
            x += larguras[i] + 3;
        }
        var visto = new TextBlock { Text = "✓", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = (Brush)Application.Current.FindResource("CorPositivo"), Opacity = 0 };
        Canvas.SetLeft(visto, x + 6);
        painel.Children.Add(visto);
        visto.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { BeginTime = TimeSpan.FromMilliseconds(larguras.Length * 38 + 100) });
        Canvas.SetLeft(painel, topoEsq.X);
        Canvas.SetTop(painel, topoEsq.Y);
        camada.Children.Add(painel);
        painel.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimationUsingKeyFrames
        {
            KeyFrames =
            {
                new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.Zero)),
                new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1500))),
                new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1800))),
            },
        });
        var limpar = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1900) };
        limpar.Tick += (_, _) => { limpar.Stop(); camada.Children.Remove(painel); };
        limpar.Start();
    }

    /// <summary>Uma etiqueta pequena sai de <paramref name="origem"/>, faz um arco e some no <paramref name="destino"/>.</summary>
    public static void VoarEtiqueta(Grid raiz, FrameworkElement origem, FrameworkElement destino)
    {
        if (!Ligados || !origem.IsVisible || !destino.IsVisible) return;
        var de = Centro(origem, raiz);
        var para = Centro(destino, raiz);
        var camada = Camada(raiz);

        var etiqueta = new Border
        {
            Width = 34, Height = 22, CornerRadius = new CornerRadius(3), Background = Brushes.White,
            BorderBrush = (Brush)Application.Current.FindResource("CorPrimaria"), BorderThickness = new Thickness(1.5),
            Child = new Rectangle { Height = 2, Margin = new Thickness(5, 0, 5, 0), Fill = (Brush)Application.Current.FindResource("CorPrimaria"), VerticalAlignment = VerticalAlignment.Center },
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 8, ShadowDepth = 2, Opacity = 0.3 },
            RenderTransformOrigin = new Point(0.5, 0.5),
        };
        var giro = new RotateTransform(0);
        var escala = new ScaleTransform(1, 1);
        var mover = new TranslateTransform();
        etiqueta.RenderTransform = new TransformGroup { Children = { escala, giro, mover } };
        Canvas.SetLeft(etiqueta, de.X - 17);
        Canvas.SetTop(etiqueta, de.Y - 11);
        camada.Children.Add(etiqueta);

        var dx = para.X - de.X;
        var dy = para.Y - de.Y;
        var duracao = TimeSpan.FromMilliseconds(620);
        // Arco: o x anda em linha reta e o y sobe antes de descer (curva de entrada e saída diferentes).
        mover.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, dx, duracao) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
        var y = new DoubleAnimationUsingKeyFrames { Duration = duracao };
        y.KeyFrames.Add(new EasingDoubleKeyFrame(Math.Min(dy, 0) - 46, KeyTime.FromPercent(0.4), new CubicEase { EasingMode = EasingMode.EaseOut }));
        y.KeyFrames.Add(new EasingDoubleKeyFrame(dy, KeyTime.FromPercent(1), new CubicEase { EasingMode = EasingMode.EaseIn }));
        mover.BeginAnimation(TranslateTransform.YProperty, y);
        giro.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 14, duracao));
        var encolhe = new DoubleAnimation(1, 0.45, duracao) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
        escala.BeginAnimation(ScaleTransform.ScaleXProperty, encolhe);
        escala.BeginAnimation(ScaleTransform.ScaleYProperty, encolhe);
        etiqueta.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(180)) { BeginTime = duracao - TimeSpan.FromMilliseconds(180) });

        var limpar = new DispatcherTimer { Interval = duracao + TimeSpan.FromMilliseconds(80) };
        limpar.Tick += (_, _) => { limpar.Stop(); camada.Children.Remove(etiqueta); };
        limpar.Start();
    }
}
