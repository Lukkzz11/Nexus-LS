using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using NexusLS.App.Aparencia;

namespace NexusLS.App.Views;

/// <summary>
/// Cadeado desenhado em partes (corpo e alça), no traço dos ícones do Nexus. Usado na entrada da Gestão (8.7):
/// ao acertar o PIN a alça sobe e gira, o cadeado "abre" e só então a Gestão entra.
/// </summary>
public sealed class Cadeado : Viewbox
{
    private readonly Path _alca;
    private readonly TranslateTransform _sobe = new();
    private readonly RotateTransform _gira = new(0, 16, 11);

    public Cadeado()
    {
        Width = 30;
        Height = 30;
        var tela = new Canvas { Width = 24, Height = 24 };
        var corpo = new Rectangle { Width = 16, Height = 11, RadiusX = 2.5, RadiusY = 2.5, StrokeThickness = 2, Fill = Brushes.Transparent };
        Canvas.SetLeft(corpo, 4);
        Canvas.SetTop(corpo, 11);
        _alca = new Path
        {
            Data = Geometry.Parse("M 8,11 V 7.5 A 4,4 0 0 1 16,7.5 V 11"),
            StrokeThickness = 2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            RenderTransform = new TransformGroup { Children = { _gira, _sobe } }
        };
        var furo = new Line { X1 = 12, Y1 = 15, X2 = 12, Y2 = 18, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        foreach (var s in new Shape[] { corpo, _alca, furo }) s.SetResourceReference(Shape.StrokeProperty, "CorPrimaria");
        tela.Children.Add(_alca);
        tela.Children.Add(corpo);
        tela.Children.Add(furo);
        Child = tela;
    }

    /// <summary>Quanto a alça subiu (0 fechado, -4 aberto).</summary>
    public double Alca => _sobe.Y;

    /// <summary>A alça sobe e gira para o lado (350 ms). Sem animações, fica aberta na hora.</summary>
    public void Abrir()
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas)
        {
            _sobe.Y = -4;
            _gira.Angle = 28;
            return;
        }
        // protótipo (animacoes-detalhes.html): sobe 4 px e gira 28° juntos, 0,35 s com mola
        var dur = TimeSpan.FromMilliseconds(350);
        var suave = new NexusLS.App.Aparencia.CurvaCss(0.3, 1.5, 0.5, 1);
        _sobe.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-4, dur) { EasingFunction = suave });
        _gira.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(28, dur) { EasingFunction = suave });
    }
}
