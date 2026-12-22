using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.App.Seguranca;
using NexusLS.Core.Models;

namespace NexusLS.App.ViewModels;

/// <summary>Os itens do menu lateral. O nome do item é também o "Tag" do botão: assim o menu destaca o da tela aberta.</summary>
public enum ItemMenu { Inicio, Pdv, VendaCliente, Caixa, Pedidos, MaisVendidos, Desempenho, EstoqueDaLoja, ResumoEstoque, Fabrica, CalculadoraPrecos, Compras, Fornecedores, Etiquetas, Clientes, MensagensClientes, Agenda, EditorCatalogo, Financeiro, ContasESaldos, Relatorios, CatalogoOnline, Funcionarios, Atividades, DocumentosCelular, Configuracoes, Trocas, RelatorioFinanceiro, RelatorioProdutos, GestaoEmpresa, EntradasESaidas, Gaveta, Secretaria, Orcamentos, Planilhas, VendaAtacado, Comprovantes, Carteira }

/// <summary>
/// ViewModel = a "lógica da tela". Ele guarda os dados que a tela mostra e os comandos dos botões,
/// mas não sabe nada de botões ou janelas. O CommunityToolkit gera o código repetitivo:
/// [ObservableProperty] cria a propriedade pública que avisa a tela quando muda,
/// [RelayCommand] transforma um método em comando que um botão pode chamar.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    // O PDV é criado uma vez só: se o operador for olhar o estoque no meio de uma venda, o carrinho continua lá.
    private readonly ContainerDeServicos _servicos;
    private readonly PdvViewModel _pdv;

    /// <summary>Aviso de versão nova (faixa no alto da janela).</summary>
    public AtualizacaoViewModel Atualizacao => _servicos.Atualizacao;

    /// <summary>Indicador da fila de envio ao catálogo e conta do Firebase (menu lateral).</summary>
    public SincronizacaoViewModel Sincronizacao => _servicos.Sincronizacao;

    [ObservableProperty]
    private object? _telaAtual;

    /// <summary>Fator de tamanho das telas (1,0 = normal), vindo das Preferências.</summary>
    [ObservableProperty] private double _zoom = 1.0;

    [ObservableProperty]
    private ItemMenu _itemAtivo;

    public MainViewModel(ContainerDeServicos servicos)
    {
        _servicos = servicos;
        Zoom = _servicos.Preferencias.Carregar().ZoomPercentual / 100.0;
        _pdv = new(_servicos.Produtos, _servicos.Vendas, _servicos.Rascunho, _servicos.Clientes, _servicos.Cupons,
            configuracao: _servicos.Configuracao, caixa: _servicos.Caixa);
        _pdv.Pix = _servicos.Pix;
        _pdv.PixRepo = _servicos.PixRepo;
        _pdv.Trocas = _servicos.Trocas;
        _pdv.PixAutomaticoAtivo = () => _servicos.PagamentosConfig.Ler().TarifaMercadoPago().Ativo;
        // Abre na tela Início (indicadores e atalhos). Quem preferir o PDV direto liga isso em Configurações.
        // Task.Run: lê a configuração fora da thread da tela, sem risco de travar a abertura.
        var abrirNoPdv = Task.Run(() => _servicos.Configuracao.ObterAsync()).GetAwaiter().GetResult().AbrirNoPdv;
        if (!IrParaEntradaDoFuncionario() && abrirNoPdv && Sessao.Pode(Permissao.Vender)) IrParaPdv(); else if (!_entrouPelaEntrada) IrParaInicio();
        _pdv.TrocarClienteSolicitado += IrParaVendaCliente;
        // "Vender para este cliente" na ficha do cliente (Gestão): fecha a Gestão e abre o PDV no modo cliente.
        GestaoViewModel.VenderParaCliente = async cliente =>
        {
            await _pdv.EntrarModoClienteAsync(cliente);
            IrParaPdv();
        };
        Sessao.Mudou += AtualizarPermissoes;
        IniciarMenu();
        _ = _pdv.RestaurarRascunhoAsync(); // se a venda anterior ficou no meio, ela volta
    }

    /// <summary>Usado pelos atalhos da tela Início: abre a tela do item pedido.</summary>
    public void Ir(ItemMenu item)
    {
        if (item == ItemMenu.Configuracoes) { AbrirConfiguracoes(); return; }
        if (GestaoViewModel.EhDaGestao(item)) { AbrirGestaoCom(item); return; }
        if (!Permitido(item)) return;
        switch (item)
        {
            case ItemMenu.Inicio: IrParaInicio(); break;
            case ItemMenu.Pdv: IrParaPdv(); break;
            case ItemMenu.VendaCliente: IrParaVendaCliente(); break;
            case ItemMenu.VendaAtacado: IrParaVendaAtacado(); break;
            case ItemMenu.Caixa: IrParaCaixa(); break;
            case ItemMenu.Pedidos: IrParaPedidos(); break;
            case ItemMenu.Orcamentos: IrParaOrcamentos(); break;
            case ItemMenu.Trocas: IrParaTrocas(); break;
            case ItemMenu.MaisVendidos: IrParaMaisVendidos(); break;
            case ItemMenu.Desempenho: IrParaDesempenho(); break;
            case ItemMenu.EstoqueDaLoja: IrParaEstoque(); break;
            case ItemMenu.ResumoEstoque: IrParaResumoEstoque(); break;
            case ItemMenu.Fabrica: IrParaFabrica(); break;
            case ItemMenu.Etiquetas: IrParaEtiquetas(); break;
        }
    }

    private static NexusLS.Core.Metas.ConfiguracaoMeta LerMeta() =>
        new NexusLS.Core.Metas.ConfiguracaoMetaStore(NexusLS.Core.Metas.ConfiguracaoMetaStore.CaminhoPadrao()).Ler();

    [RelayCommand]
    private void IrParaInicio() => Abrir(new InicioViewModel(_servicos.Inicio, _servicos.Backup, Ir, null, _servicos.Agenda, new ConsultorViewModel(_servicos.Consultor, Ir), EstadoDaProtecaoAtual)
    {
        ObterMeta = async () =>
        {
            var c = LerMeta();
            return c.MostrarNoInicio ? await NexusLS.Core.Metas.MetaDoDia.SituacaoDeHojeAsync(_servicos.Vendas, c, DateTime.Now) : null;
        },
        ObterMetaSemana = async () =>
        {
            var c = LerMeta();
            return c.Ligada && c.MostrarNoInicio ? await NexusLS.Core.Metas.MetaDoDia.SituacaoDoPeriodoAsync(_servicos.Vendas, c.MetaSemanaCentavos,
                NexusLS.Core.Metas.MetaDoDia.InicioDaSemana(DateTime.Today), DateTime.Today) : null;
        },
        ObterMetaMes = async () =>
        {
            var c = LerMeta();
            return c.Ligada && c.MostrarNoInicio ? await NexusLS.Core.Metas.MetaDoDia.SituacaoDoPeriodoAsync(_servicos.Vendas, c.MetaMesCentavos,
                new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1), DateTime.Today) : null;
        },
        ObterPulso = async () => !LerMeta().MostrarPulso ? null : NexusLS.Core.Metas.PulsoDaLoja.Montar(
            await _servicos.Vendas.ListarHorariosAsync(DateTime.Today.AddDays(-7 * NexusLS.Core.Metas.PulsoDaLoja.Semanas), DateTime.Today), DateTime.Now),
    }, ItemMenu.Inicio);

    private EstadoDaProtecao EstadoDaProtecaoAtual() => new(
        _servicos.SenhaDosBackups.Ligada,
        _servicos.Google.Configuracao.Conectado && _servicos.Backup.Configuracao.EnviarAoDrive,
        _servicos.Firebase.Carregar().EstaCompleta,
        _servicos.Backup.Configuracao.SegundaPasta.Length > 0);

    // Vendas
    [RelayCommand] private void IrParaPdv() => Abrir(_pdv, ItemMenu.Pdv);
    [RelayCommand]
    private void IrParaVendaCliente() => Abrir(new VendaClienteViewModel(_servicos.Clientes, async cliente =>
    {
        await _pdv.EntrarModoClienteAsync(cliente);
        IrParaPdv(); // o mesmo PDV, agora no modo cliente
    }), ItemMenu.VendaCliente);
    [RelayCommand] private void IrParaCaixa() => Abrir(new VendasViewModel(_servicos.Vendas, _servicos.Cupons, _servicos.Caixa,
        new FechamentoViewModel(_servicos.Caixa, _servicos.Configuracao, _servicos.RelatorioCaixa)
        {
            EnviarParaNuvem = () => _servicos.NuvemLoja.EnviarNoFechamentoAsync(),
            ImprimirRelatorioDoDia = () => _servicos.Cupons.ImprimirRelatorioDoDiaAsync(DateTime.Today),
            Preferencias = _servicos.Preferencias,
            MontarResumoDoDia = MontarResumoDeHojeAsync
        }, _servicos.Clientes, _servicos.Configuracao, _servicos.Pedidos), ItemMenu.Caixa);
    /// <summary>O Resumo do dia (8.4): as vendas de hoje, o campeão, a hora de pico, a semana passada e a meta.</summary>
    private async Task<NexusLS.Core.Metas.ResumoDoDia?> MontarResumoDeHojeAsync()
    {
        var hoje = DateTime.Today;
        var semanaPassada = hoje.AddDays(-7);
        var vendas = await _servicos.Vendas.ListarHorariosAsync(semanaPassada, hoje);
        var doDia = vendas.Where(v => v.Hora.Date == hoje).ToList();
        var totalSemanaPassada = vendas.Where(v => v.Hora.Date == semanaPassada).Sum(v => v.Centavos);
        var campeao = (await _servicos.Relatorios.MaisVendidosAsync(hoje, hoje, limite: 1)).FirstOrDefault();
        var cfgMeta = LerMeta();
        var meta = cfgMeta.MostrarNoResumo ? await NexusLS.Core.Metas.MetaDoDia.SituacaoDeHojeAsync(_servicos.Vendas, cfgMeta, DateTime.Now) : null;
        return NexusLS.Core.Metas.ResumoDoDia.Montar(hoje, doDia, totalSemanaPassada, campeao, meta);
    }

    /// <summary>Venda atacadista rápida: monta o pedido por modelo e grade de tamanhos e grava pelo mesmo VendaService do PDV.</summary>
    [RelayCommand]
    private void IrParaVendaAtacado()
    {
        // O pedido em montagem sobrevive a uma ida a outra tela (um pedido de 100+ peças não pode sumir por um clique no menu).
        var primeiraVez = _atacado is null;
        _atacado ??= new VendaAtacadoViewModel(_servicos.AtacadoRapido, _servicos.Vendas, _servicos.Clientes,
            _servicos.RelatorioAtacado, _servicos.Caixa, _servicos.Cupons, _servicos.RascunhoAtacado)
        {
            Confirmar = texto => NexusLS.App.CaixaDeMensagem.Mostrar(texto, "Nexus", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) == System.Windows.MessageBoxResult.Yes
        };
        Abrir(_atacado, ItemMenu.VendaAtacado);
        if (primeiraVez) _ = _atacado.RestaurarRascunhoAsync();
        _ = _atacado.VerificarCaixaAsync();
    }

    private VendaAtacadoViewModel? _atacado;

    [RelayCommand] private void IrParaTrocas() => Abrir(new TrocasViewModel(_servicos.Trocas, _servicos.Cupons), ItemMenu.Trocas);
    [RelayCommand]
    private void IrParaOrcamentos() => Abrir(new OrcamentosViewModel(_servicos.Orcamentos, _servicos.Produtos, _servicos.Clientes,
        _servicos.Configuracao, _servicos.Gaveta)
    {
        AbrirWhatsApp = (telefone, mensagem, anexo) => NexusLS.App.Views.WhatsAppWindow.Abrir(null, telefone, mensagem, anexo),
        AbrirArquivo = caminho => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(caminho) { UseShellExecute = true })
    }, ItemMenu.Orcamentos);
    [RelayCommand] private void IrParaPedidos() => Abrir(new PedidosViewModel(_servicos.Pedidos, _servicos.Produtos, _servicos.Clientes, _servicos.Cupons), ItemMenu.Pedidos);
    [RelayCommand] private void IrParaDesempenho() => Abrir(new DesempenhoVendasViewModel(_servicos.Desempenho, resumo: _servicos.ResumoVendas), ItemMenu.Desempenho);
    [RelayCommand] private void IrParaMaisVendidos() => Abrir(new MaisVendidosViewModel(_servicos.Relatorios), ItemMenu.MaisVendidos);

    // Estoque
    [RelayCommand] private void IrParaResumoEstoque() => Abrir(new ResumoEstoqueViewModel(_servicos.Produtos, _servicos.Relatorios, estoque: _servicos.Estoque)
    {
        AbrirEstoque = IrParaEstoque,
        VerAbaixoDoMinimo = () => { IrParaEstoque(); if (TelaAtual is EstoqueLojaViewModel e) e.SomenteAbaixoDoMinimo = true; }
    }, ItemMenu.ResumoEstoque);
    [RelayCommand] private void IrParaEstoque() => Abrir(new EstoqueLojaViewModel(_servicos.Produtos, _servicos.Estoque, _servicos.Fotos, _servicos.Configuracao,
        ajustesCatalogo: new NexusLS.Core.Vitrine.AjustesProdutoStore(NexusLS.Core.Vitrine.AjustesProdutoStore.CaminhoPadrao()), trocas: _servicos.Trocas, vendas: _servicos.Vendas, carregarAoAbrir: false)
        { AbrirEtiquetas = () => IrParaEtiquetasCommand.Execute(null), AbrirEtiquetasDoProduto = IrParaEtiquetasDoProduto }, ItemMenu.EstoqueDaLoja);
    [RelayCommand] private void IrParaFabrica() => Abrir(new FabricaViewModel(_servicos.Producao), ItemMenu.Fabrica);
    [RelayCommand] private void IrParaEtiquetas()
    {
        var etiquetas = new EtiquetasViewModel(_servicos.Produtos, _servicos.ModelosEtiqueta);
        var cfg = _servicos.Seguranca.Carregar();
        etiquetas.AplicarPadroes(cfg.EtiquetaFormatoPadrao, cfg.EtiquetaPrecoAtacadoPadrao);
        Abrir(etiquetas, ItemMenu.Etiquetas);
    }

    /// <summary>Abre as etiquetas já com o produto na fila (uma linha por tamanho, com as cópias do estoque).</summary>
    private async void IrParaEtiquetasDoProduto(Produto produto)
    {
        var etiquetas = new EtiquetasViewModel(_servicos.Produtos, _servicos.ModelosEtiqueta);
        var cfg = _servicos.Seguranca.Carregar();
        etiquetas.AplicarPadroes(cfg.EtiquetaFormatoPadrao, cfg.EtiquetaPrecoAtacadoPadrao);
        try { await etiquetas.AdicionarDoEstoqueAsync(produto); }
        catch (Exception erro) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha("etiquetas do produto", erro); }
        Abrir(etiquetas, ItemMenu.Etiquetas);
    }

    // Gestão: abre numa janela própria, com PIN (ver GestaoWindow.Abrir)
    /// <summary>A MainWindow define: abrir a janela de Gestão precisa da janela dona e do zoom.</summary>
    public Action<ItemMenu>? AbrirJanelaGestao { get; set; }

    /// <summary>A janela define: o botão do menu abre o app de Gestão. Sem ela (testes), abre aqui mesmo.</summary>
    public Action? AbrirGestaoComoApp { get; set; }

    [RelayCommand]
    private void AbrirGestao()
    {
        if (AbrirGestaoComoApp is { } abrir) abrir();
        else AbrirGestaoCom(ItemMenu.Secretaria);
    }

    private void AbrirGestaoCom(ItemMenu item) => AbrirJanelaGestao?.Invoke(item);

    /// <summary>A MainWindow define: abre a busca universal (Ctrl+K, 8.4).</summary>
    public Action? AbrirBuscaUniversal { get; set; }

    [RelayCommand]
    private void AbrirBusca() => AbrirBuscaUniversal?.Invoke();

    /// <summary>Monta a busca universal com os serviços: o que ela acha e para onde cada resultado leva.</summary>
    public NexusLS.App.Busca.BuscaUniversal CriarBuscaUniversal(Action<string> abrirConfiguracao) => new(
        NexusLS.App.Busca.BuscaUniversal.TelasDoMenu(Ir),
        NexusLS.App.Busca.BuscaUniversal.PaginasDeConfiguracao(abrirConfiguracao),
        produtos: async t => await _servicos.Produtos.BuscarAsync(t),
        abrirProduto: p => { Ir(ItemMenu.EstoqueDaLoja); if (TelaAtual is EstoqueLojaViewModel e) e.Busca = p.Nome; },
        clientes: Sessao.Pode(Permissao.Clientes) ? async t => await _servicos.Clientes.BuscarAsync(t) : null,
        abrirCliente: _ => Ir(ItemMenu.Clientes),
        venda: id => _servicos.Vendas.ObterAsync(id),
        abrirVenda: v => { Ir(ItemMenu.Caixa); if (TelaAtual is VendasViewModel vv) vv.Data = v.DataHora.Date; });

    /// <summary>A MainWindow define: abre a janela própria das Configurações (fora do menu e da Gestão).</summary>
    public Action? AbrirJanelaConfiguracoes { get; set; }

    [RelayCommand]
    private void AbrirConfiguracoes()
    {
        // Quem não tem permissão de Configurações no balcão passa pelo PIN da Gestão, como antes.
        if (Sessao.Pode(Permissao.Configuracoes)) AbrirJanelaConfiguracoes?.Invoke();
        else AbrirGestaoCom(ItemMenu.Configuracoes);
    }

    private void Abrir(object tela, ItemMenu item)
    {
        if (!Permitido(item)) return; // defesa extra: o menu já esconde o que não é permitido
        TelaAtual = tela;
        ItemAtivo = item;
    }

    // ================= permissões =================

    /// <summary>Qual permissão cada item do menu exige. O Início é de todos.</summary>
    private static bool Permitido(ItemMenu item) => item switch
    {
        ItemMenu.Inicio => true,
        ItemMenu.Pdv or ItemMenu.VendaCliente or ItemMenu.VendaAtacado => Sessao.Pode(Permissao.Vender),
        ItemMenu.Caixa or ItemMenu.Trocas => Sessao.Pode(Permissao.Caixa),
        ItemMenu.Pedidos or ItemMenu.Orcamentos => Sessao.Pode(Permissao.Vender),
        ItemMenu.MaisVendidos or ItemMenu.Desempenho or ItemMenu.Relatorios => Sessao.Pode(Permissao.Relatorios),
        ItemMenu.EstoqueDaLoja or ItemMenu.ResumoEstoque or ItemMenu.Etiquetas or ItemMenu.Fabrica => Sessao.Pode(Permissao.Estoque),
        _ => false
    };

    public bool VerPdv => Sessao.Pode(Permissao.Vender);
    public bool VerCaixa => Sessao.Pode(Permissao.Caixa);
    public bool VerEstoque => Sessao.Pode(Permissao.Estoque);
    public bool VerCompras => Sessao.Pode(Permissao.Compras);
    public bool VerClientes => Sessao.Pode(Permissao.Clientes);
    public bool VerFinanceiro => Sessao.Pode(Permissao.Financeiro);
    public bool VerRelatorios => Sessao.Pode(Permissao.Relatorios);
    public bool VerConfiguracoes => Sessao.Pode(Permissao.Configuracoes);
    public bool VerFuncionarios => Sessao.Pode(Permissao.Funcionarios);

    // Os títulos de grupo do menu só aparecem se sobrou algum item dentro.
    /// <summary>O botão Gestão. Some quando ela é aberta pelo Hub, ou a preferência pede e quem está no balcão não tem acesso a nada da gestão.</summary>
    public bool VerGestao => !(Sessao.LoginAtivo && !(Sessao.Atual?.PodeAlguma(Permissoes.Gestao) ?? false));

    public bool VerSecaoVendas => VerPdv || VerCaixa || VerRelatorios;
    public bool VerSecaoEstoque => VerEstoque;

    /// <summary>Nome desta loja (um computador = uma loja), mostrado de leve no menu lateral.</summary>
    public string LojaNomeTexto => _servicos.Seguranca.Carregar().LojaNome;
    public bool VerSecaoGestao => VerClientes || VerFinanceiro || VerRelatorios || VerFuncionarios || VerConfiguracoes;

    public bool TemUsuario => Sessao.LoginAtivo && Sessao.Atual is not null;
    public string UsuarioTexto => Sessao.Atual is { } f ? $"{f.Nome} · {Permissoes.Nome(f.Perfil)}" : "";

    /// <summary>A janela de entrada (a MainWindow preenche). Devolve quem entrou ou nulo se desistiu.</summary>
    public Func<Funcionario?> PedirLogin { get; set; } = () => null;

    [RelayCommand]
    private void TrocarUsuario()
    {
        var f = PedirLogin();
        if (f is null) return;
        Sessao.Entrar(f);
        _atacado = null; // o pedido em montagem é de quem estava no balcão: a próxima pessoa não herda
        if (!IrParaEntradaDoFuncionario()) IrParaInicio(); // cada pessoa recomeça pela tela dela (ou pelo Início)
    }

    /// <summary>"Meu perfil" (a MainWindow preenche): abre a ficha de quem está logado.</summary>
    public Action? AbrirPerfil { get; set; }

    [RelayCommand] private void AbrirMeuPerfil() => AbrirPerfil?.Invoke();

    private bool _entrouPelaEntrada;

    /// <summary>Abre a tela escolhida em "Ao entrar, abrir" (se o perfil ainda deixar). Falso = nada a fazer, segue o normal.</summary>
    private bool IrParaEntradaDoFuncionario()
    {
        _entrouPelaEntrada = false;
        if (!Sessao.LoginAtivo || Sessao.Atual?.EntradaPadrao is not { } e) return false;
        var item = e switch
        {
            "pdv" => ItemMenu.Pdv, "caixa" => ItemMenu.Caixa, "estoque" => ItemMenu.EstoqueDaLoja,
            "fabrica" => ItemMenu.Fabrica, "etiquetas" => ItemMenu.Etiquetas, _ => ItemMenu.Inicio,
        };
        if (item == ItemMenu.Inicio || !Permitido(item)) return false;
        Ir(item);
        _entrouPelaEntrada = true;
        return true;
    }

    private void AtualizarPermissoes()
    {
        foreach (var nome in new[]
        {
            nameof(VerPdv), nameof(VerCaixa), nameof(VerEstoque), nameof(VerCompras), nameof(VerClientes), nameof(VerFinanceiro),
            nameof(VerRelatorios), nameof(VerConfiguracoes), nameof(VerFuncionarios), nameof(VerSecaoVendas), nameof(VerSecaoEstoque), nameof(LojaNomeTexto),
            nameof(VerSecaoGestao), nameof(VerGestao), nameof(TemUsuario), nameof(UsuarioTexto), nameof(UsuarioNome), nameof(UsuarioIniciais), nameof(MarcaLojaTexto)
        }) OnPropertyChanged(nome);
    }
}
