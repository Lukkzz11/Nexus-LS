using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class PlanilhasView : UserControl
{
    public PlanilhasView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is not PlanilhasViewModel vm) return;
            vm.EscolherArquivoParaSalvar = nome =>
            {
                var dialogo = new Microsoft.Win32.SaveFileDialog { FileName = nome, DefaultExt = ".csv", Filter = "Planilha CSV (Excel)|*.csv" };
                return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
            };
            vm.EscolherArquivoParaAbrir = () =>
            {
                var dialogo = new Microsoft.Win32.OpenFileDialog { Title = "Escolha a planilha de contagem", Filter = "Planilha CSV|*.csv;*.txt|Todos os arquivos|*.*" };
                return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
            };
            vm.Confirmar = texto =>
                CaixaDeMensagem.Mostrar(Window.GetWindow(this), texto, "Contagem de estoque", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
            vm.Informar = texto =>
                CaixaDeMensagem.Mostrar(Window.GetWindow(this), texto, "Contagem de estoque", MessageBoxButton.OK, MessageBoxImage.Information);
        };
    }
}
