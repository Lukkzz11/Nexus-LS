using NexusLS.Core.Diagnostico;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class PdvView : UserControl
{
    public PdvView()
    {
        InitializeComponent();
        Loaded += AoCarregar;
        Unloaded += AoDescarregar;
        PreviewKeyDown += AoTeclarPrevio;
        KeyDown += AoTeclar;
        PreviewTextInput += AoDigitar;
    }

    /// <summary>Na janela de tamanho, digitar a letra ou o número do tamanho salta direto para ele.</summary>
    private void AoDigitar(object sender, TextCompositionEventArgs e)
    {
        if (Vm is { } vm && vm.Etapa == EtapaPdv.Tamanho)
            e.Handled = vm.ProcessarTexto(e.Text);
    }

    /// <summary>Descendo com ↑↓ numa lista comprida, o item destacado continua à vista.</summary>
    private void Resultados_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox { SelectedItem: { } item } lista) lista.ScrollIntoView(item);
    }

    /// <summary>O campo da quantidade só aceita números.</summary>
    private void SoNumeros(object sender, TextCompositionEventArgs e) =>
        e.Handled = e.Text.Any(c => !char.IsAsciiDigit(c));

    private PdvViewModel? Vm => DataContext as PdvViewModel;

    /// <summary>Abriu a busca de cliente do painel: o cursor vai para ela.</summary>
    private void AoMudarPainel(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PdvViewModel.EscolhendoCliente) && Vm is { EscolhendoCliente: true })
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => CaixaClientePainel.Focus());
    }

    private async void TelaDoCliente_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        var nome = "";
        try { nome = (await App.Servicos.Configuracao.ObterAsync()).NomeLoja; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { /* sem o nome a tela abre assim mesmo */ RegistroDeLog.Falha("ler o nome da loja (tela do cliente)", ex); }
        var descanso = new NexusLS.Core.Vitrine.ConfiguracaoTelaDeDescansoStore(NexusLS.Core.Vitrine.ConfiguracaoTelaDeDescansoStore.CaminhoPadrao());
        TelaDoClienteWindow.Alternar(vm, nome, Window.GetWindow(this), descanso.Ler, CarregarDescansoAsync, FotoDoProdutoAsync);
    }

    /// <summary>O arquivo da foto do produto (nulo sem foto), para o item em destaque na tela do cliente (8.4).</summary>
    private static async Task<string?> FotoDoProdutoAsync(int produtoId)
    {
        var p = await App.Servicos.Produtos.ObterAsync(produtoId);
        return App.Servicos.Fotos.CaminhoDe(p?.FotoArquivo);
    }

    /// <summary>A vitrine da tela de descanso: o logo do cupom e as promoções do catálogo (preço promocional e destaques).</summary>
    private static async Task<TelaDoClienteWindow.DadosDoDescanso> CarregarDescansoAsync()
    {
        var servicos = App.Servicos;
        var loja = await servicos.Configuracao.ObterAsync();
        var produtos = await servicos.Produtos.ListarComTamanhosAsync(incluirInativos: false);
        var promocoes = await Task.Run(() =>
        {
            var ajustes = new NexusLS.Core.Vitrine.AjustesProdutoStore(NexusLS.Core.Vitrine.AjustesProdutoStore.CaminhoPadrao()).Carregar();
            return NexusLS.Core.Vitrine.PromocoesDaVitrine.Montar(produtos, ajustes, servicos.Fotos.CaminhoDe);
        });
        return new TelaDoClienteWindow.DadosDoDescanso(loja.LogoCupom, promocoes);
    }

    private void AoNaoEncontrar() => NexusLS.App.Aparencia.Movimentos.Tremer(CaixaBusca);

    /// <summary>8.4: a meta do dia foi batida: confete de 1 s por cima do PDV (a mensagem já está na barra).</summary>
    private void AoBaterMeta() => Confete.Soltar(this);

    private void AoCarregar(object sender, RoutedEventArgs e)
    {
        if (Vm is { } vm)
        {
            // Cuidados de "janela" ficam aqui na View, não no ViewModel.
            vm.Confirmar = mensagem =>
                CaixaDeMensagem.Mostrar(Window.GetWindow(this), mensagem, "Nexus",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
            vm.FocoSolicitado += AoPedirFoco;
            vm.ProdutoNaoEncontrado += AoNaoEncontrar;
            vm.MetaBateu += AoBaterMeta;
            _ = vm.AtualizarMetaAsync();
            vm.PropertyChanged += AoMudarPainel;
            vm.CobrarPix = (chave, valor) =>
            {
                var janela = new PixCobrancaWindow(App.Servicos.Pix, chave, valor, App.Servicos.PagamentosConfig.Ler().PixEmOutroMonitor) { Owner = Window.GetWindow(this) };
                janela.ShowDialog();
                return Task.FromResult(janela.Aprovado);
            };
            vm.PedirCodigoVale = () => DialogoMotivo.PedirTexto(Window.GetWindow(this), "Vale-troca",
                "Digite ou leia o código do vale-troca:", 4, "Informe o código do vale.");
            _ = vm.AtualizarCaixaAsync();
        }
        Focar(AlvoFoco.Busca);
    }

    // O mesmo ViewModel do PDV vive o programa todo, mas a View é recriada a cada visita à tela.
    // Por isso desligamos o evento ao sair, senão Views antigas continuariam "escutando".
    private void AoDescarregar(object sender, RoutedEventArgs e)
    {
        if (Vm is { } vm) { vm.FocoSolicitado -= AoPedirFoco; vm.ProdutoNaoEncontrado -= AoNaoEncontrar; vm.MetaBateu -= AoBaterMeta; vm.PropertyChanged -= AoMudarPainel; }
    }

    private void AoPedirFoco(AlvoFoco alvo) =>
        // Prioridade baixa: espera a tela terminar de mostrar/esconder as janelas antes de mover o cursor.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Focar(alvo));

    private void Focar(AlvoFoco alvo)
    {
        switch (alvo)
        {
            case AlvoFoco.Busca:
                CaixaBusca.Focus();
                CaixaBusca.SelectAll();
                break;
            case AlvoFoco.Quantidade:
                CaixaQuantidade.Focus();
                CaixaQuantidade.SelectAll(); // o "1" fica selecionado: é só digitar o número para trocar
                break;
            case AlvoFoco.Desconto:
                CaixaDesconto.Focus();
                CaixaDesconto.SelectAll();
                break;
            case AlvoFoco.ValorRecebido:
                CaixaRecebido.Focus();
                CaixaRecebido.SelectAll();
                break;
            case AlvoFoco.Cliente:
                CaixaCliente.Focus();
                CaixaCliente.SelectAll();
                break;
            case AlvoFoco.ValorDividido:
                CaixaDivididoValor.Focus();
                CaixaDivididoValor.SelectAll();
                break;
            case AlvoFoco.MaisTamanhos:
                ListaSomarTamanhos.UpdateLayout(); // os campos acabaram de nascer
                ListaSomarTamanhos.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                break;
            default:
                Sobreposicao.Focus(); // modais sem campo de texto: o próprio painel recebe as setas
                break;
        }
    }

    /// <summary>
    /// Teclas que precisam ser vistas ANTES dos campos de texto (que usariam as setas para mexer o cursor).
    /// </summary>
    private void AoTeclarPrevio(object sender, KeyEventArgs e)
    {
        if (Vm is not { } vm) return;

        // Proteção: tecla Enter segurada gera vários Enter; só o primeiro vale.
        if (e.Key == Key.Enter && e.IsRepeat)
        {
            e.Handled = true;
            return;
        }

        // 8.7: o selo da tecla pisca azul para o caixa ver que o atalho pegou.
        if (NexusLS.App.Aparencia.Detalhes.NomeDaTecla(e) is { } nomeDaTecla)
            NexusLS.App.Aparencia.Detalhes.PiscarSeloDaTecla(this, nomeDaTecla);

        switch (e.Key)
        {
            case Key.F2:
                vm.PedirBusca();
                Focar(AlvoFoco.Busca);
                e.Handled = true;
                return;
            case Key.F8:
                vm.AlternarTabelaCommand.Execute(null);
                e.Handled = true;
                return;
            case Key.F6 when vm.Etapa is EtapaPdv.Pagamento or EtapaPdv.Sucesso:
                e.Handled = vm.ProcessarTecla(ComandoTecla.F6);
                return;
            case Key.F9 when vm.Etapa == EtapaPdv.Pagamento:
                e.Handled = vm.ProcessarTecla(ComandoTecla.F9);
                return;
            // "+" (do teclado numérico ou da linha de cima) divide o pagamento em mais de uma forma: mais fácil que o F9.
            case Key.Add or Key.OemPlus when vm.Etapa == EtapaPdv.Pagamento && !vm.EmAPrazo:
                e.Handled = vm.ProcessarTecla(ComandoTecla.Mais);
                return;
            // Venda a prazo (crediário): Ctrl+↑ / Ctrl+↓ mudam o número de parcelas sem tirar a mão do teclado
            // (as setas puras escolhem o cliente na lista).
            case Key.Up when vm.Etapa == EtapaPdv.Pagamento && vm.EmAPrazo && (Keyboard.Modifiers & ModifierKeys.Control) != 0:
                vm.MaisParcelasPrazoCommand.Execute(null);
                e.Handled = true;
                return;
            case Key.Down when vm.Etapa == EtapaPdv.Pagamento && vm.EmAPrazo && (Keyboard.Modifiers & ModifierKeys.Control) != 0:
                vm.MenosParcelasPrazoCommand.Execute(null);
                e.Handled = true;
                return;
            case Key.F7 when vm.Etapa == EtapaPdv.Sucesso:
                e.Handled = vm.ProcessarTecla(ComandoTecla.F7);
                return;
            // Espaço com a busca VAZIA troca varejo/atacado. Com texto digitado, o espaço é só um espaço (ex.: "camiseta azul").
            case Key.Space when vm.Etapa == EtapaPdv.Busca && vm.Busca.Length == 0 && CaixaBusca.IsKeyboardFocused:
                e.Handled = vm.ProcessarTecla(ComandoTecla.Espaco);
                return;
            // O F10 é uma "tecla de sistema" no Windows (ativa o menu da janela): o WPF não o entrega como
            // tecla normal, e um KeyBinding no XAML não funcionaria. Por isso é tratado aqui.
            case Key.F10:
            case Key.System when e.SystemKey == Key.F10:
                e.Handled = vm.ProcessarTecla(ComandoTecla.F10);
                return;
            case Key.Delete when vm.Etapa == EtapaPdv.Busca && vm.ItemSelecionado is not null && e.OriginalSource != CaixaDescontoPorPeca
                                 && e.OriginalSource is not TextBox { Tag: "painel" }:
                vm.RemoverSelecionadoCommand.Execute(null);
                e.Handled = true;
                return;
        }

        // Campos do painel da direita (cliente e desconto): Enter confirma, Esc fecha a busca do cliente; as setas ficam com o campo.
        if (e.OriginalSource is TextBox { Tag: "painel" } campoPainel)
        {
            if (e.Key == Key.Enter)
            {
                if (campoPainel == CaixaClientePainel) vm.UsarClienteCommand.Execute(null);
                Focar(AlvoFoco.Busca);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && campoPainel == CaixaClientePainel)
            {
                vm.EscolherClienteCommand.Execute(null);
                Focar(AlvoFoco.Busca);
                e.Handled = true;
            }
            return;
        }

        // Desconto por peça: Enter volta para a busca; as setas ficam com o campo.
        if (e.OriginalSource == CaixaDescontoPorPeca)
        {
            if (e.Key == Key.Enter)
            {
                Focar(AlvoFoco.Busca);
                e.Handled = true;
            }
            return;
        }

        // Campos da linha do carrinho: Enter confirma o valor digitado e volta para a busca; as setas ficam com o campo.
        if (e.OriginalSource is TextBox caixa && caixa.DataContext is ItemCarrinhoViewModel)
        {
            if (e.Key == Key.Enter)
            {
                BindingOperations.GetBindingExpression(caixa, TextBox.TextProperty)?.UpdateSource();
                Focar(AlvoFoco.Busca);
                e.Handled = true;
            }
            return;
        }

        var comando = e.Key switch
        {
            Key.Left => (ComandoTecla?)ComandoTecla.Esquerda,
            Key.Right => ComandoTecla.Direita,
            Key.Up => ComandoTecla.Cima,
            Key.Down => ComandoTecla.Baixo,
            _ => null
        };
        if (comando is { } c && vm.ProcessarTecla(c)) e.Handled = true;
    }

    /// <summary>
    /// Enter e Esc: tratados na fase de "subida" do evento. Se um botão ou outro elemento já tratou o Enter
    /// (e.Handled), o fluxo do PDV não o recebe de novo.
    /// </summary>
    private void AoTeclar(object sender, KeyEventArgs e)
    {
        if (e.Handled || Vm is not { } vm) return;

        if (e.Key == Key.Enter && !e.IsRepeat)
            e.Handled = vm.ProcessarTecla(ComandoTecla.Enter);
        else if (e.Key == Key.Escape)
            e.Handled = vm.ProcessarTecla(ComandoTecla.Esc);
    }

    private void Whats_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DataContext is PdvViewModel vm) vm.EnviarWhatsAppCommand.Execute(null);
    }

    private void Presente_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DataContext is PdvViewModel vm) vm.ImprimirPresenteCommand.Execute(null);
    }
}
