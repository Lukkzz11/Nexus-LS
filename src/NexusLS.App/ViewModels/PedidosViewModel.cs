using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Um cartão do quadro, com os textos prontos.</summary>
public record CartaoPedido(Pedido Pedido)
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    /// <summary>Relógio usado para "há quanto tempo" (os testes trocam por um relógio fixo).</summary>
    public static Func<DateTime> Agora { get; set; } = () => DateTime.Now;

    public int Id => Pedido.Id;
    public string Numero => Pedido.Numero;
    public StatusPedido Status => Pedido.Status;
    public string Cliente => Pedido.ClienteNome;
    public string Total => Dinheiro.Formatar(Pedido.TotalCentavos);
    public string Resumo
    {
        get
        {
            var pecas = Pedido.Itens.Sum(i => i.Quantidade);
            return $"{pecas} peça(s) · {RegrasPedido.Nome(Pedido.Origem)}";
        }
    }
    public string Quando => Pedido.CriadoEm.ToString("dd/MM HH:mm", PtBr);

    /// <summary>Linhas do cartão da web: "PED-... · Cliente", "2 peça(s) · R$ 179,80" e "WhatsApp · 07/12".</summary>
    public string Titulo => $"{Numero} · {Cliente}";
    public string PecasETotal => $"{Pedido.Itens.Sum(i => i.Quantidade)} peça(s) · {Total}";
    public string OrigemEData => $"{RegrasPedido.Nome(Pedido.Origem)} · {Pedido.CriadoEm.ToString("dd/MM", PtBr)}";
    public bool Cancelado => Status == StatusPedido.Cancelado;
    /// <summary>Os botões só aparecem antes de "Entregue" (e nunca no cancelado), como na web.</summary>
    public bool TemBotoes => TemProximo;

    /// <summary>Nome curto da etapa, como no quadro da web ("Pronto p/ retirada").</summary>
    public static string NomeCurto(StatusPedido s) => s == StatusPedido.ProntoRetirada ? "Pronto p/ retirada" : RegrasPedido.Nome(s);

    /// <summary>Os itens em poucas linhas: "2 × Camiseta (M)", e "+ N item(ns)" se passar de três.</summary>
    public string ItensResumo
    {
        get
        {
            var linhas = Pedido.Itens.Take(3).Select(i =>
                $"{i.Quantidade} × {i.Nome}{(i.Tamanho == Tamanhos.SemTamanho ? "" : " (" + i.Tamanho + ")")}").ToList();
            if (Pedido.Itens.Count > 3) linhas.Add($"+ {Pedido.Itens.Count - 3} item(ns)");
            return string.Join(Environment.NewLine, linhas);
        }
    }

    /// <summary>Quanto tempo faz que o pedido foi feito: "agora", "há 25 min", "há 3 h", "há 2 dias".</summary>
    public string HaQuanto => TempoDecorrido(Agora() - Pedido.CriadoEm);

    public static string TempoDecorrido(TimeSpan t)
    {
        if (t < TimeSpan.FromMinutes(1)) return "agora";
        if (t < TimeSpan.FromHours(1)) return $"há {(int)t.TotalMinutes} min";
        if (t < TimeSpan.FromDays(1)) return $"há {(int)t.TotalHours} h";
        return $"há {(int)t.TotalDays} dia(s)";
    }

    // ----- botões do próprio cartão: mudar de etapa com um clique -----

    public bool TemProximo => RegrasPedido.Proximo(Status) is not null;

    public string ProximoTexto => RegrasPedido.Proximo(Status) is { } p ? NomeCurto(p) + " ›" : "";

    /// <summary>Atalho para quem já está com tudo na mão: "Já pronto p/ retirada" nas três primeiras etapas, como na web.</summary>
    public bool PodePularParaRetirada => Status is StatusPedido.Novo or StatusPedido.EmSeparacao or StatusPedido.Separado;

    /// <summary>Texto lido pelo leitor de tela ao chegar no cartão.</summary>
    public string DescricaoAcessivel => $"{Numero}, {Cliente}, {Total}, {RegrasPedido.Nome(Status)}, {HaQuanto}";
}

public partial class ColunaPedido : ObservableObject
{
    public ColunaPedido(StatusPedido status) { Status = status; Titulo = status == StatusPedido.Cancelado ? "Cancelados" : CartaoPedido.NomeCurto(status); }

    public StatusPedido Status { get; }
    public string Titulo { get; }
    public ObservableCollection<CartaoPedido> Cartoes { get; } = new();
    public string TituloComContagem => $"{Titulo} ({Cartoes.Count})";
    public int Contagem => Cartoes.Count;
    public bool Vazia => Cartoes.Count == 0;

    /// <summary>Durante o arraste: esta etapa aceita o cartão que está sendo carregado.</summary>
    [ObservableProperty] private bool _destinoValido;

    /// <summary>Durante o arraste: o mouse está sobre esta etapa, mas ela não aceita o cartão.</summary>
    [ObservableProperty] private bool _destinoInvalido;

    /// <summary>Avisa a tela que o número de cartões (no título da coluna) mudou.</summary>
    public void AtualizarTitulo()
    {
        OnPropertyChanged(nameof(TituloComContagem));
        OnPropertyChanged(nameof(Contagem));
        OnPropertyChanged(nameof(Vazia));
    }
}

/// <summary>Uma linha do pedido em montagem.</summary>
public partial class ItemPedidoViewModel : ObservableObject
{
    private readonly Action _mudou;

    public ItemPedidoViewModel(int? produtoId, string nome, long precoCentavos, IReadOnlyList<string> tamanhos, Action mudou)
    {
        ProdutoId = produtoId;
        _nome = nome;
        Tamanhos = tamanhos;
        _tamanho = tamanhos[0];
        _precoTexto = Dinheiro.FormatarParaEdicao(precoCentavos);
        _mudou = mudou;
    }

    public int? ProdutoId { get; }
    public IReadOnlyList<string> Tamanhos { get; }
    public bool TemVariosTamanhos => Tamanhos.Count > 1;
    public bool NomeEditavel => ProdutoId is null;

    [ObservableProperty] private string _nome;
    [ObservableProperty] private string _tamanho;
    [ObservableProperty] private string _quantidadeTexto = "1";
    [ObservableProperty] private string _precoTexto;

    public int Quantidade => int.TryParse(QuantidadeTexto, out var q) && q > 0 ? q : 0;
    public long? PrecoCentavos => Dinheiro.TentarConverter(PrecoTexto, out var c) ? c : null;
    public long TotalCentavos => Quantidade * (PrecoCentavos ?? 0);
    public string TotalTexto => Dinheiro.Formatar(TotalCentavos);

    partial void OnQuantidadeTextoChanged(string value) { OnPropertyChanged(nameof(TotalTexto)); _mudou(); }
    partial void OnPrecoTextoChanged(string value) { OnPropertyChanged(nameof(TotalTexto)); _mudou(); }
}

public record OpcaoOrigem(OrigemPedido Origem, string Nome);

/// <summary>Uma etapa na faixa do detalhe: "feita" (verde), "atual" (azul) ou "futura" (cinza).</summary>
public record EtapaPedido(string Nome, string Estado);

/// <summary>
/// Tela "Pedidos": quadro por etapa (Novo → Em separação → Separado → Pronto → Entregue), detalhe do pedido escolhido,
/// avançar/voltar/cancelar, lista de separação e criação de pedidos (WhatsApp, catálogo, encomenda, balcão).
/// Venda a prazo feita no PDV já cai aqui sozinha.
/// </summary>
public partial class PedidosViewModel : ViewModelBase
{
    private readonly PedidoService _pedidos;
    private readonly ProdutoService _produtos;
    private readonly ClienteService _clientes;
    private readonly CupomService? _cupons;
    private int _versao;
    private int _versaoBusca;
    private int? _idParaSelecionar;

    public PedidosViewModel(PedidoService pedidos, ProdutoService produtos, ClienteService clientes, CupomService? cupons = null)
    {
        _pedidos = pedidos;
        _produtos = produtos;
        _clientes = clientes;
        _cupons = cupons;
        _origemSelecionada = Origens[0];
        foreach (var s in RegrasPedido.Fluxo) Colunas.Add(new ColunaPedido(s));
        Carregamento = CarregarAsync();
    }

    public Task Carregamento { get; }

    public Func<string, string?> PedirMotivo { get; set; } = _ => null;

    public ObservableCollection<ColunaPedido> Colunas { get; } = new();
    public ColunaPedido Cancelados { get; } = new(StatusPedido.Cancelado);
    public ObservableCollection<ItemOrcamentoDetalhe> DetalheItens { get; } = new();
    public ObservableCollection<string> DetalheHistorico { get; } = new();
    public ObservableCollection<EtapaPedido> DetalheEtapas { get; } = new();

    /// <summary>Origens na ordem da web (Balcão, WhatsApp, Instagram, Telefone, Catálogo online); Encomenda fica no fim.</summary>
    public IReadOnlyList<OpcaoOrigem> Origens { get; } = new[]
        {
            OrigemPedido.Balcao, OrigemPedido.WhatsApp, OrigemPedido.Instagram, OrigemPedido.Telefone, OrigemPedido.Catalogo, OrigemPedido.Encomenda
        }
        .Select(o => new OpcaoOrigem(o, RegrasPedido.Nome(o))).ToList();

    /// <summary>"5 pedidos" ao lado do título (os do quadro).</summary>
    [ObservableProperty] private string _contagemTexto = "";

    // ----- Quadro -----
    [ObservableProperty] private string _busca = "";
    [ObservableProperty] private bool _mostrarCancelados;
    [ObservableProperty] private CartaoPedido? _selecionado;

    partial void OnBuscaChanged(string value) => _ = CarregarAsync();
    partial void OnMostrarCanceladosChanged(bool value) => _ = CarregarAsync();

    // ----- Detalhe do pedido escolhido -----
    [ObservableProperty] private string _detalheTitulo = "";
    [ObservableProperty] private string _detalheCliente = "";
    [ObservableProperty] private string _detalheTotal = "";
    [ObservableProperty] private string _detalheObservacao = "";
    [ObservableProperty] private string _detalheNota = "";
    [ObservableProperty] private string _textoAvancar = "Avançar";
    [ObservableProperty] private string _textoVoltar = "Voltar";

    public bool TemSelecao => Selecionado is not null;
    public bool PodeAvancar => Selecionado is { } s && RegrasPedido.Proximo(s.Pedido.Status) is not null;
    public bool PodeVoltar => Selecionado is { } s && RegrasPedido.Anterior(s.Pedido.Status) is not null;
    public bool PodeCancelar => Selecionado is { } s && RegrasPedido.PodeCancelar(s.Pedido.Status);

    partial void OnSelecionadoChanged(CartaoPedido? value)
    {
        OnPropertyChanged(nameof(TemSelecao));
        OnPropertyChanged(nameof(PodeAvancar));
        OnPropertyChanged(nameof(PodeVoltar));
        OnPropertyChanged(nameof(PodeCancelar));
        _ = MostrarDetalheAsync(value);
    }

    private async Task MostrarDetalheAsync(CartaoPedido? cartao)
    {
        DetalheItens.Clear();
        DetalheHistorico.Clear();
        DetalheEtapas.Clear();
        if (cartao is null) { DetalheTitulo = DetalheCliente = DetalheTotal = DetalheObservacao = DetalheNota = ""; return; }

        Pedido p;
        try { p = await _pedidos.ObterAsync(cartao.Id); }
        catch (RegraDeNegocioException) { return; }
        if (Selecionado?.Id != cartao.Id) return; // a seleção mudou enquanto carregava

        DetalheTitulo = $"Pedido {p.Numero} · {p.ClienteNome}";
        DetalheCliente = p.ClienteNome + (string.IsNullOrWhiteSpace(p.ClienteTelefone) ? "" : $" · {p.ClienteTelefone}");
        DetalheTotal = Dinheiro.Formatar(p.TotalCentavos);
        DetalheObservacao = p.Status == StatusPedido.Cancelado && !string.IsNullOrWhiteSpace(p.MotivoCancelamento)
            ? $"Cancelado: {p.MotivoCancelamento}" : p.Observacao ?? "";
        DetalheNota = string.Join(" · ", new[] { p.ClienteTelefone?.Trim() ?? "", DetalheObservacao.Trim() }.Where(t => t.Length > 0));
        foreach (var i in p.Itens)
            DetalheItens.Add(new ItemOrcamentoDetalhe(i.Nome + (i.Tamanho == Tamanhos.SemTamanho ? "" : " " + i.Tamanho), i.Quantidade,
                Dinheiro.Formatar(i.TotalCentavos)));
        var atual = RegrasPedido.Fluxo.ToList().IndexOf(p.Status);
        for (var k = 0; k < RegrasPedido.Fluxo.Count; k++)
            DetalheEtapas.Add(new EtapaPedido(CartaoPedido.NomeCurto(RegrasPedido.Fluxo[k]),
                p.Status == StatusPedido.Cancelado ? "futura" : k < atual ? "feita" : k == atual ? "atual" : "futura"));
        foreach (var h in p.Historico.OrderBy(x => x.DataHora).ThenBy(x => x.Id))
            DetalheHistorico.Add($"{h.DataHora:dd/MM HH:mm} · {RegrasPedido.Nome(h.Status)}{(string.IsNullOrWhiteSpace(h.Operador) ? "" : " · " + h.Operador)}");

        var proximo = RegrasPedido.Proximo(p.Status);
        var anterior = RegrasPedido.Anterior(p.Status);
        TextoAvancar = proximo is null ? "Avançar" : CartaoPedido.NomeCurto(proximo.Value) + " ›";
        TextoVoltar = anterior is null ? "Voltar" : "‹ " + CartaoPedido.NomeCurto(anterior.Value);
    }

    [RelayCommand]
    private void Selecionar(CartaoPedido? cartao) => Selecionado = cartao;

    // ================= quadro =================

    [RelayCommand]
    private Task CarregarAsync() => ExecutarAsync(async () =>
    {
        var versao = ++_versao;
        var lista = await _pedidos.ListarAsync(new FiltroPedidos(Texto: Busca));
        if (versao != _versao) return;

        var idSelecionado = _idParaSelecionar ?? Selecionado?.Id;
        _idParaSelecionar = null;
        foreach (var c in Colunas) c.Cartoes.Clear();
        Cancelados.Cartoes.Clear();
        foreach (var p in lista)
        {
            var cartao = new CartaoPedido(p);
            if (p.Status == StatusPedido.Cancelado) { if (MostrarCancelados) Cancelados.Cartoes.Add(cartao); }
            else Colunas.First(c => c.Status == p.Status).Cartoes.Add(cartao);
        }
        foreach (var c in Colunas) c.AtualizarTitulo();
        Cancelados.AtualizarTitulo();
        var total = Colunas.Sum(c => c.Cartoes.Count) + Cancelados.Cartoes.Count;
        ContagemTexto = total == 1 ? "1 pedido" : $"{total} pedidos";
        Selecionado = Colunas.SelectMany(c => c.Cartoes).Concat(Cancelados.Cartoes).FirstOrDefault(c => c.Id == idSelecionado);
    });

    /// <summary>O botão do cartão: avança uma etapa sem precisar abrir o pedido.</summary>
    [RelayCommand]
    private Task AvancarCartaoAsync(CartaoPedido? cartao) => ExecutarAsync(async () =>
    {
        if (cartao is not { TemProximo: true }) return;
        var depois = await _pedidos.AvancarAsync(cartao.Id);
        _idParaSelecionar = cartao.Id;
        await CarregarAsync();
        MostrarSucesso($"Pedido {depois.Numero}: {RegrasPedido.Nome(depois.Status)}.");
    });

    /// <summary>Leva direto para "Pronto para retirada". Cada etapa do caminho fica no histórico, como se fosse uma a uma.</summary>
    [RelayCommand]
    private Task ProntoParaRetiradaAsync(CartaoPedido? cartao) => ExecutarAsync(async () =>
    {
        if (cartao is not { PodePularParaRetirada: true }) return;
        var depois = await _pedidos.AvancarAsync(cartao.Id);
        while (depois.Status != StatusPedido.ProntoRetirada && RegrasPedido.Proximo(depois.Status) is not null)
            depois = await _pedidos.AvancarAsync(cartao.Id);
        _idParaSelecionar = cartao.Id;
        await CarregarAsync();
        MostrarSucesso($"Pedido {depois.Numero}: {RegrasPedido.Nome(depois.Status)}.");
    });

    [RelayCommand]
    private Task AvancarAsync() => ExecutarAsync(async () =>
    {
        if (Selecionado is not { } s || !PodeAvancar) return;
        var depois = await _pedidos.AvancarAsync(s.Id);
        _idParaSelecionar = s.Id;
        await CarregarAsync();
        MostrarSucesso($"Pedido {depois.Numero}: {RegrasPedido.Nome(depois.Status)}.");
    });

    [RelayCommand]
    private Task VoltarAsync() => ExecutarAsync(async () =>
    {
        if (Selecionado is not { } s || !PodeVoltar) return;
        var depois = await _pedidos.VoltarAsync(s.Id);
        _idParaSelecionar = s.Id;
        await CarregarAsync();
        MostrarSucesso($"Pedido {depois.Numero}: {RegrasPedido.Nome(depois.Status)}.");
    });

    /// <summary>
    /// Arrastar e soltar: move o pedido para a etapa vizinha (a mesma regra dos botões Avançar e Voltar; não pula etapa).
    /// Soltar em "Cancelados" pede o motivo, como o botão Cancelar. Recusas aparecem como mensagem.
    /// </summary>
    public Task MoverPedidoAsync(int pedidoId, StatusPedido destino) => ExecutarAsync(async () =>
    {
        var cartao = Colunas.SelectMany(c => c.Cartoes).Concat(Cancelados.Cartoes).FirstOrDefault(c => c.Id == pedidoId)
            ?? throw new RegraDeNegocioException("Pedido não encontrado no quadro.");
        if (RegrasPedido.MotivoDeNaoPoderMover(cartao.Status, destino) is { } motivoRecusa)
        {
            if (cartao.Status != destino) throw new RegraDeNegocioException(motivoRecusa);
            return; // soltou na mesma etapa: nada a fazer
        }

        Pedido depois;
        if (destino == StatusPedido.Cancelado)
        {
            var motivo = PedirMotivo($"Por que cancelar o pedido {cartao.Numero}?");
            if (motivo is null) return;
            depois = await _pedidos.CancelarAsync(pedidoId, motivo);
            MostrarCancelados = true;
        }
        else if (RegrasPedido.Proximo(cartao.Status) == destino) depois = await _pedidos.AvancarAsync(pedidoId);
        else depois = await _pedidos.VoltarAsync(pedidoId);

        _idParaSelecionar = pedidoId;
        await CarregarAsync();
        MostrarSucesso($"Pedido {depois.Numero}: {RegrasPedido.Nome(depois.Status)}.");
    });

    /// <summary>A coluna aceita o pedido que está sendo arrastado? Atualiza o destaque (verde/vermelho) de todas as colunas.</summary>
    public void MarcarDestinos(StatusPedido? origem, ColunaPedido? sobre)
    {
        foreach (var c in Colunas.Append(Cancelados))
        {
            var pode = origem is { } o && RegrasPedido.MotivoDeNaoPoderMover(o, c.Status) is null;
            c.DestinoValido = pode;
            c.DestinoInvalido = origem is not null && !pode && ReferenceEquals(sobre, c) && origem != c.Status;
        }
    }

    [RelayCommand]
    private Task CancelarPedidoAsync() => ExecutarAsync(async () =>
    {
        if (Selecionado is not { } s || !PodeCancelar) return;
        var motivo = PedirMotivo($"Por que cancelar o pedido {s.Numero}?");
        if (motivo is null) return;
        await _pedidos.CancelarAsync(s.Id, motivo);
        _idParaSelecionar = s.Id;
        MostrarCancelados = true; // para o pedido cancelado continuar à vista
        await CarregarAsync();
        MostrarSucesso($"Pedido {s.Numero} cancelado (continua no histórico).");
    });

    [RelayCommand]
    private Task ImprimirListaAsync() => ExecutarAsync(async () =>
    {
        if (Selecionado is not { } s) return;
        if (_cupons is null) throw new RegraDeNegocioException("A impressão não está disponível.");
        await _cupons.ImprimirListaSeparacaoAsync(s.Id);
        MostrarSucesso($"Lista de separação do pedido {s.Numero} enviada para a impressora.");
    });

    // ================= novo pedido =================

    [ObservableProperty] private bool _formAberto;
    [ObservableProperty] private OpcaoOrigem _origemSelecionada;
    [ObservableProperty] private Cliente? _clienteCadastrado;
    [ObservableProperty] private string _clienteNome = "";
    [ObservableProperty] private string _clienteTelefone = "";
    [ObservableProperty] private string _observacao = "";
    [ObservableProperty] private string _buscaProduto = "";
    [ObservableProperty] private Produto? _resultadoSelecionado;
    [ObservableProperty] private string _totalForm = "R$ 0,00";

    public ObservableCollection<Cliente> Clientes { get; } = new();
    public ObservableCollection<Produto> Resultados { get; } = new();
    public ObservableCollection<ItemPedidoViewModel> ItensForm { get; } = new();
    public bool TemItensForm => ItensForm.Count > 0;
    public bool SemClienteCadastrado => ClienteEscolhido is null;
    public bool SemItensForm => ItensForm.Count == 0;
    private Cliente? ClienteEscolhido => ClienteCadastrado is { Id: > 0 } c ? c : null;

    partial void OnBuscaProdutoChanged(string value) => _ = BuscarProdutosAsync();
    partial void OnClienteCadastradoChanged(Cliente? value)
    {
        OnPropertyChanged(nameof(SemClienteCadastrado));
        if (value is not { Id: > 0 }) return;
        ClienteNome = value.Nome;
        ClienteTelefone = value.Telefone ?? "";
    }

    [RelayCommand]
    private Task NovoPedidoAsync() => ExecutarAsync(async () =>
    {
        LimparForm();
        Clientes.Clear();
        Clientes.Add(OrcamentosViewModel.Nenhum);
        foreach (var c in await _clientes.BuscarAsync(null)) Clientes.Add(c);
        ClienteCadastrado = OrcamentosViewModel.Nenhum;
        FormAberto = true;
        Mensagem = "";
    });

    [RelayCommand]
    private void FecharForm()
    {
        FormAberto = false;
        LimparForm();
    }

    private void LimparForm()
    {
        ItensForm.Clear();
        ClienteCadastrado = Clientes.Count > 0 ? OrcamentosViewModel.Nenhum : null;
        ClienteNome = ClienteTelefone = Observacao = BuscaProduto = "";
        OrigemSelecionada = Origens[0];
        Resultados.Clear();
        RecalcularForm();
    }

    private async Task BuscarProdutosAsync()
    {
        var versao = ++_versaoBusca;
        if (string.IsNullOrWhiteSpace(BuscaProduto)) { Resultados.Clear(); return; }
        var lista = await _produtos.BuscarAsync(BuscaProduto);
        if (versao != _versaoBusca) return;
        Resultados.Clear();
        foreach (var p in lista.Take(8)) Resultados.Add(p);
        ResultadoSelecionado = Resultados.FirstOrDefault();
    }

    [RelayCommand]
    private Task AdicionarProdutoAsync() => ExecutarAsync(async () =>
    {
        if (ResultadoSelecionado is null && !string.IsNullOrWhiteSpace(BuscaProduto))
            ResultadoSelecionado = (await _produtos.BuscarAsync(BuscaProduto)).FirstOrDefault();
        if (ResultadoSelecionado is not { } produto)
        {
            MostrarErro("Não achei esse produto. Use \"Item sem cadastro\" para um serviço ou encomenda.");
            return;
        }

        var tamanhos = (await _produtos.ListarTamanhosAsync(produto.Id)).Select(t => t.Tamanho).ToList();
        var reais = tamanhos.Where(t => t != Tamanhos.SemTamanho).ToList();
        var opcoes = reais.Count > 0 ? reais : new List<string> { Tamanhos.SemTamanho };

        var existente = ItensForm.FirstOrDefault(i => i.ProdutoId == produto.Id && i.Tamanho == opcoes[0]);
        if (existente is not null) existente.QuantidadeTexto = (existente.Quantidade + 1).ToString();
        else ItensForm.Add(new ItemPedidoViewModel(produto.Id, produto.Nome, produto.PrecoVendaCentavos, opcoes, RecalcularForm));

        BuscaProduto = "";
        Resultados.Clear();
        Mensagem = "";
        RecalcularForm();
    });

    [RelayCommand]
    private void AdicionarItemLivre()
    {
        ItensForm.Add(new ItemPedidoViewModel(null, "", 0, new[] { Tamanhos.SemTamanho }, RecalcularForm));
        RecalcularForm();
    }

    [RelayCommand]
    private void RemoverItem(ItemPedidoViewModel? item)
    {
        if (item is null) return;
        ItensForm.Remove(item);
        RecalcularForm();
    }

    private void RecalcularForm()
    {
        TotalForm = Dinheiro.Formatar(ItensForm.Sum(i => i.TotalCentavos));
        OnPropertyChanged(nameof(TemItensForm));
        OnPropertyChanged(nameof(SemItensForm));
    }

    [RelayCommand]
    private Task SalvarPedidoAsync() => ExecutarAsync(async () =>
    {
        var itens = new List<ItemPedidoDados>();
        foreach (var i in ItensForm)
        {
            if (i.Quantidade <= 0) throw new RegraDeNegocioException($"Informe a quantidade de \"{i.Nome}\" (número inteiro maior que zero).");
            if (i.PrecoCentavos is not long preco) throw new RegraDeNegocioException($"Informe o preço de \"{i.Nome}\". Exemplo: 49,90");
            itens.Add(new ItemPedidoDados(i.ProdutoId, i.Quantidade, i.Nome, preco, i.Tamanho));
        }

        var pedido = await _pedidos.CriarAsync(new DadosPedido(
            OrigemSelecionada.Origem, itens, ClienteEscolhido?.Id, ClienteNome, ClienteTelefone, Observacao));

        FormAberto = false;
        LimparForm();
        _idParaSelecionar = pedido.Id;
        await CarregarAsync();
        MostrarSucesso($"Pedido {pedido.Numero} criado.");
    });
}
