using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class ClientesView : UserControl
{
    /// <summary>Ao digitar o CPF/CNPJ, os pontos, a barra e o traço entram sozinhos (o cursor fica no fim).</summary>
    private void Documento_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox caixa) return;
        var formatado = NexusLS.Core.Services.ValidadorDocumento.FormatarDigitando(caixa.Text);
        if (formatado == caixa.Text) return;
        caixa.Text = formatado;
        caixa.CaretIndex = formatado.Length;
    }

    public ClientesView()
    {
        InitializeComponent();

        // As caixas "Abrir" e "Salvar como" do Windows ficam na tela; o ViewModel só pede o caminho.
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is not ClientesViewModel vm) return;
            vm.Confirmar = texto => CaixaDeMensagem.Mostrar(Window.GetWindow(this), texto, "Clientes", MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
            vm.EscolherArquivoParaAbrir = () =>
            {
                var dialogo = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Escolha a planilha de clientes",
                    Filter = "Planilha CSV|*.csv;*.txt|Todos os arquivos|*.*"
                };
                return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
            };
            vm.ObterLoja = () => App.Servicos.Configuracao.ObterAsync();
            vm.ProblemaDoDrive = () =>
            {
                var g = App.Servicos.GoogleArmazem.Carregar();
                if (!g.Conectado) return "O Google não está conectado. Conecte em Configurações > Backup e nuvem.";
                return g.EnviarPdfs ? null : "O envio de PDFs ao Drive está desligado em Configurações > Backup e nuvem.";
            };
            vm.AbrirWhatsAppComPdf = (tel, msg, anexo) => WhatsAppWindow.Abrir(Window.GetWindow(this), tel, msg, anexo);
            vm.EscolherPdfParaSalvar = nome =>
            {
                var dialogo = new Microsoft.Win32.SaveFileDialog { FileName = nome, DefaultExt = ".pdf", Filter = "Documento PDF|*.pdf" };
                return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
            };
            vm.EscolherArquivoParaSalvar = nome =>
            {
                var dialogo = new Microsoft.Win32.SaveFileDialog { FileName = nome, DefaultExt = ".csv", Filter = "Planilha CSV (Excel)|*.csv|Relatório em PDF (padrão Nexus)|*.pdf" };
                return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
            };
        };
    }

    /// <summary>Dois cliques (ou Enter) num cliente da lista abrem a ficha grande por cima.</summary>
    private void ListaClientes_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject origem && System.Windows.Media.VisualTreeHelper.GetParent(origem) is not null
            && FindAncestor<System.Windows.Controls.DataGridRow>(origem) is not null && DataContext is ClientesViewModel vm)
            vm.AbrirFichaGrandeCommand.Execute(null);
    }

    private void ListaClientes_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter && DataContext is ClientesViewModel vm && vm.EstaEditando)
        {
            vm.AbrirFichaGrandeCommand.Execute(null);
            e.Handled = true;
        }
    }

    private static T? FindAncestor<T>(DependencyObject? o) where T : DependencyObject
    {
        while (o is not null && o is not T) o = o is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D ? System.Windows.Media.VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o);
        return o as T;
    }

    private void PdfDoCliente_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } botao) return;
        menu.PlacementTarget = botao;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
