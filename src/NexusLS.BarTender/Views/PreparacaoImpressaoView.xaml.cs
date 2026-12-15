using System.Windows.Controls;

namespace NexusLS.BarTender.Views;

public partial class PreparacaoImpressaoView : UserControl
{
    public PreparacaoImpressaoView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is System.ComponentModel.INotifyPropertyChanged velho) velho.PropertyChanged -= AoMudarPropriedade;
            if (e.NewValue is System.ComponentModel.INotifyPropertyChanged novo) novo.PropertyChanged += AoMudarPropriedade;
        };
    }

    /// <summary>8.7, "Impressora escolhida desligada": o aviso treme uma vez quando aparece.</summary>
    private void AoMudarPropriedade(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ViewModels.PreparacaoImpressaoViewModel.ImpressoraDesligada)) return;
        if (sender is not ViewModels.PreparacaoImpressaoViewModel { ImpressoraDesligada: true }) return;
        Dispatcher.BeginInvoke(() => EfeitosEtiquetas.Tremer(AvisoImpressoraDesligada), System.Windows.Threading.DispatcherPriority.Loaded);
    }
}
