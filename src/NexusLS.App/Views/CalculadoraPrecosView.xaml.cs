using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class CalculadoraPrecosView : UserControl
{
    public CalculadoraPrecosView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is CalculadoraPrecosViewModel vm)
                vm.Confirmar = texto =>
                    CaixaDeMensagem.Mostrar(Window.GetWindow(this), texto, "Calculadora de preços", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        };
    }

    private void CopiarPreco_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not CalculadoraPrecosViewModel { PrecoOk: true } vm) return;
        try { Clipboard.SetText(vm.PrecoSugeridoTexto); } catch (System.Runtime.InteropServices.COMException) { /* área de transferência ocupada */ }
    }
}
