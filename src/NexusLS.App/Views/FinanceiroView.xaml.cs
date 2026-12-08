using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class FinanceiroView : UserControl
{
    public FinanceiroView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is not FinanceiroViewModel vm) return;
            // Caixas de janela ficam aqui na View, não no ViewModel.
            vm.EscolherArquivoParaSalvar = nome =>
            {
                var dialogo = new Microsoft.Win32.SaveFileDialog { FileName = nome, DefaultExt = ".csv", Filter = "Planilha CSV (Excel)|*.csv|Relatório em PDF (padrão Nexus)|*.pdf" };
                return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
            };
            vm.Confirmar = texto =>
                CaixaDeMensagem.Mostrar(Window.GetWindow(this), texto, "Financeiro", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
            vm.PedirMotivo = pergunta => DialogoMotivo.Pedir(Window.GetWindow(this), "Cancelar conta", pergunta);
            vm.PedirPagamento = conta => DialogoPagamento.Pedir(Window.GetWindow(this), conta, vm.Formas, DateTime.Today);
            vm.AnimarContaPaga = async conta =>
                ListaContas.ItemContainerGenerator.ContainerFromItem(conta) is FrameworkElement linha
                    ? await NexusLS.App.Aparencia.Movimentos.RiscarESumirAsync(linha)
                    : null;
        };
    }
}
