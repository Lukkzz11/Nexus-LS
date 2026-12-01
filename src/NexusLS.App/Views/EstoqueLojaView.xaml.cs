using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class EstoqueLojaView : UserControl
{
    private async void MesclarDuplicados_Click(object sender, RoutedEventArgs e)
    {
        await new MesclarDuplicadosWindow(App.Servicos.Mescla) { Owner = Window.GetWindow(this) }.MostrarAsync();
        if (DataContext is EstoqueLojaViewModel vm) await vm.AtualizarListaAsync();
    }

    /// <summary>O botão "Mais" abre o próprio menu logo abaixo dele.</summary>
    private void Mais_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } botao) return;
        menu.PlacementTarget = botao;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    public EstoqueLojaView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is not EstoqueLojaViewModel vm) return;
            // Caixas de janela ficam aqui na View, não no ViewModel.
            vm.AbrirSeletorSemBaixa = produtos => new SeletorSemBaixaWindow(produtos) { Owner = Window.GetWindow(this) }.ShowDialog();
            vm.AbrirDefeitos = (trocas, produtos, produto) => new DefeitosEstoqueWindow(trocas, produtos, produto) { Owner = Window.GetWindow(this) }.ShowDialog();
            vm.AbrirNovoProduto =(produtos, estoque, margem, minimo, sobra) =>
            {
                var janela = new NovoProdutoWindow(produtos, estoque, margem, minimo, sobra) { Owner = Window.GetWindow(this) };
                janela.ShowDialog();
                return janela.Criado;
            };
            vm.EscolherArquivoParaAbrir = () =>
            {
                var dialogo = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Escolha a planilha de produtos",
                    Filter = "Planilha CSV|*.csv;*.txt|Todos os arquivos|*.*"
                };
                return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
            };
            vm.EscolherArquivoParaSalvar = nome =>
            {
                var dialogo = new Microsoft.Win32.SaveFileDialog { FileName = nome, DefaultExt = ".csv", Filter = "Planilha CSV (Excel)|*.csv|Relatório em PDF (padrão Nexus)|*.pdf" };
                return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
            };
            vm.EscolherFoto = () =>
            {
                var dialogo = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Escolha a foto do produto",
                    Filter = "Imagens|*.jpg;*.jpeg;*.png;*.bmp;*.gif|Todos os arquivos|*.*"
                };
                return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
            };
            vm.ConfirmarImportacao = texto =>
                MessageBox.Show(Window.GetWindow(this), texto, "Importar produtos", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
            vm.Confirmar = texto =>
                MessageBox.Show(Window.GetWindow(this), texto, "Estoque da loja", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
            vm.InformarImportacao = texto =>
                MessageBox.Show(Window.GetWindow(this), texto, "Importar produtos", MessageBoxButton.OK, MessageBoxImage.Information);
        };
    }
}
