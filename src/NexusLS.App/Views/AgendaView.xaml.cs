using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class AgendaView : UserControl
{
    public AgendaView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is AgendaViewModel antigo) antigo.CompromissoCriado -= AoCriar;
            if (e.NewValue is AgendaViewModel vm)
            {
                vm.Confirmar = texto =>
                    CaixaDeMensagem.Mostrar(Window.GetWindow(this), texto, "Agenda", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
                vm.CompromissoCriado += AoCriar;
            }
        };
    }

    /// <summary>O compromisso novo entra no dia com um "pop" (8.3).</summary>
    private void AoCriar(int id) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
    {
        foreach (var item in ListaCompromissos.Items)
            if (item is LinhaCompromisso { } linha && linha.Id == id
                && ListaCompromissos.ItemContainerGenerator.ContainerFromItem(item) is FrameworkElement el)
                NexusLS.App.Aparencia.Movimentos.Pop(el);
    });
}
