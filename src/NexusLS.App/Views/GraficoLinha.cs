using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace NexusLS.App.Views;

/// <summary>
/// Gráfico de linha da web aprovada (grLinha): a série do período em azul com a área clarinha e os pontos, a série do
/// período anterior tracejada em cinza, três linhas de grade tracejadas e os rótulos de baixo (no máximo uns 10).
/// Só desenho: os números vêm prontos do ViewModel.
/// </summary>
public class GraficoLinha : FrameworkElement
{
    public static readonly DependencyProperty ValoresProperty = Registrar(nameof(Valores), typeof(IList));
    public static readonly DependencyProperty AnterioresProperty = Registrar(nameof(Anteriores), typeof(IList));
    public static readonly DependencyProperty RotulosProperty = Registrar(nameof(Rotulos), typeof(IList));
    public static readonly DependencyProperty CorProperty = Registrar(nameof(Cor), typeof(Brush));
    public static readonly DependencyProperty CorAnteriorProperty = Registrar(nameof(CorAnterior), typeof(Brush));
    public static readonly DependencyProperty CorEixoProperty = Registrar(nameof(CorEixo), typeof(Brush));
    public static readonly DependencyProperty CorTextoProperty = Registrar(nameof(CorTexto), typeof(Brush));

    private static DependencyProperty Registrar(string nome, Type tipo) =>
        DependencyProperty.Register(nome, tipo, typeof(GraficoLinha), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IList? Valores { get => (IList?)GetValue(ValoresProperty); set => SetValue(ValoresProperty, value); }
    public IList? Anteriores { get => (IList?)GetValue(AnterioresProperty); set => SetValue(AnterioresProperty, value); }
    public IList? Rotulos { get => (IList?)GetValue(RotulosProperty); set => SetValue(RotulosProperty, value); }
    public Brush? Cor { get => (Brush?)GetValue(CorProperty); set => SetValue(CorProperty, value); }
    public Brush? CorAnterior { get => (Brush?)GetValue(CorAnteriorProperty); set => SetValue(CorAnteriorProperty, value); }
    public Brush? CorEixo { get => (Brush?)GetValue(CorEixoProperty); set => SetValue(CorEixoProperty, value); }
    public Brush? CorTexto { get => (Brush?)GetValue(CorTextoProperty); set => SetValue(CorTextoProperty, value); }

    /// <summary>Quanto da linha já se desenhou (0 a 1). Anima ao chegar dados novos (seção 8.2, nº 6).</summary>
    public static readonly DependencyProperty ProgressoProperty = DependencyProperty.Register(nameof(Progresso), typeof(double), typeof(GraficoLinha),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Pulso do ponto de hoje (0 a 2: duas batidas).</summary>
    public static readonly DependencyProperty PulsoProperty = DependencyProperty.Register(nameof(Pulso), typeof(double), typeof(GraficoLinha),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Progresso { get => (double)GetValue(ProgressoProperty); set => SetValue(ProgressoProperty, value); }
    public double Pulso { get => (double)GetValue(PulsoProperty); set => SetValue(PulsoProperty, value); }

    public GraficoLinha() => Loaded += (_, _) => Desenhar();

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == ValoresProperty && IsLoaded) Desenhar();
    }

    /// <summary>A linha se desenha da esquerda para a direita em 1,1 s e o último ponto pulsa duas vezes.</summary>
    private void Desenhar()
    {
        if (!NexusLS.App.Aparencia.GerenciadorDeDesempenho.AnimacoesAtivas || Valores is not { Count: > 0 })
        {
            BeginAnimation(ProgressoProperty, null);
            BeginAnimation(PulsoProperty, null);
            return;
        }
        // Como no protótipo (animacoes.html, ideia 6): espera 0,3 s e se desenha em 1,1 s; o ponto de hoje pulsa em 1,4 s.
        var linha = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop };
        linha.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.Zero)));
        linha.KeyFrames.Add(new System.Windows.Media.Animation.DiscreteDoubleKeyFrame(0, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.3))));
        linha.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.4)), new NexusLS.App.Aparencia.CurvaCss(0.4, 0, 0.2, 1)));
        BeginAnimation(ProgressoProperty, linha);
        BeginAnimation(PulsoProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 2, TimeSpan.FromSeconds(1.8))
        {
            BeginTime = TimeSpan.FromSeconds(1.4),
            FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop,
        });
    }

    private static double[] Numeros(IList? lista) => lista?.Cast<object>().Select(o => Convert.ToDouble(o, CultureInfo.InvariantCulture)).ToArray() ?? Array.Empty<double>();

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 20 || h <= 40) return;
        var atual = Numeros(Valores);
        var antes = Numeros(Anteriores);
        var rotulos = Rotulos?.Cast<object>().Select(o => o?.ToString() ?? "").ToArray() ?? Array.Empty<string>();
        var cor = Cor ?? Brushes.SteelBlue;
        var eixo = new Pen(CorEixo ?? Brushes.LightGray, 1);
        var grade = new Pen(CorEixo ?? Brushes.LightGray, 1) { DashStyle = new DashStyle(new double[] { 3, 4 }, 0) };

        var baseY = h - 22;
        var n = Math.Max(atual.Length, antes.Length);
        var max = Math.Max(1, atual.Concat(antes).DefaultIfEmpty(0).Max());
        double X(int i) => 10 + i * (w - 20) / Math.Max(1, n - 1);
        double Y(double v) => baseY - v / max * (baseY - 14);

        foreach (var f in new[] { 0.25, 0.5, 0.75 })
        {
            var y = Math.Round(baseY - f * (baseY - 14)) + 0.5;
            dc.DrawLine(grade, new Point(0, y), new Point(w, y));
        }
        dc.DrawLine(eixo, new Point(0, Math.Round(baseY) + 0.5), new Point(w, Math.Round(baseY) + 0.5));

        if (n == 0) return;

        // Período anterior: tracejado cinza, sem área nem pontos.
        if (antes.Length > 1)
        {
            var pen = new Pen(CorAnterior ?? Brushes.Gray, 1.8) { DashStyle = new DashStyle(new double[] { 5 / 1.8, 5 / 1.8 }, 0), LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(null, pen, Linha(antes.Select((v, i) => new Point(X(i), Y(v))).ToList(), false, baseY));
        }

        if (atual.Length > 0)
        {
            var pontos = atual.Select((v, i) => new Point(X(i), Y(v))).ToList();
            var area = cor.Clone();
            area.Opacity = 0.12;
            var progresso = Math.Clamp(Progresso, 0, 1);
            if (progresso < 1) dc.PushClip(new RectangleGeometry(new Rect(0, 0, 6 + (w - 12) * progresso, h)));
            dc.DrawGeometry(area, null, Linha(pontos, true, baseY));
            dc.DrawGeometry(null, new Pen(cor, 2.5) { LineJoin = PenLineJoin.Round }, Linha(pontos, false, baseY));
            for (var i = 0; i < pontos.Count; i++)
            {
                // O ponto de hoje (o último) pulsa duas vezes depois que a linha chega nele.
                var raio = i == pontos.Count - 1 ? 3 + 3 * Math.Abs(Math.Sin(Math.PI * Pulso)) : 3;
                dc.DrawEllipse(cor, null, pontos[i], raio, raio);
            }
            if (progresso < 1) dc.Pop();
        }

        // Rótulos de baixo: no máximo uns 10, sempre o último.
        if (rotulos.Length > 0)
        {
            var passo = (int)Math.Ceiling(rotulos.Length / 10.0);
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var fonte = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            for (var i = 0; i < rotulos.Length; i++)
            {
                if (i % passo != 0 && i != rotulos.Length - 1) continue;
                var texto = new FormattedText(rotulos[i], CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, fonte, 11, CorTexto ?? Brushes.Gray, dpi);
                var x = Math.Clamp(X(i) - texto.Width / 2, 0, w - texto.Width);
                dc.DrawText(texto, new Point(x, h - 16));
            }
        }
    }

    private static StreamGeometry Linha(IReadOnlyList<Point> pontos, bool fechada, double baseY)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            if (fechada)
            {
                c.BeginFigure(new Point(pontos[0].X, baseY), true, true);
                c.LineTo(pontos[0], false, false);
            }
            else c.BeginFigure(pontos[0], false, false);
            for (var i = 1; i < pontos.Count; i++) c.LineTo(pontos[i], true, true);
            if (fechada) c.LineTo(new Point(pontos[^1].X, baseY), false, false);
        }
        g.Freeze();
        return g;
    }
}
