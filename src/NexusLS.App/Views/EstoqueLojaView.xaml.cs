using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class EstoqueLojaView : UserControl
{
    /// <summary>Confere a grade de cada referência com a tabela do Lucas; mostra o que mudaria e só aplica se a pessoa confirmar.</summary>
    private async void CorrigirTamanhos_Click(object sender, RoutedEventArgs e)
    {
        var dono = Window.GetWindow(this);
        try
        {
            var plano = await NexusLS.Core.Services.CorrecaoDeTamanhos.PlanejarAsync(App.Servicos.FabricaBanco);
            var linhas = new List<string>();
            foreach (var a in plano.Ajustes.Take(25))
            {
                var partes = new List<string>();
                if (a.Adicionar.Count > 0) partes.Add("entra " + string.Join(", ", a.Adicionar));
                if (a.Remover.Count > 0) partes.Add("sai " + string.Join(", ", a.Remover));
                if (a.Presos.Count > 0) partes.Add("fica (tem estoque) " + string.Join(", ", a.Presos));
                linhas.Add($"• {a.Referencia} {a.Nome}: " + string.Join("; ", partes));
            }
            if (plano.Ajustes.Count > 25) linhas.Add($"… e mais {plano.Ajustes.Count - 25}.");
            var texto = plano.Ajustes.Count == 0 ? "Todas as referências da tabela já estão com os tamanhos certos." : string.Join("\n", linhas);
            texto += $"\n\nJá certos: {plano.JaCertos}.";
            if (plano.SemProduto.Count > 0) texto += "\nSem produto cadastrado: " + string.Join(", ", plano.SemProduto) + ".";
            texto += "\nPara criar (preço depois): " + string.Join("; ", NexusLS.Core.Services.CorrecaoDeTamanhos.ParaCriar) + ".";
            var temMudanca = plano.Ajustes.Any(x => x.Adicionar.Count > 0 || x.Remover.Count > 0);
            if (!temMudanca) { CaixaDeMensagem.Mostrar(dono, texto, "Corrigir tamanhos", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            if (CaixaDeMensagem.Mostrar(dono, texto + "\n\nCorrigir agora?", "Corrigir tamanhos", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var (add, rem) = await NexusLS.Core.Services.CorrecaoDeTamanhos.AplicarAsync(App.Servicos.FabricaBanco, App.Servicos.Produtos, plano);
            Avisos.Mostrar(TipoAviso.Sucesso, $"Tamanhos corrigidos: {add} entraram, {rem} saíram.", dono);
            if (DataContext is EstoqueLojaViewModel vm) await vm.AtualizarListaAsync();
        }
        catch (Exception erro) when (erro is not OutOfMemoryException)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Falha("corrigir tamanhos pela tabela", erro);
            Avisos.Mostrar(TipoAviso.Erro, "Não consegui corrigir os tamanhos: " + erro.Message, dono);
        }
    }

    private async void MesclarDuplicados_Click(object sender, RoutedEventArgs e)
    {
        await new MesclarDuplicadosWindow(App.Servicos.Mescla) { Owner = Window.GetWindow(this) }.MostrarAsync();
        if (DataContext is EstoqueLojaViewModel vm) await vm.AtualizarListaAsync();
    }

    /// <summary>O botão "Filtros" abre o painel de filtros por valor logo abaixo dele.</summary>
    private void FiltrosDeValor_Click(object sender, RoutedEventArgs e) => PopFiltrosDeValor.IsOpen = true;

    /// <summary>"Sincronizar": envia o que foi feito aqui e traz o que mudou na nuvem (só aparece com a nuvem ligada).</summary>
    private async void Sincronizar_Click(object sender, RoutedEventArgs e)
    {
        BotaoSincronizar.IsEnabled = false;
        try { await SincronizarNuvem.ExecutarAsync(Window.GetWindow(this)); }
        finally { BotaoSincronizar.IsEnabled = true; }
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

    /// <summary>
    /// Ajuste salvo (8.3): a linha do produto na lista e a do tamanho no painel piscam verde, e a quantidade do tamanho
    /// conta do valor antigo até o novo.
    /// </summary>
    private void AoAjustar(string tamanho, int antes, int agora) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
    {
        var verde = NexusLS.App.Aparencia.Movimentos.Verde;
        if (Lista.SelectedItem is { } item && Lista.ItemContainerGenerator.ContainerFromItem(item) is FrameworkElement linha)
            NexusLS.App.Aparencia.Movimentos.Piscar(linha, verde, TimeSpan.FromMilliseconds(900), forte: false);
        foreach (var t in GradeTamanhos.Items)
        {
            if (t is not TamanhoFicha { } ficha || ficha.Nome != tamanho) continue;
            if (GradeTamanhos.ItemContainerGenerator.ContainerFromItem(t) is not FrameworkElement linhaTam) break;
            NexusLS.App.Aparencia.Movimentos.Piscar(linhaTam, verde, TimeSpan.FromMilliseconds(900), forte: false);
            if (Descendente<TextBlock>(linhaTam, b => System.Windows.Automation.AutomationProperties.GetName(b) == "Quantidade em estoque") is { } numero
                && NexusLS.App.Aparencia.GerenciadorDeDesempenho.AnimacoesAtivas
                && NexusLS.App.Aparencia.Painel.Quadros(agora.ToString(), antes.ToString(), TimeSpan.FromMilliseconds(600)) is { } conta)
                numero.BeginAnimation(TextBlock.TextProperty, conta);
            break;
        }
    });

    private static T? Descendente<T>(DependencyObject raiz, Func<T, bool> condicao) where T : DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = System.Windows.Media.VisualTreeHelper.GetChild(raiz, i);
            if (filho is T t && condicao(t)) return t;
            if (Descendente(filho, condicao) is { } achou) return achou;
        }
        return null;
    }

    public EstoqueLojaView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => AjustarColunas();
        Lista.LayoutUpdated += SincronizarRodape;
        Loaded += (_, _) => { AjustarColunas(); if (SincronizarNuvem.Disponivel) BotaoSincronizar.Visibility = Visibility.Visible; };
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is EstoqueLojaViewModel antigo) { antigo.PropertyChanged -= AoMudarVm; antigo.AjusteAplicado -= AoAjustar; }
            if (e.NewValue is not EstoqueLojaViewModel vm) return;
            vm.PropertyChanged += AoMudarVm;
            vm.AjusteAplicado += AoAjustar;
            AjustarColunas();
            // Caixas de janela ficam aqui na View, não no ViewModel.
            vm.AbrirSeletorSemBaixa = produtos => new SeletorSemBaixaWindow(produtos) { Owner = Window.GetWindow(this) }.ShowDialog();
            vm.AbrirDefeitos = (trocas, produtos, produto) => new DefeitosEstoqueWindow(trocas, produtos, produto) { Owner = Window.GetWindow(this) }.ShowDialog();
            vm.AbrirNovoProduto =(produtos, estoque, margem, minimo, sobra) =>
            {
                var janela = new NovoProdutoWindow(produtos, estoque, margem, minimo, sobra) { Owner = Window.GetWindow(this) };
                janela.ShowDialog();
                vm.ImprimirDepoisDoCadastro = janela.Criado is not null && janela.ImprimirEtiquetas;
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
                CaixaDeMensagem.Mostrar(Window.GetWindow(this), texto, "Importar produtos", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
            vm.Confirmar = texto =>
                CaixaDeMensagem.Mostrar(Window.GetWindow(this), texto, "Estoque da loja", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
            vm.InformarImportacao = texto =>
                CaixaDeMensagem.Mostrar(Window.GetWindow(this), texto, "Importar produtos", MessageBoxButton.OK, MessageBoxImage.Information);
        };
    }
}
