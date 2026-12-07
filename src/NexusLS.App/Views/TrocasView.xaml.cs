using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NexusLS.App.ViewModels;
using NexusLS.Core.Services;

namespace NexusLS.App.Views;

public partial class TrocasView : UserControl
{
    public TrocasView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (DataContext is TrocasViewModel vm)
            {
                vm.PedirMotivo = pergunta => DialogoMotivo.Pedir(Window.GetWindow(this), "Cancelar troca", pergunta);
                vm.MostrarDetalhe = detalhe => VendaDetalheWindow.Mostrar(Window.GetWindow(this), detalhe);
            }
            CaixaNumero.Focus();
        };
    }

    private void GradeVendas_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        // só abre quando o duplo clique foi numa linha (não no cabeçalho nem na barra de rolagem)
        if (e.OriginalSource is DependencyObject origem && ItemsControl.ContainerFromElement(GradeVendas, origem) is DataGridRow
            && DataContext is TrocasViewModel vm && vm.AbrirVendaCommand.CanExecute(null))
            vm.AbrirVendaCommand.Execute(null);
    }

    // Botões em cada linha das abas: escolhem a linha e usam o mesmo comando dos botões de antes.

    private void ReimprimirVale_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TrocasViewModel vm || (sender as FrameworkElement)?.DataContext is not SaldoVale vale) return;
        vm.ValeSelecionado = vale;
        vm.ReimprimirValeCommand.Execute(null);
    }

    private void ComprovanteTroca_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TrocasViewModel vm || (sender as FrameworkElement)?.DataContext is not ResumoDevolucao troca) return;
        vm.DevolucaoSelecionada = troca;
        vm.ReimprimirComprovanteCommand.Execute(null);
    }

    private void CancelarTroca_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TrocasViewModel vm || (sender as FrameworkElement)?.DataContext is not ResumoDevolucao troca) return;
        vm.DevolucaoSelecionada = troca;
        vm.CancelarTrocaCommand.Execute(null);
    }

    private void Defeito_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TrocasViewModel vm || sender is not FrameworkElement { DataContext: LinhaDefeito peca } botao) return;
        vm.DefeitoSelecionado = peca;
        var comando = (botao.Tag as string) switch
        {
            "etiqueta" => vm.ImprimirEtiquetaDefeitoCommand,
            "consertada" => vm.DefeitoConsertadoCommand,
            "fornecedor" => vm.DefeitoAoFornecedorCommand,
            _ => (System.Windows.Input.ICommand)vm.DefeitoDescartadoCommand,
        };
        comando.Execute(null);
    }
}
