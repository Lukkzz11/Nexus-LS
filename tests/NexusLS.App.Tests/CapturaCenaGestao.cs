using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusLS.App.Views;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>Renderiza quadros da cena da entrada da Gestão. Só desenha com NEXUSLS_PRINTS.</summary>
public sealed class CapturaCenaGestao
{
    [Fact]
    public void Cena_renderiza_quadros()
    {
        var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(dir)) return;
        Directory.CreateDirectory(dir);
        Capturador.Rodar(() =>
        {
            var cena = new CenaGestao();
            var fundo = new System.Windows.Controls.Border { Width = 600, Height = 520, Background = new SolidColorBrush(Color.FromRgb(0xE4, 0xF4, 0xEB)), Child = cena };
            fundo.Measure(new Size(600, 520)); fundo.Arrange(new Rect(0, 0, 600, 520)); fundo.UpdateLayout();
            for (var i = 0; i <= 50; i++)
            {
                cena.Quadro(i * 0.1);
                fundo.UpdateLayout();
                var img = new RenderTargetBitmap(600, 520, 96, 96, PixelFormats.Pbgra32);
                img.Render(fundo);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(img));
                using var f = File.Create(Path.Combine(dir, $"q{i:D2}.png"));
                png.Save(f);
            }
        });
    }
}
