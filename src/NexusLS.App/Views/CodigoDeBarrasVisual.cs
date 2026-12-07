using System.Windows;
using System.Windows.Media;
using NexusLS.Core.Etiquetas;

namespace NexusLS.App.Views;

/// <summary>Desenha o código de barras (Code 128) do produto na tela, como na web aprovada. Só para ver; a etiqueta tem o próprio desenho.</summary>
public class CodigoDeBarrasVisual : FrameworkElement
{
    public static readonly DependencyProperty CodigoProperty = DependencyProperty.Register(nameof(Codigo), typeof(string), typeof(CodigoDeBarrasVisual),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty CorProperty = DependencyProperty.Register(nameof(Cor), typeof(Brush), typeof(CodigoDeBarrasVisual),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    public string Codigo { get => (string)GetValue(CodigoProperty); set => SetValue(CodigoProperty, value); }
    public Brush Cor { get => (Brush)GetValue(CorProperty); set => SetValue(CorProperty, value); }

    private IReadOnlyList<bool> Modulos() => Code128.PodeCodificar(Codigo) ? Code128.Modulos(Codigo) : Array.Empty<bool>();

    protected override Size MeasureOverride(Size disponivel) =>
        new(Modulos().Count, double.IsInfinity(disponivel.Height) ? 26 : Math.Min(26, disponivel.Height));

    protected override void OnRender(DrawingContext dc)
    {
        var modulos = Modulos();
        for (var i = 0; i < modulos.Count;)
        {
            if (!modulos[i]) { i++; continue; }
            var fim = i;
            while (fim < modulos.Count && modulos[fim]) fim++;
            dc.DrawRectangle(Cor, null, new Rect(i, 0, fim - i, ActualHeight));
            i = fim;
        }
    }
}
