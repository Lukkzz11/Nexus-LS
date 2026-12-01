using System.Windows.Media.Imaging;
using NexusLS.App.Views;
using NexusLS.Core.Sincronizacao.Operacional;
using ZXing;
using ZXing.Common;

namespace NexusLS.App.Tests;

public class ParearCelularTests
{
    [Fact]
    public void O_qr_desenhado_e_lido_de_volta_com_os_mesmos_dados()
    {
        var texto = DadosDePareamento.Montar(new ConfiguracaoOperacional { ProjectId = "minha-loja-1a2b3", ApiKey = "AIzaChavePublica", LojaId = "loja-1" });
        BitmapSource img = ParearCelularWindow.Gerar(texto, 300);
        var pixels = new byte[img.PixelWidth * img.PixelHeight];
        img.CopyPixels(pixels, img.PixelWidth, 0);

        var leitura = new BarcodeReaderGeneric().Decode(new RGBLuminanceSource(pixels, img.PixelWidth, img.PixelHeight, RGBLuminanceSource.BitmapFormat.Gray8));
        Assert.NotNull(leitura);
        Assert.Equal("minha-loja-1a2b3", DadosDePareamento.Ler(leitura!.Text)!.ProjectId);
    }
}
