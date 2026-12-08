using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class FabricaView : UserControl
{
    public FabricaView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is FabricaViewModel antigo) antigo.PropertyChanged -= Mudou;
            if (e.NewValue is FabricaViewModel novo)
            {
                novo.PropertyChanged += Mudou;
                novo.Confirmar = texto => CaixaDeMensagem.Mostrar(Window.GetWindow(this), texto, "Nexus LS", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
                AjustarColunas(novo);
            }
        };
    }

    private void Mudou(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FabricaViewModel.PainelOrdemAberto) && sender is FabricaViewModel vm) AjustarColunas(vm);
    }

    /// <summary>Como na web: com a ficha aberta, a coluna Responsável sai da lista para caber.</summary>
    private void AjustarColunas(FabricaViewModel vm) =>
        ColunaResponsavel.Visibility = vm.PainelOrdemAberto ? Visibility.Collapsed : Visibility.Visible;
}
