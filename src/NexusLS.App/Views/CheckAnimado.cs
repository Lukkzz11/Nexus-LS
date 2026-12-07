using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace NexusLS.App.Views;

/// <summary>
/// O ✓ de "deu certo" (~0,8 s): um círculo surge com um pulinho, um anel se espalha em volta e o ✓ branco se
/// desenha por dentro, como um risco de caneta. Toca sozinho toda vez que fica visível (<see cref="AutoTocar"/>).
/// Com as animações do Windows desligadas, aparece pronto.
/// </summary>
public sealed class CheckAnimado : Viewbox
{
    public const double Duracao = 0.8;

    public static readonly DependencyProperty CorProperty = DependencyProperty.Register(
        nameof(Cor), typeof(Brush), typeof(CheckAnimado),
        new PropertyMetadata(new SolidColorBrush(Color.FromRgb(0x16, 0xA3, 0x4A)), (d, e) => ((CheckAnimado)d).AplicarCor()));

    /// <summary>Cor do círculo e do anel.</summary>
    public Brush Cor
    {
        get => (Brush)GetValue(CorProperty);
        set => SetValue(CorProperty, value);
    }

    /// <summary>Toca ao ficar visível. Desligado, quem usa chama <see cref="Tocar"/> ou <see cref="Quadro"/>.</summary>
    public bool AutoTocar { get; set; } = true;

    private readonly Ellipse _circulo, _anel;
    private readonly ScaleTransform _escalaCirculo = new(0, 0, 50, 50), _escalaAnel = new(1, 1, 50, 50);
    private readonly Path _marca;
    private readonly Stopwatch _relogio = new();
    private bool _rodando;

    public CheckAnimado()
    {
        Stretch = Stretch.Uniform;
        IsHitTestVisible = false;
        _anel = new Ellipse { Width = 100, Height = 100, StrokeThickness = 4, RenderTransform = _escalaAnel, Opacity = 0 };
        _circulo = new Ellipse { Width = 100, Height = 100, RenderTransform = _escalaCirculo };
        // O tracejado conta em espessuras do traço: o ✓ mede ~58 de 100, ou seja ~6,5 espessuras de 9.
        _marca = new Path
        {
            Data = Geometry.Parse("M30,52 L44,66 L71,38"), Stroke = Brushes.White, StrokeThickness = 9,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            StrokeDashArray = new DoubleCollection { 7, 7 }, StrokeDashOffset = 7,
        };
        // Margem em volta para o anel caber quando se espalha.
        Child = new Canvas { Width = 100, Height = 100, Margin = new Thickness(14), Children = { _anel, _circulo, _marca } };
        AplicarCor();
        Quadro(Duracao); // fora de uma tela de verdade (impressão, prints) fica o ✓ pronto; ao aparecer, recomeça do zero

        IsVisibleChanged += (_, e) =>
        {
            if (!AutoTocar) return;
            if ((bool)e.NewValue) Tocar(); else Parar();
        };
        Unloaded += (_, _) => Parar();
    }

    private void AplicarCor()
    {
        _circulo.Fill = Cor;
        _anel.Stroke = Cor;
    }

    public void Tocar()
    {
        if (!NexusLS.App.Aparencia.GerenciadorDeDesempenho.AnimacoesAtivas) { Quadro(Duracao); return; }
        Quadro(0);
        _relogio.Restart();
        if (_rodando) return;
        _rodando = true;
        CompositionTarget.Rendering += AoRenderizar;
    }

    private void Parar()
    {
        if (!_rodando) return;
        _rodando = false;
        CompositionTarget.Rendering -= AoRenderizar;
    }

    private void AoRenderizar(object? sender, EventArgs e)
    {
        var t = _relogio.Elapsed.TotalSeconds;
        Quadro(t);
        if (t >= Duracao) Parar();
    }

    /// <summary>Desenha o instante <paramref name="t"/> (em segundos) da animação.</summary>
    public void Quadro(double t)
    {
        var c = Animar.EaseOutBack(Animar.Fase(t, 0, 0.35));
        _escalaCirculo.ScaleX = _escalaCirculo.ScaleY = c;

        var a = Animar.Fase(t, 0.12, 0.6);
        _escalaAnel.ScaleX = _escalaAnel.ScaleY = 1 + 0.45 * Animar.EaseOut(a);
        _anel.Opacity = a is > 0 and < 1 ? 0.55 * (1 - a) : 0;

        var m = Animar.Fase(t, 0.22, 0.38);
        _marca.StrokeDashOffset = 7 * (1 - Animar.EaseOut(m));
        _marca.Opacity = m > 0 ? 1 : 0; // antes de começar, a ponta arredondada do traço apareceria como um pontinho
    }
}

/// <summary>Contas das animações feitas quadro a quadro.</summary>
internal static class Animar
{
    public static double Fase(double t, double inicio, double duracao) => Math.Clamp((t - inicio) / duracao, 0, 1);
    public static double EaseOut(double p) => 1 - Math.Pow(1 - p, 3);
    public static double EaseOutBack(double p)
    {
        const double c1 = 1.70158, c3 = c1 + 1;
        return 1 + c3 * Math.Pow(p - 1, 3) + c1 * Math.Pow(p - 1, 2);
    }
}
