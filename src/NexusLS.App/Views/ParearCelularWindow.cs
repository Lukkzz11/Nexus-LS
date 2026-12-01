using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZXing;
using ZXing.QrCode;
using NexusLS.Core.Sincronizacao.Operacional;

namespace NexusLS.App.Views;

/// <summary>Mostra o QR que o Nexus Mobile lê para achar a nuvem da loja (sem digitar endereço). Não leva senha.</summary>
public sealed class ParearCelularWindow : Window
{
    public ParearCelularWindow(ConfiguracaoOperacional configuracao)
    {
        Title = "Parear o celular";
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;

        var qr = new Image { Width = 300, Height = 300, Margin = new Thickness(0, 12, 0, 12), Source = Gerar(DadosDePareamento.Montar(configuracao), 300) };
        RenderOptions.SetBitmapScalingMode(qr, BitmapScalingMode.NearestNeighbor);
        Content = new StackPanel
        {
            Margin = new Thickness(28),
            Children =
            {
                new TextBlock { Text = "Parear o Nexus Mobile", FontSize = 20, FontWeight = FontWeights.SemiBold },
                new TextBlock { Text = "No celular, abra o Nexus Mobile e toque em \"Ler QR do Nexus\". Depois digite o e-mail e a senha do seu usuário.\nO código leva só o endereço da nuvem da loja, nunca a senha.",
                                TextWrapping = TextWrapping.Wrap, MaxWidth = 320, Margin = new Thickness(0, 8, 0, 0) },
                qr
            }
        };
    }

    /// <summary>Desenha o QR em branco e preto, com a margem silenciosa que os leitores exigem.</summary>
    public static BitmapSource Gerar(string texto, int lado)
    {
        var matriz = new QRCodeWriter().encode(texto, BarcodeFormat.QR_CODE, lado, lado,
            new Dictionary<EncodeHintType, object> { [EncodeHintType.MARGIN] = 2 });
        var pixels = new byte[matriz.Width * matriz.Height];
        for (var y = 0; y < matriz.Height; y++)
            for (var x = 0; x < matriz.Width; x++)
                pixels[y * matriz.Width + x] = matriz[x, y] ? (byte)0 : (byte)255;
        var imagem = BitmapSource.Create(matriz.Width, matriz.Height, 96, 96, PixelFormats.Gray8, null, pixels, matriz.Width);
        imagem.Freeze();
        return imagem;
    }
}
