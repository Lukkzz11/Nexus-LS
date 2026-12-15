using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZXing;
using ZXing.QrCode;
using NexusLS.Core.Sincronizacao.Operacional;

namespace NexusLS.App.Views;

/// <summary>Mostra o QR que o Nexus Mobile lê para achar a nuvem da loja (sem digitar endereço). Só leva o login se o dono gerar o QR com e-mail e senha.</summary>
public sealed class ParearCelularWindow : Window
{
    public ParearCelularWindow(string codigo)
    {
        Title = "Parear o celular";
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;

        var qr = new Image { Width = 300, Height = 300, Margin = new Thickness(0, 12, 0, 12), Source = Gerar(codigo, 300) };
        RenderOptions.SetBitmapScalingMode(qr, BitmapScalingMode.NearestNeighbor);

        var email = new TextBox { Margin = new Thickness(0, 2, 0, 8), Padding = new Thickness(6, 4, 6, 4) };
        var senha = new PasswordBox { Margin = new Thickness(0, 2, 0, 8), Padding = new Thickness(6, 4, 6, 4) };
        var aviso = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 320, Foreground = Brushes.DimGray, Margin = new Thickness(0, 6, 0, 0) };
        var botao = new Button { Content = "Gerar QR que entra sozinho", Padding = new Thickness(14, 7, 14, 7), HorizontalAlignment = HorizontalAlignment.Left };
        botao.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(email.Text) || string.IsNullOrEmpty(senha.Password))
            {
                aviso.Text = "Digite o e-mail e a senha do usuário do ERP.";
                return;
            }
            qr.Source = Gerar(DadosDePareamento.AcrescentarLogin(codigo, email.Text, senha.Password), 300);
            aviso.Text = "Pronto: este QR leva o login. No celular, toque em \"Ler QR\" e ele entra sozinho. Não mostre este QR para ninguém e feche esta janela depois.";
        };

        Content = new StackPanel
        {
            Margin = new Thickness(28),
            Children =
            {
                new TextBlock { Text = "Parear o Nexus Mobile", FontSize = 20, FontWeight = FontWeights.SemiBold },
                new TextBlock { Text = "No celular, abra o Nexus Mobile e toque em \"Ler QR do Nexus\". Este QR leva só o endereço do Firebase da loja; o celular só consulta.\nPara o celular entrar sozinho, sem digitar nada, preencha o login abaixo uma vez e gere o QR.",
                                TextWrapping = TextWrapping.Wrap, MaxWidth = 320, Margin = new Thickness(0, 8, 0, 8) },
                new TextBlock { Text = "E-mail do usuário", FontWeight = FontWeights.SemiBold }, email,
                new TextBlock { Text = "Senha", FontWeight = FontWeights.SemiBold }, senha,
                botao, aviso,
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
