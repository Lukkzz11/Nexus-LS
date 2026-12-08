using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class RelatoriosView : UserControl
{
    public RelatoriosView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (DataContext is RelatoriosViewModel vm)
            {
                vm.EscolherArquivoParaSalvar = SalvarComo;
                vm.ObterLoja = () => App.Servicos.Configuracao.ObterAsync();
                vm.EscolherPdfParaSalvar = nome =>
                {
                    var dialogo = new Microsoft.Win32.SaveFileDialog { FileName = nome, DefaultExt = ".pdf", Filter = "Documento PDF|*.pdf" };
                    return dialogo.ShowDialog(System.Windows.Window.GetWindow(this)) == true ? dialogo.FileName : null;
                };
            }
        };
    }

    /// <summary>A caixa "Salvar como" do Windows. Devolve o caminho escolhido ou nulo se cancelou.</summary>
    private string? SalvarComo(string nomeSugerido)
    {
        var dialogo = new Microsoft.Win32.SaveFileDialog
        {
            FileName = nomeSugerido,
            DefaultExt = ".csv",
            Filter = "Planilha CSV (Excel)|*.csv|Relatório em PDF (padrão Nexus)|*.pdf"
        };
        return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
    }
}
