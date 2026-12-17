using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class DocumentosCelularView : UserControl
{
    private readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromSeconds(4) };

    public DocumentosCelularView()
    {
        InitializeComponent();
        // Documento que acabou de chegar do celular aparece na lista sozinho.
        _relogio.Tick += (_, _) => (DataContext as DocumentosCelularViewModel)?.Atualizar();
    }

    private void AoCarregar(object sender, RoutedEventArgs e) => _relogio.Start();

    private void AoDescarregar(object sender, RoutedEventArgs e) => _relogio.Stop();
}
