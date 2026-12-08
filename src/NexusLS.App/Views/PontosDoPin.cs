using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using NexusLS.App.Aparencia;

namespace NexusLS.App.Views;

/// <summary>
/// Os pontinhos do PIN (8.3): um por número (no mínimo 4), que enchem a cada dígito com um "pop". Fica dentro da
/// caixa do PIN, à direita, só para mostrar quantos números já foram digitados.
/// </summary>
public sealed class PontosDoPin : StackPanel
{
    public const int Minimo = 4;
    private int _cheios;

    public PontosDoPin()
    {
        Orientation = Orientation.Horizontal;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Center;
        Margin = new Thickness(0, 8, 14, 0);
        IsHitTestVisible = false;
        Mostrar(0);
    }

    public int Cheios => _cheios;

    /// <summary>Mostra <paramref name="quantos"/> pontinhos cheios; o que acabou de encher dá um pop.</summary>
    public void Mostrar(int quantos)
    {
        var total = Math.Max(Minimo, quantos);
        while (Children.Count < total) Children.Add(Ponto());
        while (Children.Count > total) Children.RemoveAt(Children.Count - 1);
        for (var i = 0; i < Children.Count; i++)
        {
            var p = (Ellipse)Children[i];
            var cheio = i < quantos;
            if (cheio) p.SetResourceReference(Shape.FillProperty, "CorPrimaria");
            else p.Fill = Brushes.Transparent;
            if (cheio && i >= _cheios && GerenciadorDeDesempenho.AnimacoesAtivas)
            {
                var s = (ScaleTransform)p.RenderTransform;
                var pop = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(220) };
                pop.KeyFrames.Add(new EasingDoubleKeyFrame(0.4, KeyTime.FromPercent(0)));
                pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.3, KeyTime.FromPercent(0.55), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                pop.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1)));
                s.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
                s.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
            }
        }
        _cheios = quantos;
    }

    /// <summary>PIN certo: os pontinhos ficam verdes (como na web aprovada), um instante antes de entrar.</summary>
    public void Acertou()
    {
        foreach (var p in Children.OfType<Ellipse>().Take(Math.Max(_cheios, 1)))
        {
            p.SetResourceReference(Shape.FillProperty, "CorPositivo");
            p.SetResourceReference(Shape.StrokeProperty, "CorPositivo");
        }
    }

    private static Ellipse Ponto()
    {
        var e = new Ellipse { Width = 10, Height = 10, Margin = new Thickness(3, 0, 3, 0), StrokeThickness = 1.5, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1) };
        e.SetResourceReference(Shape.StrokeProperty, "CorPrimaria");
        return e;
    }
}
