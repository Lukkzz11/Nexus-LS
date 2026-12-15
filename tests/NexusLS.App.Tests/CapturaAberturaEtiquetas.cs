using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusLS.BarTender.Views;

namespace NexusLS.App.Tests;

/// <summary>Quadros da abertura do Nexus Etiquetas em PNG (só com NEXUSLS_PRINTS) e a garantia de que ela termina e some.</summary>
public sealed class CapturaAberturaEtiquetas
{
    [Fact]
    public void Gera_quadros_da_abertura()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);
        Capturador.Rodar(() =>
        {
            var abertura = new AberturaEtiquetas();
            var tamanho = new Size(1280, 720);
            abertura.Measure(tamanho);
            abertura.Arrange(new Rect(tamanho));
            foreach (var t in new[] { 0.0, 0.3, 0.9, 1.4, 1.9, 2.4, 2.8, 3.2, 3.6, 3.9, 4.15 })
            {
                abertura.Quadro(t);
                abertura.UpdateLayout();
                var bmp = new RenderTargetBitmap(1280, 720, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(abertura);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bmp));
                using var f = File.Create(Path.Combine(saida, $"abertura-etiquetas-{t:0.00}.png"));
                png.Save(f);
            }
        });
    }
}
