using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class FuncionariosView : UserControl
{
    public FuncionariosView()
    {
        InitializeComponent();

        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is FuncionariosViewModel antigo) antigo.PedirAbrirFormulario -= AbrirFormulario;
            if (e.NewValue is FuncionariosViewModel vm)
            {
                vm.PedirAbrirFormulario += AbrirFormulario;
                vm.EscolherArquivoParaSalvar = nome =>
                {
                    var dialogo = new Microsoft.Win32.SaveFileDialog { FileName = nome, DefaultExt = ".csv", Filter = "Planilha CSV (Excel)|*.csv|Relatório em PDF (padrão Nexus)|*.pdf" };
                    return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
                };
                vm.ObterLoja = () => App.Servicos.Configuracao.ObterAsync();
                vm.CalcularComissoes = (de, ate) => App.Servicos.Comissoes.CalcularAsync(de, ate, App.Servicos.Seguranca.Carregar());
                vm.EscolherPdfParaSalvar = nome =>
                {
                    var dialogo = new Microsoft.Win32.SaveFileDialog { FileName = nome, DefaultExt = ".pdf", Filter = "Documento PDF|*.pdf" };
                    return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
                };
                vm.Avisar = (titulo, texto) => CaixaDeMensagem.Mostrar(Window.GetWindow(this), texto, titulo, MessageBoxButton.OK, MessageBoxImage.Information);
            }
        };
    }

    private void AbrirFormulario()
    {
        if (DataContext is FuncionariosViewModel vm) FuncionarioFormWindow.Abrir(Window.GetWindow(this), vm);
    }

    private void PdfDoFuncionario_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } botao) return;
        menu.PlacementTarget = botao;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
