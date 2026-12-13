using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Em que ponto do fluxo da venda o operador está. Só uma etapa fica ativa; as modais cobrem a tela.</summary>
public enum EtapaPdv { Busca, Tamanho, Quantidade, Desconto, Pagamento, Sucesso, Troca, MaisTamanhos, PagamentoDividido }

/// <summary>As teclas que o fluxo entende. A tela traduz as teclas do WPF para estas.</summary>
public enum ComandoTecla { Enter, Esc, Esquerda, Direita, Cima, Baixo, F10, Espaco, F6, F7, F9, Mais }

/// <summary>Para onde o ViewModel pede que o cursor vá (a tela é quem sabe mexer no foco).</summary>
public enum AlvoFoco { Busca, Modal, Quantidade, Desconto, ValorRecebido, Cliente, MaisTamanhos, ValorDividido }

/// <summary>
/// Frente de caixa. Fluxo, tudo pelo teclado:
/// BUSCA ─Enter→ TAMANHO ─Enter→ QUANTIDADE ─Enter→ (volta à busca)
/// BUSCA vazia + carrinho cheio ─Enter→ DESCONTO ─Enter→ PAGAMENTO ─Enter→ SUCESSO ─Enter→ nova venda
/// As regras de cada etapa estão em classes do Core (testadas sem janela); aqui só se liga uma etapa à outra.
/// </summary>
public partial class PdvViewModel : ViewModelBase, IEditorCarrinho
{
    private readonly ProdutoService _produtos;
    private readonly VendaService _vendas;
    private readonly RascunhoService _rascunho;
    private readonly ClienteService _clientes;
    private readonly CupomService _cupons;
    private readonly CaixaService? _caixa;
    private int _ultimaVendaId;

    private Carrinho _carrinho = new();

    // estado da venda em andamento
    private Produto? _produtoAtual;
    private readonly ConfiguracaoService? _configuracao;
    private List<ProdutoTamanho> _gradeReal = new();
    private GradeTamanhos? _grade;
    private ProdutoTamanho? _tamanhoAtual;
    private SeletorQuantidade? _quantidadeSel;
    private SelecaoDesconto _descontoSel = new();
    private DescontoResolvido _descontoResolvido = new(0, null, 0);
    private SelecaoPagamento? _pagamento;
    private SelecaoSucesso _sucessoSel = new();

    private bool _desceu;       // o operador desceu com ↑↓ na lista de resultados
    private bool _buscaPendente; // digitou e a lista ainda é a da busca anterior (a busca espera o operador parar de digitar)
    private bool _ocupado;      // há uma operação (busca, venda) em andamento: Enter extra é engolido
    private readonly TimeSpan _tempoMinimoSucesso;
    private DateTime _sucessoDesde = DateTime.MinValue;
    private CancellationTokenSource? _buscaCts;
    private CancellationTokenSource? _clientesCts;

    /// <param name="tempoMinimoSucesso">
    /// Quanto tempo a tela de sucesso ignora o Enter logo que aparece. Evita que um Enter duplo (ou a tecla
    /// segurada) pule a confirmação da venda sem o operador ver. Os testes passam zero.
    /// </param>
    public PdvViewModel(ProdutoService produtos, VendaService vendas, RascunhoService rascunho, ClienteService clientes,
        CupomService cupons, TimeSpan? tempoMinimoSucesso = null, ConfiguracaoService? configuracao = null, CaixaService? caixa = null)
    {
        _configuracao = configuracao;
        _caixa = caixa;
        _tempoMinimoSucesso = tempoMinimoSucesso ?? TimeSpan.FromMilliseconds(400);
        _produtos = produtos;
        _vendas = vendas;
        _rascunho = rascunho;
        _clientes = clientes;
        _cupons = cupons;
        Resultados.CollectionChanged += (_, _) => OnPropertyChanged(nameof(TemResultados));
        AtualizarOpcoesDesconto();
    }

    public ObservableCollection<ItemCarrinhoViewModel> Itens { get; } = new();
    public ObservableCollection<Produto> Resultados { get; } = new();

    // opções que os modais desenham
    public ObservableCollection<OpcaoViewModel> OpcoesTamanho { get; } = new();
    public ObservableCollection<OpcaoViewModel> OpcoesDesconto { get; } = new();
    public ObservableCollection<OpcaoViewModel> OpcoesPagamento { get; } = new();
    public ObservableCollection<OpcaoViewModel> OpcoesParcela { get; } = new();
    public ObservableCollection<OpcaoViewModel> OpcoesSucesso { get; } = new();
    /// <summary>A segunda fileira da tela de sucesso: Enviar no WhatsApp e Cupom de presente (dá para descer até elas com ↓).</summary>
    public ObservableCollection<OpcaoViewModel> OpcoesSucessoExtras { get; } = new();
    public ObservableCollection<Cliente> ClientesResultado { get; } = new();

    /// <summary>A tela define como perguntar "tem certeza?" ao operador (assim o ViewModel não depende de MessageBox).</summary>
    public Func<string, bool> Confirmar { get; set; } = _ => true;

    /// <summary>Pix automático: serviço de cobrança (nulo = Pix manual, como sempre foi).</summary>
    public NexusLS.Core.Pagamentos.ServicoPix? Pix { get; set; }
    public NexusLS.Core.Pagamentos.RepositorioPixSqlite? PixRepo { get; set; }
    /// <summary>Quando o Mercado Pago está ligado e com token. Decidido a cada venda, para valer assim que a configuração muda.</summary>
    public Func<bool> PixAutomaticoAtivo { get; set; } = () => false;
    /// <summary>Mostra o QR Code e espera a confirmação. Devolve verdadeiro só se o gateway aprovou.</summary>
    public Func<string, long, Task<bool>>? CobrarPix { get; set; }

    /// <summary>Trocas e vale-troca (o PDV aceita o vale no pagamento, com F6). Sem ele, o F6 não faz nada.</summary>
    public TrocaService? Trocas { get; set; }

    /// <summary>A tela pede o código do vale-troca (digitado ou lido pelo leitor). Nulo = desistiu.</summary>
    public Func<string?>? PedirCodigoVale { get; set; }

    /// <summary>O ViewModel pede para a tela mover o cursor (a tela é quem sabe mexer no foco).</summary>
    public event Action<AlvoFoco>? FocoSolicitado;

    // ================= Estado que a tela mostra =================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmTamanho))]
    [NotifyPropertyChangedFor(nameof(EmQuantidade))]
    [NotifyPropertyChangedFor(nameof(EmDesconto))]
    [NotifyPropertyChangedFor(nameof(EmPagamento))]
    [NotifyPropertyChangedFor(nameof(EmPagamentoDividido))]
    [NotifyPropertyChangedFor(nameof(EmSucesso))]
    [NotifyPropertyChangedFor(nameof(EmTroca))]
    [NotifyPropertyChangedFor(nameof(ModalAberto))]
    [NotifyPropertyChangedFor(nameof(EmMaisTamanhos))]
    private EtapaPdv _etapa = EtapaPdv.Busca;

    public bool EmTamanho => Etapa == EtapaPdv.Tamanho;
    public bool EmQuantidade => Etapa == EtapaPdv.Quantidade;
    public bool EmDesconto => Etapa == EtapaPdv.Desconto;
    public bool EmPagamento => Etapa == EtapaPdv.Pagamento;
    public bool EmPagamentoDividido => Etapa == EtapaPdv.PagamentoDividido;
    public bool EmSucesso => Etapa == EtapaPdv.Sucesso;
    public bool EmTroca => Etapa == EtapaPdv.Troca;
    public bool EmMaisTamanhos => Etapa == EtapaPdv.MaisTamanhos;
    public bool ModalAberto => Etapa != EtapaPdv.Busca;

    // ----- Busca e carrinho -----
    [ObservableProperty] private string _busca = "";
    [ObservableProperty] private Produto? _resultadoSelecionado;
    [ObservableProperty] private ItemCarrinhoViewModel? _itemSelecionado;

    // ----- Situação do caixa (só informa: o Nexus não trava a venda com o caixa fechado) -----
    [ObservableProperty] private string _caixaTexto = "";
    [ObservableProperty] private bool _caixaAberto = true;
    public bool TemCaixa => _caixa is not null;

    /// <summary>Relê se há caixa aberto (a tela chama ao aparecer; o PDV vive o programa todo).</summary>
    public async Task AtualizarCaixaAsync()
    {
        if (_caixa is null) return;
        try
        {
            var aberto = await _caixa.ObterAbertoAsync();
            CaixaAberto = aberto is not null;
            CaixaTexto = aberto is null ? "Caixa fechado" : $"Caixa aberto desde {aberto.DataAbertura:dd/MM HH:mm}";
        }
        catch (Exception)
        {
            CaixaTexto = "";   // a faixa é só informativa: nunca atrapalha a venda
        }
    }

    /// <summary>Troco que o operador coloca na gaveta ao abrir o caixa direto pelo PDV.</summary>
    [ObservableProperty] private string _trocoAberturaTexto = "";
    public bool CaixaFechado => TemCaixa && !CaixaAberto;
    partial void OnCaixaAbertoChanged(bool value) => OnPropertyChanged(nameof(CaixaFechado));

    [RelayCommand]
    private async Task AbrirCaixaAsync()
    {
        if (_caixa is null) return;
        long troco = 0;
        if (!string.IsNullOrWhiteSpace(TrocoAberturaTexto) && !Dinheiro.TentarConverter(TrocoAberturaTexto, out troco))
        {
            MostrarErro("Troco inicial inválido. Digite um valor como 50,00.");
            return;
        }
        try
        {
            await _caixa.AbrirAsync(troco);
            TrocoAberturaTexto = "";
        }
        catch (RegraDeNegocioException ex)
        {
            MostrarErro(ex.Message);
        }
        await AtualizarCaixaAsync();
    }

    public bool TemResultados => Resultados.Count > 0;
    /// <summary>"Enter para finalizar": aparece na busca vazia quando já há itens (como no ERP).</summary>
    public bool DicaFinalizar => Busca.Length == 0 && !_carrinho.Vazio;
    public bool CarrinhoVazio => _carrinho.Vazio;
    public string TabelaTexto => _carrinho.Tabela == TabelaPreco.Atacado ? "ATACADO" : "VAREJO";
    public bool EhAtacado => _carrinho.Tabela == TabelaPreco.Atacado;
    public string SubtotalTexto => Dinheiro.Formatar(_carrinho.SubtotalCentavos);
    public string ResumoItensTexto => _carrinho.Vazio
        ? "Nenhum item"
        : $"{_carrinho.QuantidadeTotal} unidade(s) em {_carrinho.Linhas.Count} linha(s)";

    // ----- Modal de tamanho / quantidade -----
    [ObservableProperty] private string _produtoModalTexto = "";
    [ObservableProperty] private string _tamanhoModalTexto = "";
    // A quantidade é um campo de texto: dá para digitar o número, e as setas ↑ ↓ mudam o mesmo texto.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuantidadeValor))]
    private string _quantidadeTexto = "1";

    /// <summary>A quantidade digitada como número (1 se o campo estiver vazio ou inválido).</summary>
    public int QuantidadeValor =>
        int.TryParse(QuantidadeTexto, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var v) && v >= 1 ? v : 1;
    [ObservableProperty] private string _quantidadeMaximoTexto = "";

    // ----- Modal de desconto -----
    [ObservableProperty] private string _descontoTexto = "";
    [ObservableProperty] private string _descontoResumo = "";
    [ObservableProperty] private string _descontoDica = "";

    // ----- Modal de pagamento -----
    [ObservableProperty] private string _totalFinalTexto = "";
    [ObservableProperty] private string _valorRecebidoTexto = "";
    [ObservableProperty] private string _clienteBusca = "";
    [ObservableProperty] private Cliente? _clienteDestacado;
    [ObservableProperty] private string _trocoTexto = "";
    /// <summary>Falta dinheiro (ou o valor não foi entendido): o aviso do troco sai em vermelho.</summary>
    [ObservableProperty] private bool _trocoEmFalta;

    public bool EmDinheiro => _pagamento?.Forma == FormaPagamento.Dinheiro;
    public bool EmCredito => _pagamento?.Forma == FormaPagamento.CartaoCredito;
    public bool EmAPrazo => _pagamento?.Forma == FormaPagamento.APrazo;

    // ----- Modal de sucesso -----
    [ObservableProperty] private string _sucessoTitulo = "";
    [ObservableProperty] private string _sucessoDetalhe = "";
    /// <summary>Só o que a tela do cliente mostra no fim da venda: o total pago e o troco ("" quando não tem).</summary>
    [ObservableProperty] private string _sucessoTotalCliente = "";
    [ObservableProperty] private string _sucessoTrocoCliente = "";

    // ================= Mudanças de texto =================

    partial void OnBuscaChanged(string value)
    {
        OnPropertyChanged(nameof(DicaFinalizar));
        _desceu = false;
        _buscaPendente = true;   // até a busca nova terminar, a lista na tela é a velha: ↑↓ e Enter não podem usá-la
        _ = AtualizarResultadosAsync(value);
    }

    /// <summary>
    /// Enquanto se digita a quantidade: só números, e nunca acima do que há em estoque (o excesso vira o máximo, com aviso).
    /// </summary>
    partial void OnQuantidadeTextoChanged(string value)
    {
        var digitos = new string(value.Where(char.IsAsciiDigit).ToArray());
        if (digitos != value)
        {
            QuantidadeTexto = digitos; // tira letras e símbolos de quem colou texto
            return;
        }

        if (_quantidadeSel is { } sel && int.TryParse(digitos, out var numero) && numero > sel.Maximo)
        {
            QuantidadeTexto = sel.Maximo.ToString();
            MostrarErro($"Só há {sel.Maximo} unidade(s) disponíveis.");
        }
    }

    partial void OnDescontoTextoChanged(string value)
    {
        _descontoSel.Texto = value;
        AtualizarResumoDesconto();
    }

    partial void OnValorRecebidoTextoChanged(string value)
    {
        if (_pagamento is null) return;
        _pagamento.ValorRecebidoTexto = value;
        AtualizarTroco();
    }

    partial void OnClienteBuscaChanged(string value) => _ = AtualizarClientesAsync();

    partial void OnClienteDestacadoChanged(Cliente? value)
    {
        if (_pagamento is not null) _pagamento.ClienteId = value?.Id;
    }

    // ================= Apoio =================

    /// <summary>Muda de etapa e leva o cursor para o lugar certo daquela etapa.</summary>
    private void IrPara(EtapaPdv etapa)
    {
        Etapa = etapa;
        FocoSolicitado?.Invoke(etapa switch
        {
            EtapaPdv.Busca => AlvoFoco.Busca,
            EtapaPdv.Quantidade => AlvoFoco.Quantidade,
            EtapaPdv.MaisTamanhos => AlvoFoco.MaisTamanhos,
            EtapaPdv.PagamentoDividido => AlvoFoco.ValorDividido,
            EtapaPdv.Desconto => AlvoFoco.Desconto,
            EtapaPdv.Pagamento => EmDinheiro ? AlvoFoco.ValorRecebido : EmAPrazo ? AlvoFoco.Cliente : AlvoFoco.Modal,
            _ => AlvoFoco.Modal
        });
    }

    /// <summary>
    /// Roda uma operação marcando o fluxo como "ocupado": enquanto ela não termina, outro Enter é ignorado.
    /// É a proteção contra venda duplicada por Enter repetido.
    /// </summary>
    private async Task ExecutarOcupadoAsync(Func<Task> acao)
    {
        if (_ocupado) return;
        _ocupado = true;
        try
        {
            await ExecutarAsync(acao);
        }
        finally
        {
            _ocupado = false;
        }
    }

    /// <summary>Roda uma edição no carrinho; se o Carrinho recusar (estoque, valor inválido), mostra o motivo.</summary>
    private void Editar(Action acao)
    {
        try
        {
            acao();
            Mensagem = "";
        }
        catch (RegraDeNegocioException ex)
        {
            MostrarErro(ex.Message);
        }

        // A tela só relê os campos depois que o binding terminou de escrever; por isso o adiamento.
        var contexto = SynchronizationContext.Current;
        if (contexto is null) Sincronizar();
        else contexto.Post(_ => Sincronizar(), null);
    }

    /// <summary>Deixa a lista da tela igual ao Carrinho: tira o que saiu, põe o que entrou e relê os valores.</summary>
    private void Sincronizar()
    {
        for (var i = Itens.Count - 1; i >= 0; i--)
            if (!_carrinho.Linhas.Contains(Itens[i].Linha)) Itens.RemoveAt(i);

        foreach (var linha in _carrinho.Linhas)
        {
            if (Itens.Any(i => i.Linha == linha)) continue;
            // Tamanhos do mesmo produto ficam juntos: a linha nova entra logo depois da última do produto.
            var ultimo = -1;
            for (var i = 0; i < Itens.Count; i++) if (Itens[i].Linha.ProdutoId == linha.ProdutoId) ultimo = i;
            var novo = new ItemCarrinhoViewModel(linha, this);
            if (ultimo < 0) Itens.Add(novo); else Itens.Insert(ultimo + 1, novo);
        }

        var grupos = _carrinho.Grupos().ToDictionary(g => g.ProdutoId);
        var vistos = new HashSet<int>();
        foreach (var item in Itens)
        {
            var g = grupos[item.Linha.ProdutoId];
            item.DefinirGrupo(vistos.Add(g.ProdutoId), g.Grade, g.TotalCentavos);
            item.Atualizar();
        }

        NexusLS.App.Aparencia.GerenciadorDeDesempenho.VendaEmAndamento = !_carrinho.Vazio;
        OnPropertyChanged(nameof(CarrinhoVazio));
        OnPropertyChanged(nameof(DicaFinalizar));
        OnPropertyChanged(nameof(SubtotalTexto));
        OnPropertyChanged(nameof(ResumoItensTexto));
        OnPropertyChanged(nameof(DescontoPorPecaResumo));
        AtualizarPainel();
        SalvarRascunho();
    }

    // Código da tentativa de venda atual: nasce novo a cada carrinho vazio e viaja com o pedido.
    private Guid _chaveVenda = Guid.NewGuid();

    private void LimparCarrinho()
    {
        _chaveVenda = Guid.NewGuid();
        _carrinho = new Carrinho();
        Itens.Clear();
        ItemSelecionado = null;
        _descontoResolvido = new DescontoResolvido(0, null, 0);
        Sincronizar(); // carrinho vazio apaga o rascunho
        OnPropertyChanged(nameof(TabelaTexto));
        OnPropertyChanged(nameof(EhAtacado));
        _rascunho.Descartar();
        LimparPainel();
        if (_clienteFixo is not null) AplicarTabelaDoCliente(); // a próxima venda do cliente continua no atacado
    }

    private void MoverResultado(int passo)
    {
        if (Resultados.Count == 0) return;
        var atual = ResultadoSelecionado is null ? 0 : Resultados.IndexOf(ResultadoSelecionado);
        ResultadoSelecionado = Resultados[Math.Clamp(atual + passo, 0, Resultados.Count - 1)];
    }
}
