using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>
/// O que o leitor (ou a busca) achou na Venda atacadista rápida. <see cref="Tamanho"/> preenchido = o código era de UMA variação
/// (referência + número do tamanho): soma uma peça direto naquele tamanho. Nulo = o código era do modelo: abre a grade para
/// digitar as quantidades de cada tamanho.
/// </summary>
public sealed record LeituraAtacado(Produto Produto, IReadOnlyList<ProdutoTamanho> Grade, ProdutoTamanho? Tamanho);

/// <summary>
/// Encontra o produto da Venda atacadista rápida reaproveitando a busca que o PDV já usa (referência, código de barras, código
/// do tamanho e nome). Não cria nenhuma regra nova de código: se o código identifica um tamanho, é porque o cadastro já diz isso.
/// </summary>
public class AtacadoRapidoService
{
    private readonly ProdutoService _produtos;

    public AtacadoRapidoService(ProdutoService produtos) => _produtos = produtos;

    /// <summary>Nulo se não achou nada. A grade volta na ordem de venda, já com os tamanhos que o atacado aceita ("Sem tamanho" incluído).</summary>
    public async Task<LeituraAtacado?> LerAsync(string? texto)
    {
        var t = (texto ?? "").Trim();
        if (t.Length == 0) return null;

        // Código de UMA variação (ex.: 55551 = ref. 5555, tamanho 1) — só vale se não for o código exato de um produto.
        if (await _produtos.ObterPorCodigoDeTamanhoAsync(t) is { } variacao)
        {
            var gradeV = await MontarGradeAsync(variacao.Produto);
            var tamanho = gradeV.FirstOrDefault(g => g.Id == variacao.Tamanho.Id);
            if (tamanho is not null) return new LeituraAtacado(variacao.Produto, gradeV, tamanho);
        }

        var modelo = await _produtos.EscolherParaVendaAsync(t);
        if (modelo is null || !modelo.Ativo) return null;
        return new LeituraAtacado(modelo, await MontarGradeAsync(modelo), null);
    }

    private async Task<IReadOnlyList<ProdutoTamanho>> MontarGradeAsync(Produto produto)
    {
        var grade = await _produtos.ListarTamanhosAsync(produto.Id);
        if (produto.VenderSemBaixa)
            foreach (var g in grade) g.Estoque = Produto.EstoqueVirtual;
        return GradeTamanhos.OpcoesParaVenda(grade, TabelaPreco.Atacado);
    }
}

/// <summary>
/// O pedido atacadista em montagem: só existe na memória (e na tela) até a finalização. Nada baixa estoque antes disso.
/// Usa o mesmo <see cref="Carrinho"/> do PDV (tabela de atacado, limite de estoque por tamanho, preço editável por linha) e a
/// mesma gravação da venda (<see cref="VendaService.FinalizarAsync"/>, numa só transação).
/// </summary>
public class PedidoAtacado
{
    private readonly Carrinho _carrinho;
    private Venda? _vendaGravada;

    /// <summary>Pedido novo, ou refeito a partir de um carrinho restaurado do rascunho em disco.</summary>
    public PedidoAtacado(Carrinho? restaurado = null)
    {
        _carrinho = restaurado ?? new Carrinho();
        _carrinho.MudarTabela(TabelaPreco.Atacado);
    }

    /// <summary>Código desta tentativa: a mesma chave nunca grava duas vendas (Enter repetido, travamento, reenvio).</summary>
    public Guid ChaveUnica { get; private set; } = Guid.NewGuid();

    public int? ClienteId { get; set; }

    public Carrinho Carrinho => _carrinho;
    public IReadOnlyList<LinhaCarrinho> Linhas => _carrinho.Linhas;
    public IReadOnlyList<GrupoCarrinho> Grupos() => _carrinho.Grupos();
    public int TotalPecas => _carrinho.QuantidadeTotal;
    public long SubtotalCentavos => _carrinho.SubtotalCentavos;
    public bool Vazio => _carrinho.Vazio;

    /// <summary>Já virou venda? Depois disso o pedido não aceita mudança.</summary>
    public bool Finalizado => _vendaGravada is not null;

    /// <summary>
    /// Soma as quantidades de uma grade inteira. "Ou entra tudo ou não entra nada": se um tamanho passa do estoque, nada é
    /// adicionado e a mensagem diz qual. Quantidade zero ou vazia é ignorada.
    /// </summary>
    public IReadOnlyList<LinhaCarrinho> AdicionarGrade(Produto produto, IReadOnlyList<ProdutoTamanho> grade, IReadOnlyDictionary<string, int> quantidades)
    {
        GarantirAberto();
        GarantirPreco(produto);
        var pedidos = new List<(ProdutoTamanho Tamanho, int Quantidade)>();
        foreach (var (nome, quantidade) in quantidades)
        {
            if (quantidade < 0) throw new RegraDeNegocioException($"Tamanho {nome}: a quantidade não pode ser negativa.");
            if (quantidade == 0) continue;
            var t = grade.FirstOrDefault(g => string.Equals(g.Tamanho, nome, StringComparison.OrdinalIgnoreCase))
                ?? throw new RegraDeNegocioException($"O produto \"{produto.Nome}\" não tem o tamanho {nome}.");
            pedidos.Add((t, quantidade));
        }
        if (pedidos.Count == 0) throw new RegraDeNegocioException("Digite a quantidade em pelo menos um tamanho.");

        // Confere tudo antes de lançar qualquer coisa (o carrinho confere de novo, linha a linha, ao adicionar).
        var faltas = new List<string>();
        foreach (var (t, q) in pedidos)
        {
            if (produto.VenderSemBaixa) break;
            var jaTem = _carrinho.QuantidadeDe(produto.Id, t.Tamanho);
            if (jaTem + q > t.Estoque)
                faltas.Add($"{(t.EhSemTamanho ? "sem tamanho" : "tamanho " + t.Tamanho)}: pediu {q} (já no pedido: {jaTem}), em estoque: {t.Estoque}");
        }
        if (faltas.Count > 0)
            throw new RegraDeNegocioException($"Estoque insuficiente em \"{produto.Nome}\" — " + string.Join("; ", faltas) + ".");

        var linhas = new List<LinhaCarrinho>();
        foreach (var (t, q) in pedidos) linhas.Add(_carrinho.Adicionar(produto, t, q));
        return linhas;
    }

    /// <summary>Soma UMA peça de uma variação lida pelo código de barras.</summary>
    public LinhaCarrinho AdicionarPeca(Produto produto, ProdutoTamanho tamanho, int quantidade = 1)
    {
        GarantirAberto();
        GarantirPreco(produto);
        return _carrinho.Adicionar(produto, tamanho, quantidade);
    }

    /// <summary>Muda a quantidade de um produto num tamanho. Zero tira o tamanho do pedido.</summary>
    public void DefinirQuantidade(int produtoId, string tamanho, int quantidade)
    {
        GarantirAberto();
        if (quantidade < 0) throw new RegraDeNegocioException("A quantidade não pode ser negativa.");
        var linhas = _carrinho.Linhas.Where(l => l.ProdutoId == produtoId && l.Tamanho == tamanho).ToList();
        if (linhas.Count == 0) throw new RegraDeNegocioException("Este tamanho não está no pedido.");
        foreach (var extra in linhas.Skip(1)) _carrinho.Remover(extra);
        if (quantidade == 0) _carrinho.Remover(linhas[0]);
        else _carrinho.AlterarQuantidade(linhas[0], quantidade);
    }

    /// <summary>Tira o produto inteiro (todos os tamanhos) do pedido.</summary>
    public void RemoverProduto(int produtoId)
    {
        GarantirAberto();
        foreach (var l in _carrinho.Linhas.Where(l => l.ProdutoId == produtoId).ToList()) _carrinho.Remover(l);
    }

    public void Limpar()
    {
        GarantirAberto();
        _carrinho.Limpar();
    }

    /// <summary>Define o preço de UMA unidade para todos os tamanhos do produto (desconto negociado). Zero é permitido.</summary>
    public void DefinirPrecoDoProduto(int produtoId, long centavos)
    {
        GarantirAberto();
        foreach (var l in _carrinho.Linhas.Where(l => l.ProdutoId == produtoId)) _carrinho.DefinirPrecoUnitario(l, centavos);
    }

    /// <summary>
    /// Grava a venda (e baixa o estoque) de uma vez. Se algo falhar, o pedido continua inteiro e a mesma chave serve para tentar de novo.
    /// Chamar de novo depois de gravada devolve a mesma venda, sem gravar outra.
    /// </summary>
    public async Task<Venda> FinalizarAsync(VendaService vendas, FormaPagamento forma, long descontoCentavos = 0,
        long? valorRecebidoCentavos = null, int parcelas = 1, decimal? descontoPercentual = null)
    {
        if (_vendaGravada is not null) return _vendaGravada;
        if (_carrinho.Vazio) throw new RegraDeNegocioException("O pedido está vazio.");

        var pedido = new PedidoVenda(_carrinho.ParaPedido(), descontoCentavos, forma, valorRecebidoCentavos, TabelaPreco.Atacado,
            descontoPercentual, parcelas, ClienteId, ChaveUnica);
        _vendaGravada = await vendas.FinalizarAsync(pedido);
        return _vendaGravada;
    }

    /// <summary>Produto sem preço (nem de atacado nem de varejo) entraria a R$ 0,00 sem ninguém perceber: barra antes.</summary>
    private void GarantirPreco(Produto produto)
    {
        if (_carrinho.PrecoDeTabela(produto) <= 0)
            throw new RegraDeNegocioException($"O produto \"{produto.Nome}\" está sem preço. Cadastre o preço de atacado (ou de varejo) antes de vender.");
    }

    private void GarantirAberto()
    {
        if (_vendaGravada is not null) throw new RegraDeNegocioException("Este pedido já foi finalizado.");
    }
}

/// <summary>Relatório só das vendas feitas na tabela de atacado (o que a Venda atacadista rápida e o PDV em atacado gravam).</summary>
public class RelatorioAtacado
{
    private readonly IDbContextFactory<PdvDbContext> _fabrica;

    public RelatorioAtacado(IDbContextFactory<PdvDbContext> fabrica) => _fabrica = fabrica;

    public sealed record LinhaProduto(int ProdutoId, string Nome, int Pecas, long TotalCentavos);
    public sealed record LinhaTamanho(string Tamanho, int Pecas);
    public sealed record LinhaCliente(int? ClienteId, string Nome, int Vendas, int Pecas, long TotalCentavos);
    public sealed record LinhaPedido(int VendaId, DateTime DataHora, string Cliente, int Pecas, long TotalCentavos, bool Cancelada);

    public sealed record Resumo(
        long TotalCentavos, int Vendas, int Pecas, long TicketMedioCentavos,
        IReadOnlyList<LinhaProduto> Produtos, IReadOnlyList<LinhaTamanho> Tamanhos, IReadOnlyList<LinhaCliente> Clientes);

    /// <summary>Totais do período (dias inteiros, inclusive os dois). Venda cancelada nunca conta.</summary>
    public async Task<Resumo> ResumoAsync(DateTime de, DateTime ate)
    {
        var (ini, fim) = Janela(de, ate);
        await using var db = await _fabrica.CreateDbContextAsync();
        var vendas = await db.Vendas.AsNoTracking().Include(v => v.Pagamentos).Include(v => v.Itens).Include(v => v.Cliente)
            .Where(v => v.TabelaPreco == TabelaPreco.Atacado && !v.Cancelada && v.DataHora >= ini && v.DataHora < fim)
            .ToListAsync();

        var itens = vendas.SelectMany(v => v.Itens).ToList();
        var pecas = itens.Sum(i => i.Quantidade);
        var total = vendas.Sum(v => v.TotalCentavos);
        return new Resumo(
            total, vendas.Count, pecas, vendas.Count == 0 ? 0 : total / vendas.Count,
            itens.GroupBy(i => i.ProdutoId)
                .Select(g => new LinhaProduto(g.Key, g.First().NomeProduto, g.Sum(i => i.Quantidade), g.Sum(i => i.TotalCentavos)))
                .OrderByDescending(p => p.Pecas).ThenBy(p => p.Nome).ToList(),
            itens.GroupBy(i => i.Tamanho).Select(g => new LinhaTamanho(g.Key, g.Sum(i => i.Quantidade)))
                .OrderByDescending(t => t.Pecas).ThenBy(t => t.Tamanho).ToList(),
            vendas.GroupBy(v => v.ClienteId)
                .Select(g => new LinhaCliente(g.Key, g.First().Cliente?.Nome ?? "Sem cliente identificado", g.Count(),
                    g.Sum(v => v.Itens.Sum(i => i.Quantidade)), g.Sum(v => v.TotalCentavos)))
                .OrderByDescending(c => c.TotalCentavos).ToList());
    }

    /// <summary>Histórico de pedidos atacadistas do período (mais recente primeiro), com as canceladas marcadas.</summary>
    public async Task<List<LinhaPedido>> HistoricoAsync(DateTime de, DateTime ate)
    {
        var (ini, fim) = Janela(de, ate);
        await using var db = await _fabrica.CreateDbContextAsync();
        var vendas = await db.Vendas.AsNoTracking().Include(v => v.Pagamentos).Include(v => v.Itens).Include(v => v.Cliente)
            .Where(v => v.TabelaPreco == TabelaPreco.Atacado && v.DataHora >= ini && v.DataHora < fim)
            .OrderByDescending(v => v.DataHora).ThenByDescending(v => v.Id).ToListAsync();
        return vendas.Select(v => new LinhaPedido(v.Id, v.DataHora, v.Cliente?.Nome ?? "Sem cliente identificado",
            v.Itens.Sum(i => i.Quantidade), v.TotalCentavos, v.Cancelada)).ToList();
    }

    private static (DateTime Ini, DateTime Fim) Janela(DateTime de, DateTime ate) => (de.Date, ate.Date.AddDays(1));
}
