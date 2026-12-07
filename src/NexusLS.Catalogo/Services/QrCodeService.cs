using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZXing;
using ZXing.Common;

namespace NexusLS.Catalogo.Services;

/// <summary>Gera QR Codes nítidos (sem internet) via ZXing.Net e exporta qualquer visual WPF em PNG.</summary>
public static class QrCodeService
{
    public static BitmapSource GerarBitmap(string conteudo, int tamanhoPx = 280)
    {
        var texto = string.IsNullOrWhiteSpace(conteudo) ? "https://catalogo.minhaloja.com.br" : conteudo.Trim();
        var writer = new BarcodeWriterPixelData
        {
            Format = BarcodeFormat.QR_CODE,
            Options = new EncodingOptions
            {
                Width = tamanhoPx,
                Height = tamanhoPx,
                Margin = 1,
                PureBarcode = true
            }
        };

        var pixelData = writer.Write(texto);
        var bmp = BitmapSource.Create(
            pixelData.Width,
            pixelData.Height,
            96,
            96,
            PixelFormats.Bgra32,
            null,
            pixelData.Pixels,
            pixelData.Width * 4);
        bmp.Freeze();
        return bmp;
    }

    public static void SalvarPng(BitmapSource imagem, string caminhoArquivo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(caminhoArquivo)!);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(imagem));
        using var fs = File.Create(caminhoArquivo);
        encoder.Save(fs);
    }

    public static void ExportarVisualParaPng(FrameworkElement elemento, string caminhoArquivo, double dpi = 144)
    {
        var escala = dpi / 96.0;
        var largura = Math.Max(1, (int)Math.Ceiling(elemento.ActualWidth * escala));
        var altura = Math.Max(1, (int)Math.Ceiling(elemento.ActualHeight * escala));
        var rtb = new RenderTargetBitmap(largura, altura, dpi, dpi, PixelFormats.Pbgra32);
        rtb.Render(elemento);
        SalvarPng(rtb, caminhoArquivo);
    }
}
