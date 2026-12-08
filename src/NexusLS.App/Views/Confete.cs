using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NexusLS.App.Aparencia;

namespace NexusLS.App.Views;

/// <summary>Confete de 1 s (8.4, meta batida): pedacinhos coloridos que sobem e caem. Não prende cliques nem trava o caixa.</summary>
public sealed class Confete : Adorner
{
    private static readonly Color[] Cores =
    {
        Color.FromRgb(0x25, 0x63, 0xEB), Color.FromRgb(0x16, 0xA3, 0x4A), Color.FromRgb(0xF5, 0x9E, 0x0B),
        Color.FromRgb(0xDC, 0x26, 0x26), Color.FromRgb(0x7C, 0x3A, 0xED),
    };

    public static readonly DependencyProperty TempoProperty = DependencyProperty.Register(
        nameof(Tempo), typeof(double), typeof(Confete), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly (double x, double vx, double vy, double giro, Brush cor)[] _pecas;

    public double Tempo { get => (double)GetValue(TempoProperty); set => SetValue(TempoProperty, value); }
    public const int Pecas = 46;
    public static readonly TimeSpan Duracao = TimeSpan.FromSeconds(1);

    private Confete(UIElement alvo) : base(alvo)
    {
        IsHitTestVisible = false;
        var r = new Random(7);
        _pecas = Enumerable.Range(0, Pecas).Select(_ =>
        {
            var b = new SolidColorBrush(Cores[r.Next(Cores.Length)]);
            b.Freeze();
            return (r.NextDouble(), (r.NextDouble() - 0.5) * 380, -(260 + r.NextDouble() * 320), r.NextDouble() * 540, (Brush)b);
        }).ToArray();
    }

    /// <summary>Solta o confete por cima do elemento. Devolve false com as animações desligadas.</summary>
    public static bool Soltar(FrameworkElement alvo)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas || AdornerLayer.GetAdornerLayer(alvo) is not { } camada) return false;
        var c = new Confete(alvo);
        camada.Add(c);
        var a = new DoubleAnimation(0, 1, Duracao);
        a.Completed += (_, _) => camada.Remove(c);
        c.BeginAnimation(TempoProperty, a);
        return true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = AdornedElement.RenderSize.Width;
        var h = AdornedElement.RenderSize.Height;
        var t = Tempo;
        const double gravidade = 900;
        foreach (var (x, vx, vy, giro, cor) in _pecas)
        {
            var seg = t * Duracao.TotalSeconds;
            var px = x * w + vx * seg;
            var py = h * 0.75 + vy * seg + 0.5 * gravidade * seg * seg;
            if (py > h + 20) continue;
            dc.PushOpacity(Math.Clamp(1.6 - t * 1.4, 0, 1));
            dc.PushTransform(new RotateTransform(giro * seg, px, py));
            dc.DrawRectangle(cor, null, new Rect(px - 4, py - 2.5, 8, 5));
            dc.Pop();
            dc.Pop();
        }
    }
}
