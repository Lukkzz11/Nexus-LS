using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using NexusLS.App.Aparencia;

namespace NexusLS.App.Views;

/// <summary>
/// Os pontinhos do PIN (8.3): aparecem só quando a pessoa começa a digitar, um por número, e enchem com um "pop".
/// Ficam dentro da caixa do PIN, só para mostrar quantos números já foram digitados.
/// </summary>
public sealed class PontosDoPin : StackPanel
{
    public const int Minimo = 4;
    private int _cheios;

    /// <summary>Quantos pontinhos vazios ficam à mostra mesmo sem nada digitado. Zero: o campo começa limpo e os pontos surgem a cada dígito.</summary>
    public int Reservados { get; set; } = 0;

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
        var total = Math.Max(Reservados, quantos);
        while (Children.Count < total) Children.Add(Ponto());
        while (Children.Count > total) Children.RemoveAt(Children.Count - 1);
        for (var i = 0; i < Children.Count; i++)
        {
            var p = (Ellipse)Children[i];
            var cheio = i < quantos;
            if (cheio) p.SetResourceReference(Shape.FillProperty, "CorPrimaria");
            else p.Fill = Brushes.Transparent;
            // protótipo (animacoes2.html, PIN): o ponto cheio fica a 115%, chegando em 0,2 s com mola
            var s = (ScaleTransform)p.RenderTransform;
            var alvo = cheio ? 1.15 : 1;
            if (GerenciadorDeDesempenho.AnimacoesAtivas)
            {
                var vai = new DoubleAnimation(alvo, TimeSpan.FromMilliseconds(200)) { EasingFunction = new NexusLS.App.Aparencia.CurvaCss(0.3, 1.6, 0.5, 1) };
                s.BeginAnimation(ScaleTransform.ScaleXProperty, vai);
                s.BeginAnimation(ScaleTransform.ScaleYProperty, vai);
            }
            else
            {
                s.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                s.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                s.ScaleX = s.ScaleY = alvo;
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
