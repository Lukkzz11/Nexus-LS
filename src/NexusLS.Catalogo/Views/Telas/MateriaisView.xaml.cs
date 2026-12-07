using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using NexusLS.Catalogo.Services;

namespace NexusLS.Catalogo.Views.Telas;

public partial class MateriaisView : UserControl
{
    public MateriaisView() => InitializeComponent();

    private void AoExportarArtePng(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "Imagem PNG (*.png)|*.png",
            FileName = $"card-catalogo-{DateTime.Now:yyyyMMdd-HHmm}.png"
        };
        if (dlg.ShowDialog() != true) return;
        QrCodeService.ExportarVisualParaPng(CardArte, dlg.FileName, 216);
        MessageBox.Show("Arte exportada em PNG com sucesso!", "Nexus Catálogo", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void AoImprimirPdf(object sender, RoutedEventArgs e)
    {
        var dlg = new PrintDialog();
        if (dlg.ShowDialog() != true) return;
        dlg.PrintVisual(FolhaPdf, "Catálogo Nexus PDF");
    }
}
