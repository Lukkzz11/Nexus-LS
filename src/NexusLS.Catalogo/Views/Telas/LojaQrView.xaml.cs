using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using NexusLS.Catalogo.Services;

namespace NexusLS.Catalogo.Views.Telas;

public partial class LojaQrView : UserControl
{
    public LojaQrView() => InitializeComponent();

    private void AoSalvarPlacaPng(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "Imagem PNG (*.png)|*.png",
            FileName = $"placa-balcao-qrcode-{DateTime.Now:yyyyMMdd}.png"
        };
        if (dlg.ShowDialog() != true) return;
        QrCodeService.ExportarVisualParaPng(PlacaBalcao, dlg.FileName, 216);
        MessageBox.Show("Placa de balcão salva em PNG!", "Nexus Catálogo", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void AoImprimirPlaca(object sender, RoutedEventArgs e)
    {
        var dlg = new PrintDialog();
        if (dlg.ShowDialog() != true) return;
        dlg.PrintVisual(PlacaBalcao, "Placa de Balcão QR Code - Nexus Catálogo");
    }
}
