using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NexusLS.App.Aparencia;
using NexusLS.Core.Metas;

namespace NexusLS.App.Views;

/// <summary>
/// Pulso da loja (8.4): a linha do dia sobre a faixa do movimento normal do mesmo dia da semana. Cada venda é um
/// ponto (maior quanto maior a venda); o último pulsa. Desenhado direto (sem biblioteca de gráfico).
/// </summary>
public sealed class PulsoDaLojaControl : FrameworkElement
{
    public static readonly DependencyProperty PulsoProperty = DependencyProperty.Register(
        nameof(Pulso), typeof(PulsoDaLoja), typeof(PulsoDaLojaControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((PulsoDaLojaControl)d).Reiniciar()));

    public static readonly DependencyProperty FaseProperty = DependencyProperty.Register(
        nameof(Fase), typeof(double), typeof(PulsoDaLojaControl), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public PulsoDaLoja? Pulso { get => (PulsoDaLoja?)GetValue(PulsoProperty); set => SetValue(PulsoProperty, value); }

    /// <summary>0..1: o ponto mais recente cresce e volta a cada ciclo.</summary>
    public double Fase { get => (double)GetValue(FaseProperty); private set => SetValue(FaseProperty, value); }

    /// <summary>Horas mostradas: da abertura (8h) ao fim do dia útil (20h).</summary>
    public const double HoraInicial = 8, HoraFinal = 20;

    public PulsoDaLojaControl() { Height = 120; Unloaded += (_, _) => BeginAnimation(FaseProperty, null); }

    private void Reiniciar()
    {
        BeginAnimation(FaseProperty, null);
        if (Pulso is { Pontos.Count: > 0 } && GerenciadorDeDesempenho.AnimacoesAtivas && IsVisible)
            BeginAnimation(FaseProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(1400)) { RepeatBehavior = RepeatBehavior.Forever });
    }

    private Brush Cor(string chave, Color padrao) => TryFindResource(chave) as Brush ?? new SolidColorBrush(padrao);

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w < 40 || h < 40) return;
        var p = Pulso;
        var borda = Cor("CorBorda", Color.FromRgb(0xE2, 0xE8, 0xF0));
        var primaria = Cor("CorPrimaria", Color.FromRgb(0x25, 0x63, 0xEB));
        var suave = Cor("CorTextoSuave", Color.FromRgb(0x64, 0x74, 0x8B));
        const double mb = 16, ml = 4, mr = 4, mt = 6;
        var areaW = w - ml - mr;
        var areaH = h - mb - mt;
        var pen = new Pen(borda, 1);
        dc.DrawLine(pen, new Point(ml, mt + areaH), new Point(ml + areaW, mt + areaH));
        for (var hr = (int)HoraInicial; hr <= (int)HoraFinal; hr += 2)
        {
            var x = ml + (hr - HoraInicial) / (HoraFinal - HoraInicial) * areaW;
            var t = new FormattedText($"{hr}h", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection, new Typeface("Segoe UI"), 10, suave, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(t, new Point(x - t.Width / 2, mt + areaH + 2));
        }
        if (p is null) return;

        var maximo = Math.Max(1, new[] { p.Acumulado.Max(), p.NormalMaximo.Max() }.Max());
        double X(double hora) => ml + Math.Clamp((hora - HoraInicial) / (HoraFinal - HoraInicial), 0, 1) * areaW;
        double Y(long c) => mt + areaH - (double)c / maximo * areaH;

        // Faixa do movimento normal (mínimo a máximo) com a média tracejada.
        if (p.NormalMaximo.Any(v => v > 0))
        {
            var faixa = new StreamGeometry();
            using (var g = faixa.Open())
            {
                g.BeginFigure(new Point(X(HoraInicial), Y(p.NormalMaximo[(int)HoraInicial])), true, true);
                for (var hr = (int)HoraInicial + 1; hr <= (int)HoraFinal; hr++) g.LineTo(new Point(X(hr), Y(p.NormalMaximo[hr])), true, false);
                for (var hr = (int)HoraFinal; hr >= (int)HoraInicial; hr--) g.LineTo(new Point(X(hr), Y(p.NormalMinimo[hr])), true, false);
            }
            faixa.Freeze();
            var cor = (primaria as SolidColorBrush)?.Color ?? Colors.DodgerBlue;
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(0x26, cor.R, cor.G, cor.B)), null, faixa);
            var media = new Pen(suave, 1) { DashStyle = DashStyles.Dash };
            for (var hr = (int)HoraInicial; hr < (int)HoraFinal; hr++)
                dc.DrawLine(media, new Point(X(hr), Y(p.NormalMedia[hr])), new Point(X(hr + 1), Y(p.NormalMedia[hr + 1])));
        }

        // A linha de hoje, até agora.
        var ate = Math.Min(p.HoraAgora, HoraFinal);
        var linha = new StreamGeometry();
        using (var g = linha.Open())
        {
            g.BeginFigure(new Point(X(HoraInicial), Y(0)), false, false);
            var anterior = 0L;
            foreach (var ponto in p.Pontos.Where(q => q.Hora >= HoraInicial && q.Hora <= HoraFinal))
            {
                g.LineTo(new Point(X(ponto.Hora), Y(anterior)), true, false);
                anterior += ponto.Centavos;
                g.LineTo(new Point(X(ponto.Hora), Y(anterior)), true, false);
            }
            g.LineTo(new Point(X(ate), Y(anterior)), true, false);
        }
        linha.Freeze();
        dc.DrawGeometry(null, new Pen(primaria, 2) { LineJoin = PenLineJoin.Round }, linha);

        // Cada venda é um ponto, maior quanto maior; o último pulsa.
        var maiorVenda = Math.Max(1, p.Pontos.Select(q => q.Centavos).DefaultIfEmpty(1).Max());
        var acum = 0L;
        for (var i = 0; i < p.Pontos.Count; i++)
        {
            var q = p.Pontos[i];
            acum += q.Centavos;
            if (q.Hora < HoraInicial || q.Hora > HoraFinal) continue;
            var raio = 3 + 4.5 * Math.Sqrt((double)q.Centavos / maiorVenda);
            var centro = new Point(X(q.Hora), Y(acum));
            if (i == p.Pontos.Count - 1)
                dc.DrawEllipse(null, new Pen(primaria, 1.5) { }, centro, raio + 2 + 7 * Fase, raio + 2 + 7 * Fase);
            dc.DrawEllipse(primaria, new Pen(Cor("CorPainel", Colors.White), 1.5), centro, raio, raio);
        }
    }
}
