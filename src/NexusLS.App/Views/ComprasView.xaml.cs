using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class ComprasView : UserControl
{
    public ComprasView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is not ComprasViewModel vm) return;
            vm.PedirMotivo = pergunta => DialogoMotivo.Pedir(Window.GetWindow(this), "Cancelar compra", pergunta);
            vm.EscolherXmlDaNota = () =>
            {
                var dialogo = new Microsoft.Win32.OpenFileDialog { Title = "Escolha o XML da nota do fornecedor", Filter = "Nota fiscal (XML)|*.xml|Todos os arquivos|*.*" };
                return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
            };
        };
        Loaded += (_, _) => CaixaProduto.Focus();
    }

    private void AoDarDoisCliques(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is ComprasViewModel vm && vm.AdicionarProdutoCommand.CanExecute(null))
            vm.AdicionarProdutoCommand.Execute(null);
    }
}
