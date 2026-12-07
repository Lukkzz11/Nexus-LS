using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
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

    private EstoqueLojaViewModel? Vm => DataContext as EstoqueLojaViewModel;

    /// <summary>Clique no número da grade na lista: abre o produto já no ajuste daquele tamanho.</summary>
    private void ChipTamanho_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LinhaEstoque linha, DataContext: TamanhoNaLista tam } || Vm is not { } vm) return;
        vm.AbrirTamanho(linha, tam.Tamanho);
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => { CaixaQtdAjuste.Focus(); CaixaQtdAjuste.SelectAll(); });
        e.Handled = true;
    }

    /// <summary>Botão do problema no painel: gera o código, leva ao custo ou abre as peças com defeito.</summary>
    private void Problema_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string acao } || Vm is not { } vm) return;
        switch (acao)
        {
            case "codigo":
                vm.GerarCodigoBarrasCommand.Execute(null);
                break;
            case "custo":
                vm.AbaPainel = 0;
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => { CaixaCusto.BringIntoView(); CaixaCusto.Focus(); });
                break;
            case "defeito":
                vm.VerDefeitosCommand.Execute(null);
                break;
        }
    }

    /// <summary>
    /// Com o painel aberto a lista fica mais estreita: some a grade e o custo/margem (como na web).
    /// Tela estreita também esconde custo e margem.
    /// </summary>
    private void AjustarColunas()
    {
        var aberto = Vm?.PainelAberto == true;
        var largura = ActualWidth;
        Corpo.ColumnDefinitions[1].Width = new GridLength(aberto ? 14 : 0);
        Corpo.ColumnDefinitions[2].Width = new GridLength(aberto ? (largura >= 1250 ? 460 : 400) : 0);
        var semCusto = aberto || (largura > 0 && largura < 1150);
        ColGrade.Visibility = aberto ? Visibility.Collapsed : Visibility.Visible;
        ColCusto.Visibility = ColMargem.Visibility = semCusto ? Visibility.Collapsed : Visibility.Visible;
        RodapeCustoTexto.Visibility = semCusto ? Visibility.Collapsed : Visibility.Visible;
        CampoBusca.Width = Math.Clamp(largura - 760, 220, 520);
    }

    /// <summary>O rodapé dos totais acompanha a largura de cada coluna da lista.</summary>
    private void SincronizarRodape(object? sender, EventArgs e)
    {
        for (var i = 0; i < Lista.Columns.Count && i < Rodape.ColumnDefinitions.Count; i++)
        {
            var col = Lista.Columns[i];
            var w = col.Visibility == Visibility.Visible ? col.ActualWidth : 0;
            if (Math.Abs(Rodape.ColumnDefinitions[i].Width.Value - w) > 0.5 || !Rodape.ColumnDefinitions[i].Width.IsAbsolute)
                Rodape.ColumnDefinitions[i].Width = new GridLength(w);
        }
    }

    private void AoMudarVm(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EstoqueLojaViewModel.PainelAberto)) AjustarColunas();
    }

    public EstoqueLojaView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => AjustarColunas();
        Lista.LayoutUpdated += SincronizarRodape;
        Loaded += (_, _) => AjustarColunas();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is EstoqueLojaViewModel antigo) antigo.PropertyChanged -= AoMudarVm;
            if (e.NewValue is not EstoqueLojaViewModel vm) return;
            vm.PropertyChanged += AoMudarVm;
            AjustarColunas();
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
