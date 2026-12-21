using System.Windows;
using System.Windows.Media.Animation;

namespace NexusLS.App.Aparencia;

/// <summary>
/// A mesma curva do <c>cubic-bezier(x1,y1,x2,y2)</c> do CSS, para as animações do app andarem igual aos protótipos da web
/// (as com "mola", como (.3,1.5,.5,1), passam um pouco do ponto e voltam).
/// </summary>
public sealed class CurvaCss : EasingFunctionBase
{
    private readonly double _x1, _y1, _x2, _y2;

    public CurvaCss(double x1, double y1, double x2, double y2)
    {
        _x1 = x1; _y1 = y1; _x2 = x2; _y2 = y2;
        EasingMode = EasingMode.EaseIn; // a curva já é a do CSS; não espelhar
    }

    public static new CurvaCss Ease => new(0.25, 0.1, 0.25, 1);
    public static CurvaCss Linear => new(0, 0, 1, 1);

    private static double B(double a, double b, double s) => 3 * a * (1 - s) * (1 - s) * s + 3 * b * (1 - s) * s * s + s * s * s;
    private static double D(double a, double b, double s) => 3 * a * (1 - s) * (1 - s) + 6 * (b - a) * (1 - s) * s + 3 * (1 - b) * s * s;

    protected override double EaseInCore(double t)
    {
        if (t <= 0) return 0;
        if (t >= 1) return 1;
        // acha s com x(s) = t (Newton, e bisseção se precisar)
        var s = t;
        for (var i = 0; i < 8; i++)
        {
            var dx = B(_x1, _x2, s) - t;
            if (Math.Abs(dx) < 1e-6) return B(_y1, _y2, s);
            var d = D(_x1, _x2, s);
            if (Math.Abs(d) < 1e-6) break;
            s -= dx / d;
        }
        double lo = 0, hi = 1;
        s = t;
        for (var i = 0; i < 30; i++)
        {
            var x = B(_x1, _x2, s);
            if (Math.Abs(x - t) < 1e-6) break;
            if (x < t) lo = s; else hi = s;
            s = (lo + hi) / 2;
        }
        return B(_y1, _y2, s);
    }

    protected override Freezable CreateInstanceCore() => new CurvaCss(_x1, _y1, _x2, _y2);
}
