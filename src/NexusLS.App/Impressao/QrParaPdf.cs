using ZXing;
using ZXing.QrCode;

namespace NexusLS.App.Impressao;

/// <summary>O QR Code de um texto como matriz de módulos (sem margem), para os PDFs desenharem em vetor.</summary>
public static class QrParaPdf
{
    public static bool[,]? Matriz(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var m = new QRCodeWriter().encode(texto, BarcodeFormat.QR_CODE, 0, 0,
            new Dictionary<EncodeHintType, object> { [EncodeHintType.MARGIN] = 0 });
        var r = new bool[m.Height, m.Width];
        for (var y = 0; y < m.Height; y++)
            for (var x = 0; x < m.Width; x++) r[y, x] = m[x, y];
        return r;
    }
}
