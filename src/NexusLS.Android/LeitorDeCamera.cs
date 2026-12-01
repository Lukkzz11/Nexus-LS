using ZXing.Net.Maui;
using ZXing.Net.Maui.Controls;

namespace NexusLS.Android;

public static class LeitorDeCamera
{
    /// <summary>A visão da câmera que avisa ao ler o primeiro código (barras ou QR).</summary>
    public static View Criar(Action<string> aoLer)
    {
        var leitor = new CameraBarcodeReaderView
        {
            IsDetecting = true,
            Options = new BarcodeReaderOptions { Formats = BarcodeFormats.All, AutoRotate = true, Multiple = false }
        };
        leitor.BarcodesDetected += (_, e) =>
        {
            var primeiro = e.Results?.FirstOrDefault()?.Value;
            if (!string.IsNullOrWhiteSpace(primeiro)) MainThread.BeginInvokeOnMainThread(() => { leitor.IsDetecting = false; aoLer(primeiro); });
        };
        return leitor;
    }
}
