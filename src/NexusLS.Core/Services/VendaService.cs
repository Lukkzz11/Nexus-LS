using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

public partial class VendaService
{
    private readonly IDbContextFactory<PdvDbContext> _fabrica;
    private readonly Func<DateTime> _agora;

    /// <param name="agora">Relógio. Nos testes passamos uma data fixa; no app, o padrão é DateTime.Now.</param>
    public VendaService(IDbContextFactory<PdvDbContext> fabrica, Func<DateTime>? agora = null)
    {
        _fabrica = fabrica;
        _agora = agora ?? (() => DateTime.Now);
    }

    private static long PrecoDeTabela(Produto produto, IReadOnlyDictionary<Guid, PrecoLoja> precosLoja, TabelaPreco tabela)
    {
        if (!precosLoja.TryGetValue(produto.Guid, out var loja)) return produto.PrecoPara(tabela);
        var atacado = loja.PrecoAtacadoCentavos > 0 ? loja.PrecoAtacadoCentavos : produto.PrecoAtacadoCentavos;
        return tabela == TabelaPreco.Atacado && atacado > 0 ? atacado : loja.PrecoVarejoCentavos;
    }

    /// <summary>
    /// Grava a venda e dá baixa no estoque (por produto e tamanho) NA MESMA TRANSAÇÃO. Uma transação é um
    /// "tudo ou nada": se qualquer passo falhar, o banco volta ao estado anterior e nada fica pela metade.
    /// </summary>
    public async Task<Venda> FinalizarAsync(PedidoVenda pedido)
    {
        // 1) Validações que não dependem do banco.
        ValidarPedido(pedido);

        // Linhas iguais (mesmo produto, tamanho e preço) viram uma só, somando as quantidades.
        // Linha com total editado nunca se junta a outra: o total vale para aquela linha.
        var grupos = pedido.Itens
            .Select((item, indice) => (item, indice))
            .GroupBy(x => (
                x.item.ProdutoId,
                Tamanho: NomeTamanho(x.item.Tamanho),
                x.item.PrecoUnitarioCentavos,
                x.item.TotalLinhaCentavos,
                Separador: x.item.TotalLinhaCentavos is null ? -1 : x.indice))
            .Select(g => (Chave: g.Key, Quantidade: g.Sum(x => x.item.Quantidade)))
            .ToList();

        await using var db = await _fabrica.CreateDbContextAsync();

        // Mesma tentativa chegando de novo (Enter repetido, reenvio): devolve a venda que já existe, sem gravar outra.
        if (pedido.ChaveUnica is Guid chaveDaTentativa)
        {
            var existente = await db.Vendas.Include(v => v.Itens).Include(v => v.Pagamentos).AsNoTracking().FirstOrDefaultAsync(v => v.ChaveUnica == chaveDaTentativa);
            if (existente is not null) return existente;
        }

        await using var transacao = await db.Database.BeginTransactionAsync();

        var ids = grupos.Select(g => g.Chave.ProdutoId).Distinct().ToList();
        var produtos = await db.Produtos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var linhas = await db.TamanhosProduto.Where(t => ids.Contains(t.ProdutoId)).ToListAsync();
        // Preço da loja (recebido da nuvem), quando existe: vale no lugar do preço do cadastro, que não é alterado.
        var guidsDosProdutos = produtos.Values.Select(p => p.Guid).ToList();
        var precosLoja = guidsDosProdutos.Count == 0 ? new Dictionary<Guid, PrecoLoja>()
            : await db.PrecosLoja.AsNoTracking().Where(x => guidsDosProdutos.Contains(x.ProdutoGuid)).ToDictionaryAsync(x => x.ProdutoGuid);

        // 2) Produto e tamanho precisam existir; o produto precisa estar ativo.
        foreach (var (chave, _) in grupos)
        {
            if (!produtos.TryGetValue(chave.ProdutoId, out var produto))
                throw new RegraDeNegocioException("Produto do carrinho não encontrado.");
            if (!produto.Ativo)
                throw new RegraDeNegocioException($"O produto \"{produto.Nome}\" está desativado.");
            if (!linhas.Any(t => t.ProdutoId == chave.ProdutoId && t.Tamanho == chave.Tamanho))
                throw new RegraDeNegocioException($"O produto \"{produto.Nome}\" não tem o tamanho {chave.Tamanho}.");
        }

        // 3) Estoque: soma o que foi pedido de cada produto+tamanho (mesmo em linhas com preços diferentes).
        var faltas = new List<string>();
        foreach (var demanda in grupos.GroupBy(g => (g.Chave.ProdutoId, g.Chave.Tamanho)))
        {
            if (produtos[demanda.Key.ProdutoId].VenderSemBaixa) continue; // sem controle de estoque
            var pedidoTotal = demanda.Sum(g => g.Quantidade);
            var linha = linhas.First(t => t.ProdutoId == demanda.Key.ProdutoId && t.Tamanho == demanda.Key.Tamanho);
            if (linha.Estoque < pedidoTotal)
            {
                var onde = linha.EhSemTamanho ? "" : $" tamanho {linha.Tamanho}";
                faltas.Add($"\"{produtos[demanda.Key.ProdutoId].Nome}\"{onde} (pedido: {pedidoTotal}, em estoque: {linha.Estoque})");
            }
        }
        if (faltas.Count > 0)
            throw new RegraDeNegocioException("Estoque insuficiente para: " + string.Join("; ", faltas) + ".");

        // 4) Monta a venda.
        var operador = await NomeDoOperadorAsync(db);
        var venda = new Venda
        {
            Operador = operador,
            DataHora = _agora(),
            FormaPagamento = pedido.FormaPagamento,
            TabelaPreco = pedido.TabelaPreco,
            Parcelas = pedido.Parcelas,
            ParcelasPrazo = ParcelasPrazoDoPedido(pedido),
            ChaveUnica = pedido.ChaveUnica,
            // O id global da venda é a chave de idempotência quando existe (a mesma venda repetida cai no mesmo documento remoto)
            Guid = pedido.ChaveUnica ?? Guid.NewGuid()
        };

        foreach (var (chave, quantidade) in grupos)
        {
            var produto = produtos[chave.ProdutoId];
            long total, unitario;

            if (chave.TotalLinhaCentavos is long totalEditado)
            {
                total = totalEditado;
                unitario = (long)Math.Round(total / (decimal)quantidade, MidpointRounding.AwayFromZero);
            }
            else
            {
                unitario = chave.PrecoUnitarioCentavos ?? PrecoDeTabela(produto, precosLoja, pedido.TabelaPreco);
                total = unitario * quantidade;
            }

            venda.Itens.Add(new ItemVenda
            {
                ProdutoId = produto.Id,
                NomeProduto = produto.Nome,           // cópia do nome e do preço no momento da venda
                Tamanho = chave.Tamanho,
                PrecoUnitarioCentavos = unitario,
                Quantidade = quantidade,
                TotalCentavos = total,
                BaixouEstoque = !produto.VenderSemBaixa,
                CustoUnitarioCentavos = produto.PrecoCustoCentavos
            });
        }

        venda.SubtotalCentavos = venda.Itens.Sum(i => i.TotalCentavos);
        venda.ClienteId = await ValidarClienteAsync(db, pedido);
        var desconto = CalcularDesconto(venda, pedido);
        await AplicarValeAsync(db, venda, pedido, venda.SubtotalCentavos - desconto);
        CalcularPagamento(venda, pedido, desconto);
        if (venda.ValorAPrazoCentavos > 0 && venda.ClienteId is int clienteId)
            await ValidarLimiteAsync(db, clienteId, venda.ValorAPrazoCentavos);

        // 5) 1º passo: grava a venda para o banco gerar o Id dela.
        db.Vendas.Add(venda);
        await db.SaveChangesAsync();

        // 6) 2º passo: baixa o estoque do tamanho e do produto, e registra as movimentações ligadas à venda.
        foreach (var item in venda.Itens.Where(i => i.BaixouEstoque))
        {
            produtos[item.ProdutoId].EstoqueAtual -= item.Quantidade;
            linhas.First(t => t.ProdutoId == item.ProdutoId && t.Tamanho == item.Tamanho).Estoque -= item.Quantidade;
            db.Movimentacoes.Add(new MovimentacaoEstoque
            {
                ProdutoId = item.ProdutoId,
                DataHora = venda.DataHora,
                Tipo = TipoMovimentacao.Venda,
                Quantidade = -item.Quantidade,
                Tamanho = item.Tamanho,
                Motivo = $"Venda #{venda.Id}",
                VendaId = venda.Id
            });
        }
        await db.SaveChangesAsync();

        // Venda no cheque: o cheque fica pendente ("em compensação") até ser compensado; os dados dele se completam depois.
        if (venda.FormaPagamento == FormaPagamento.Cheque)
        {
            var emitente = venda.ClienteId is int cheId
                ? await db.Clientes.AsNoTracking().Where(c => c.Id == cheId).Select(c => c.Nome).FirstOrDefaultAsync()
                : null;
            db.ChequesRecebidos.Add(ChequeService.NovoPendente(venda.TotalCentavos, venda.DataHora, emitente, venda.Id, null));
            await db.SaveChangesAsync();
        }

        // 7) Venda a prazo (inteira ou em parte) também vira pedido (acompanhamento de separação e entrega), na mesma transação.
        if (venda.ValorAPrazoCentavos > 0)
        {
            var cliente = venda.ClienteId is int cid ? await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cid) : null;
            var pedidoDaVenda = PedidoService.DaVenda(venda, cliente?.Nome, cliente?.Telefone, venda.DataHora, operador);
            db.Pedidos.Add(pedidoDaVenda);
            await db.SaveChangesAsync();
            PedidoService.FinalizarNumero(pedidoDaVenda);
            await db.SaveChangesAsync();
        }

        await transacao.CommitAsync(); // só aqui as mudanças viram definitivas
        return venda;
    }

    /// <summary>
    /// Cancela a venda. O registro NUNCA é apagado: fica marcado como cancelado, com o motivo (obrigatório),
    /// quem cancelou e quando. Os itens voltam ao estoque, a não ser que se escolha não devolver
    /// (por exemplo, peça danificada ou já entregue).
    /// </summary>
    /// <param name="canceladoPor">Nome de quem cancela; se vazio, vale o operador configurado.</param>
    public async Task<Venda> CancelarAsync(int vendaId, string motivo, bool devolverEstoque = true, string? canceladoPor = null)
    {
        motivo = (motivo ?? "").Trim();
        if (motivo.Length < 3)
            throw new RegraDeNegocioException("Informe o motivo do cancelamento (pelo menos 3 letras).");

        await using var db = await _fabrica.CreateDbContextAsync();
        await using var transacao = await db.Database.BeginTransactionAsync();

        var venda = await db.Vendas.Include(v => v.Itens).FirstOrDefaultAsync(v => v.Id == vendaId)
            ?? throw new RegraDeNegocioException("Venda não encontrada.");
        if (venda.Cancelada)
            throw new RegraDeNegocioException("Esta venda já está cancelada.");
        if (await TrocaService.TemDevolucaoAsync(db, venda.Id))
            throw new RegraDeNegocioException(
                "Esta venda teve troca (peças devolvidas e vale-troca entregue). Cancele a troca antes, na tela Trocas, se o vale não foi usado.");

        if (venda.ValorAPrazoCentavos > 0 && venda.ClienteId is int cid)
        {
            var titulo = (await ClienteService.ContaAsync(db, cid)).DaVenda(venda.Id);
            if (titulo is { PagoCentavos: > 0 })
                throw new RegraDeNegocioException(
                    $"Esta venda a prazo já recebeu {Dinheiro.Formatar(titulo.PagoCentavos)} em pagamentos e não pode ser cancelada.");
        }

        // O dinheiro desta venda já entrou numa conta? Então o estorno vem antes (senão o saldo ficaria com dinheiro de venda cancelada).
        if (await db.LiquidacoesCartao.AnyAsync(l => l.VendaId == venda.Id && !l.Cancelada))
            throw new RegraDeNegocioException("O cartão desta venda já foi liquidado (o dinheiro entrou na conta). Estorne a liquidação antes de cancelar a venda.");
        var cheques = await db.ChequesRecebidos.Where(c => c.VendaId == venda.Id).ToListAsync();
        if (cheques.Any(c => c.Situacao == SituacaoCheque.Compensado))
            throw new RegraDeNegocioException("O cheque desta venda já foi compensado (o dinheiro entrou na conta). Não dá para cancelar a venda por aqui.");

        var agora = _agora();
        foreach (var cheque in cheques.Where(c => c.Situacao != SituacaoCheque.Cancelado))
            cheque.Situacao = SituacaoCheque.Cancelado;
        var ids = venda.Itens.Select(i => i.ProdutoId).ToList();
        var produtos = await db.Produtos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var grades = await db.TamanhosProduto.Where(t => ids.Contains(t.ProdutoId)).ToListAsync();

        foreach (var item in devolverEstoque ? venda.Itens.Where(i => i.BaixouEstoque).ToList() : new List<ItemVenda>())
        {
            produtos[item.ProdutoId].EstoqueAtual += item.Quantidade;

            // Devolve ao tamanho de onde saiu. Se o tamanho foi removido da grade depois da venda, ele é recriado.
            var linha = grades.FirstOrDefault(t => t.ProdutoId == item.ProdutoId && t.Tamanho == item.Tamanho);
            if (linha is null)
            {
                linha = new ProdutoTamanho { ProdutoId = item.ProdutoId, Tamanho = item.Tamanho, Estoque = 0 };
                db.TamanhosProduto.Add(linha);
                grades.Add(linha);
            }
            linha.Estoque += item.Quantidade;

            db.Movimentacoes.Add(new MovimentacaoEstoque
            {
                ProdutoId = item.ProdutoId,
                DataHora = agora,
                Tipo = TipoMovimentacao.CancelamentoVenda,
                Quantidade = item.Quantidade,
                Tamanho = item.Tamanho,
                Motivo = $"Cancelamento da venda #{venda.Id}: {motivo}",
                VendaId = venda.Id
            });
        }

        venda.Cancelada = true;
        venda.DataCancelamento = agora;
        venda.MotivoCancelamento = motivo;
        venda.CanceladoPor = string.IsNullOrWhiteSpace(canceladoPor) ? await NomeDoOperadorAsync(db) : canceladoPor.Trim();
        venda.EstoqueDevolvido = devolverEstoque;

        // O pedido que nasceu desta venda (a prazo) é cancelado junto.
        var pedidos = await db.Pedidos.Include(p => p.Historico)
            .Where(p => p.VendaId == venda.Id && p.Status != StatusPedido.Cancelado).ToListAsync();
        foreach (var p in pedidos)
        {
            p.Status = StatusPedido.Cancelado;
            p.MotivoCancelamento = $"Venda #{venda.Id} cancelada: {motivo}";
            p.AtualizadoEm = agora;
            p.Historico.Add(new EventoPedido { Status = StatusPedido.Cancelado, DataHora = agora, Operador = venda.CanceladoPor, Observacao = p.MotivoCancelamento });
        }

        AtividadeService.Registrar(db, TipoAtividade.VendaCancelada,
            $"Cancelou a venda #{venda.Id} ({Dinheiro.Formatar(venda.TotalCentavos)}): {motivo}"
            + (devolverEstoque ? "" : " (estoque não devolvido)")
            + (venda.ValeTrocaCentavos > 0 ? $"; {Dinheiro.Formatar(venda.ValeTrocaCentavos)} voltaram ao vale-troca" : ""),
            $"Venda #{venda.Id}", venda.CanceladoPor, agora);

        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return venda;
    }

    /// <summary>
    /// Troca (ou tira) o cliente de uma venda já feita. Venda cancelada não muda. Venda a prazo precisa sempre de um
    /// cliente, e só troca de cliente se ainda não recebeu pagamento (a dívida acompanha a venda para o novo cliente).
    /// </summary>
    public async Task<Venda> AlterarClienteAsync(int vendaId, int? novoClienteId)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var venda = await db.Vendas.FirstOrDefaultAsync(v => v.Id == vendaId)
            ?? throw new RegraDeNegocioException("Venda não encontrada.");
        if (venda.Cancelada)
            throw new RegraDeNegocioException("Venda cancelada não pode mudar de cliente.");
        if (venda.ClienteId == novoClienteId) return venda;

        string? nomeNovo = null;
        if (novoClienteId is int novo)
        {
            var cliente = await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == novo)
                ?? throw new RegraDeNegocioException("Cliente não encontrado.");
            nomeNovo = cliente.Nome;
        }

        if (venda.ValorAPrazoCentavos > 0)
        {
            if (novoClienteId is null)
                throw new RegraDeNegocioException("Venda a prazo precisa de um cliente. Escolha quem vai pagar.");
            if (venda.ClienteId is int antigo)
            {
                var titulo = (await ClienteService.ContaAsync(db, antigo)).DaVenda(venda.Id);
                if (titulo is { PagoCentavos: > 0 })
                    throw new RegraDeNegocioException(
                        $"Esta venda a prazo já recebeu {Dinheiro.Formatar(titulo.PagoCentavos)} em pagamentos e não pode mudar de cliente.");
            }
        }

        var nomeAntigo = venda.ClienteId is int id
            ? await db.Clientes.AsNoTracking().Where(c => c.Id == id).Select(c => c.Nome).FirstOrDefaultAsync()
            : null;
        venda.ClienteId = novoClienteId;
        AtividadeService.Registrar(db, TipoAtividade.ClienteDaVendaAlterado,
            $"Trocou o cliente da venda #{venda.Id}: {nomeAntigo ?? "Consumidor final"} → {nomeNovo ?? "Consumidor final"}",
            $"Venda #{venda.Id}", await NomeDoOperadorAsync(db), _agora());
        await db.SaveChangesAsync();
        await db.Entry(venda).Reference(v => v.Cliente).LoadAsync();
        return venda;
    }

    /// <summary>
    /// Quantas peças de cada produto saíram nos últimos <paramref name="dias"/> dias (vendas não canceladas), para a coluna
    /// "Vendeu 30d" do estoque. Produto sem venda não aparece no dicionário.
    /// </summary>
    public async Task<Dictionary<int, int>> VendidosPorProdutoAsync(int dias = 30)
    {
        var desde = _agora().Date.AddDays(-dias);
        await using var db = await _fabrica.CreateDbContextAsync();
        var itens = await db.Vendas.AsNoTracking()
            .Where(v => !v.Cancelada && v.DataHora >= desde)
            .SelectMany(v => v.Itens)
            .Select(i => new { i.ProdutoId, i.Quantidade })
            .ToListAsync();
        return itens.GroupBy(i => i.ProdutoId).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantidade));
    }

    /// <summary>Peças vendidas de um produto nos últimos dias, por tamanho (vendas canceladas não contam).</summary>
    public async Task<Dictionary<string, int>> VendidosPorTamanhoAsync(int produtoId, int dias = 30)
    {
        var desde = _agora().Date.AddDays(-dias);
        await using var db = await _fabrica.CreateDbContextAsync();
        var itens = await db.Vendas.AsNoTracking()
            .Where(v => !v.Cancelada && v.DataHora >= desde)
            .SelectMany(v => v.Itens)
            .Where(i => i.ProdutoId == produtoId)
            .Select(i => new { i.Tamanho, i.Quantidade })
            .ToListAsync();
        return itens.GroupBy(i => i.Tamanho).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantidade));
    }

    /// <summary>
    /// Total vendido por dia (vendas válidas) de <paramref name="de"/> até <paramref name="ate"/> (inclusive), opcionalmente
    /// só de um operador. Dias sem venda não aparecem.
    /// </summary>
    public async Task<Dictionary<DateTime, long>> TotaisPorDiaAsync(DateTime de, DateTime ate, string? operador = null)
    {
        var inicio = de.Date;
        var fim = ate.Date.AddDays(1);
        await using var db = await _fabrica.CreateDbContextAsync();
        var q = db.Vendas.AsNoTracking().Where(v => !v.Cancelada && v.DataHora >= inicio && v.DataHora < fim);
        if (!string.IsNullOrWhiteSpace(operador)) q = q.Where(v => v.Operador == operador);
        var linhas = await q.Select(v => new { v.DataHora, v.TotalCentavos }).ToListAsync();
        return linhas.GroupBy(v => v.DataHora.Date).ToDictionary(g => g.Key, g => g.Sum(v => v.TotalCentavos));
    }

    /// <summary>Hora e valor de cada venda válida entre as datas (inclusive), da mais antiga para a mais nova.</summary>
    public async Task<List<(DateTime Hora, long Centavos)>> ListarHorariosAsync(DateTime de, DateTime ate)
    {
        var inicio = de.Date;
        var fim = ate.Date.AddDays(1);
        await using var db = await _fabrica.CreateDbContextAsync();
        var linhas = await db.Vendas.AsNoTracking().Where(v => !v.Cancelada && v.DataHora >= inicio && v.DataHora < fim)
            .OrderBy(v => v.DataHora).Select(v => new { v.DataHora, v.TotalCentavos }).ToListAsync();
        return linhas.Select(v => (v.DataHora, v.TotalCentavos)).ToList();
    }

    /// <summary>Uma venda pelo número (com itens e cliente), ou nulo se não existir.</summary>
    public async Task<Venda?> ObterAsync(int id)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        return await db.Vendas.AsNoTracking().Include(v => v.Itens).Include(v => v.Pagamentos).Include(v => v.Cliente).FirstOrDefaultAsync(v => v.Id == id);
    }

    /// <summary>Vendas de um dia (padrão: hoje), da mais recente para a mais antiga, incluindo as canceladas.</summary>
    public async Task<List<Venda>> ListarDoDiaAsync(DateTime? dia = null)
    {
        var inicio = (dia ?? _agora()).Date;
        var fim = inicio.AddDays(1);

        await using var db = await _fabrica.CreateDbContextAsync();
        return await db.Vendas.AsNoTracking().Include(v => v.Itens).Include(v => v.Pagamentos).Include(v => v.Cliente)
            .Where(v => v.DataHora >= inicio && v.DataHora < fim)
            .OrderByDescending(v => v.DataHora).ThenByDescending(v => v.Id)
            .ToListAsync();
    }

    /// <summary>Soma só as vendas válidas (cancelada não conta no total do dia).</summary>
    public static long TotalValido(IEnumerable<Venda> vendas) =>
        vendas.Where(v => !v.Cancelada).Sum(v => v.TotalCentavos);

    // ================= Regras de apoio =================

    /// <summary>Venda a prazo não pode deixar a dívida do cliente passar do limite dele (zero = sem limite).</summary>
    private static async Task ValidarLimiteAsync(PdvDbContext db, int clienteId, long totalCentavos)
    {
        var limite = await db.Clientes.AsNoTracking().Where(c => c.Id == clienteId).Select(c => c.LimiteCreditoCentavos).FirstAsync();
        if (limite <= 0) return;

        var devedor = (await ClienteService.ContaAsync(db, clienteId)).SaldoDevedorCentavos;
        if (devedor + totalCentavos > limite)
            throw new RegraDeNegocioException(
                $"Limite de crédito excedido: o cliente já deve {Dinheiro.Formatar(devedor)} e o limite é {Dinheiro.Formatar(limite)}.");
    }

    /// <summary>O nome do operador salvo em Configurações ("Caixa" se ninguém configurou).</summary>
    private static async Task<string> NomeDoOperadorAsync(PdvDbContext db)
    {
        if (!string.IsNullOrWhiteSpace(OperadorAtual.Nome)) return OperadorAtual.Nome!; // funcionário que fez o login
        var nome = await db.ConfiguracoesLoja.AsNoTracking()
            .Where(c => c.Id == 1).Select(c => c.NomeOperador).FirstOrDefaultAsync();
        return string.IsNullOrWhiteSpace(nome) ? "Caixa" : nome;
    }

    /// <summary>Nulo/vazio/"sem tamanho" viram "Sem tamanho"; os demais ficam em maiúsculas (m -> M).</summary>
    private static string NomeTamanho(string? tamanho)
    {
        var nome = tamanho?.Trim();
        if (string.IsNullOrEmpty(nome) || string.Equals(nome, Tamanhos.SemTamanho, StringComparison.OrdinalIgnoreCase))
            return Tamanhos.SemTamanho;
        return nome.ToUpperInvariant();
    }

    private static void ValidarPedido(PedidoVenda pedido)
    {
        if (pedido.Itens.Count == 0)
            throw new RegraDeNegocioException("O carrinho está vazio.");

        foreach (var item in pedido.Itens)
        {
            if (item.Quantidade <= 0)
                throw new RegraDeNegocioException("A quantidade de cada item deve ser maior que zero.");
            if (item.PrecoUnitarioCentavos is < 0 || item.TotalLinhaCentavos is < 0)
                throw new RegraDeNegocioException("O preço editado não pode ser negativo.");
            if (item.PrecoUnitarioCentavos is not null && item.TotalLinhaCentavos is not null)
                throw new RegraDeNegocioException("Edite o preço da unidade OU o total da linha, não os dois.");
        }

        if (pedido.Dividido)
        {
            ValidarPartes(pedido);
            return;
        }
        if (pedido.Partes is { Count: 1 })
            throw new RegraDeNegocioException("Para dividir o pagamento são precisas pelo menos 2 formas.");

        if (pedido.FormaPagamento == FormaPagamento.CartaoCredito)
        {
            if (pedido.Parcelas is < 1 or > 4)
                throw new RegraDeNegocioException("No cartão de crédito, as parcelas vão de 1 a 4.");
        }
        else if (pedido.Parcelas != 1)
        {
            throw new RegraDeNegocioException("Só o cartão de crédito pode ser parcelado.");
        }
    }

    /// <summary>Formas aceitas no pagamento dividido, no máximo uma de cada tipo (dinheiro, Pix, cartão, a prazo).</summary>
    private static void ValidarPartes(PedidoVenda pedido)
    {
        var partes = pedido.Partes!;
        if (partes.Count > 4)
            throw new RegraDeNegocioException("O pagamento pode ser dividido em no máximo 4 formas.");
        var tipos = new HashSet<int>();
        foreach (var p in partes)
        {
            if (p.Forma is FormaPagamento.Cheque or FormaPagamento.ValeTroca)
                throw new RegraDeNegocioException("No pagamento dividido use dinheiro, Pix, cartão ou a prazo.");
            if (p.ValorCentavos <= 0)
                throw new RegraDeNegocioException("Cada parte do pagamento precisa ser maior que zero.");
            var tipo = p.Forma is FormaPagamento.CartaoDebito or FormaPagamento.CartaoCredito ? 3 : (int)p.Forma;
            if (!tipos.Add(tipo))
                throw new RegraDeNegocioException("Não repita a mesma forma de pagamento: some os valores numa parte só.");
            if (p.Forma == FormaPagamento.CartaoCredito)
            {
                if (p.Parcelas is < 1 or > 4)
                    throw new RegraDeNegocioException("No cartão de crédito, as parcelas vão de 1 a 4.");
            }
            else if (p.Parcelas != 1)
            {
                throw new RegraDeNegocioException("Só o cartão de crédito pode ser parcelado.");
            }
        }
    }

    /// <summary>Parcelas da parte a prazo: 1 a 12, e só quando o pedido tem parte a prazo (senão sempre 1).</summary>
    private static int ParcelasPrazoDoPedido(PedidoVenda pedido)
    {
        var temPrazo = pedido.Dividido
            ? pedido.Partes!.Any(p => p.Forma == FormaPagamento.APrazo)
            : pedido.FormaPagamento == FormaPagamento.APrazo;
        if (pedido.ParcelasPrazo < 1 || pedido.ParcelasPrazo > ParcelasPrazoMaximo)
            throw new RegraDeNegocioException($"A venda a prazo pode ter de 1 a {ParcelasPrazoMaximo} parcelas.");
        if (!temPrazo && pedido.ParcelasPrazo != 1)
            throw new RegraDeNegocioException("Só a venda a prazo pode ter parcelas de crediário.");
        return pedido.ParcelasPrazo;
    }

    public const int ParcelasPrazoMaximo = 12;

    /// <summary>Confere o cliente. A venda a prazo (inteira ou em parte) exige cliente; nas demais ele é opcional.</summary>
    private static async Task<int?> ValidarClienteAsync(PdvDbContext db, PedidoVenda pedido)
    {
        var temPrazo = pedido.Dividido
            ? pedido.Partes!.Any(p => p.Forma == FormaPagamento.APrazo)
            : pedido.FormaPagamento == FormaPagamento.APrazo;
        if (pedido.ClienteId is null)
        {
            if (temPrazo)
                throw new RegraDeNegocioException("A venda a prazo exige um cliente.");
            return null;
        }

        var cliente = await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == pedido.ClienteId)
            ?? throw new RegraDeNegocioException("Cliente não encontrado.");
        if (!cliente.Ativo)
            throw new RegraDeNegocioException($"O cliente \"{cliente.Nome}\" está desativado.");
        return cliente.Id;
    }

    /// <summary>
    /// Confere o vale-troca do pedido e marca na venda quanto ele paga: o saldo do vale, até o valor da venda (depois do
    /// desconto). Se o vale cobre tudo, a venda fica com a forma Vale-troca; se não, o resto vai pela forma escolhida, que
    /// não pode ser a prazo nem cheque (a dívida e o cheque contam o total da venda).
    /// </summary>
    private static async Task AplicarValeAsync(PdvDbContext db, Venda venda, PedidoVenda pedido, long baseCentavos)
    {
        if (string.IsNullOrWhiteSpace(pedido.ValeTrocaCodigo))
        {
            if (pedido.FormaPagamento == FormaPagamento.ValeTroca)
                throw new RegraDeNegocioException("Informe o código do vale-troca.");
            return;
        }

        var vale = await TrocaService.AcharValeAsync(db, pedido.ValeTrocaCodigo)
            ?? throw new RegraDeNegocioException("Vale-troca não encontrado. Confira o código.");
        if (vale.Cancelado) throw new RegraDeNegocioException($"O vale-troca {vale.Codigo} foi cancelado.");
        var validadeDias = await db.ConfiguracoesLoja.AsNoTracking().Select(c => c.ValidadeValeDias).FirstOrDefaultAsync();
        if (TrocaService.ValeVencido(vale.CriadoEm, validadeDias, venda.DataHora))
            throw new RegraDeNegocioException($"O vale-troca {vale.Codigo} venceu em {TrocaService.VencimentoDoVale(vale.CriadoEm, validadeDias):dd/MM/yyyy}.");
        var saldo = vale.ValorCentavos - await TrocaService.UsadoDoValeAsync(db, vale.Id);
        if (saldo <= 0) throw new RegraDeNegocioException($"O vale-troca {vale.Codigo} já foi usado (sem saldo).");

        var usado = Math.Min(saldo, baseCentavos);
        if (pedido.Dividido && usado >= baseCentavos)
            throw new RegraDeNegocioException($"O vale-troca {vale.Codigo} cobre a venda inteira: pague só com o vale, sem dividir.");
        if (usado < baseCentavos)
        {
            if (pedido.Dividido) { /* o resto vai nas partes (a prazo é permitido: a parte a prazo é só do que sobra) */ }
            else if (pedido.FormaPagamento == FormaPagamento.ValeTroca)
                throw new RegraDeNegocioException(
                    $"O vale-troca cobre {Dinheiro.Formatar(usado)}: faltam {Dinheiro.Formatar(baseCentavos - usado)}. Escolha como pagar o resto.");
            else if (pedido.FormaPagamento is FormaPagamento.APrazo or FormaPagamento.Cheque)
                throw new RegraDeNegocioException("O resto de uma venda com vale-troca não pode ser a prazo nem em cheque.");
        }
        else
        {
            venda.FormaPagamento = FormaPagamento.ValeTroca; // o vale pagou tudo
            venda.Parcelas = 1;
        }

        venda.ValeTrocaId = vale.Id;
        venda.ValeTrocaCentavos = usado;
    }

    private static long CalcularDesconto(Venda venda, PedidoVenda pedido)
    {
        // Desconto: em R$ ou em %, nunca os dois. O % vira R$ (arredondado ao centavo) na hora da venda.
        long desconto = pedido.DescontoCentavos;
        if (pedido.DescontoPercentual is decimal percentual)
        {
            if (pedido.DescontoCentavos != 0)
                throw new RegraDeNegocioException("Informe o desconto em R$ ou em %, não os dois.");
            if (percentual < 0 || percentual > 100)
                throw new RegraDeNegocioException("O desconto em % deve ficar entre 0 e 100.");
            desconto = (long)Math.Round(venda.SubtotalCentavos * percentual / 100m, MidpointRounding.AwayFromZero);
        }

        if (desconto < 0)
            throw new RegraDeNegocioException("O desconto não pode ser negativo.");
        if (desconto > venda.SubtotalCentavos)
            throw new RegraDeNegocioException("O desconto não pode ser maior que o subtotal.");

        venda.DescontoCentavos = desconto;
        return desconto;
    }

    /// <summary>Acréscimo do crédito (sobre o que falta pagar depois do vale), total e troco. A forma já está na venda.</summary>
    private static void CalcularPagamento(Venda venda, PedidoVenda pedido, long desconto)
    {
        if (pedido.Dividido)
        {
            CalcularPagamentoDividido(venda, pedido, desconto);
            return;
        }

        var resto = venda.SubtotalCentavos - desconto - venda.ValeTrocaCentavos;
        venda.AcrescimoCentavos = venda.FormaPagamento == FormaPagamento.CartaoCredito
            ? TaxasCartao.Acrescimo(resto, pedido.Parcelas)
            : 0;
        venda.TotalCentavos = venda.SubtotalCentavos - desconto + venda.AcrescimoCentavos;

        if (venda.FormaPagamento == FormaPagamento.Dinheiro)
        {
            var recebido = pedido.ValorRecebidoCentavos
                ?? throw new RegraDeNegocioException("Informe o valor recebido em dinheiro.");
            if (recebido < venda.ValorPagoCentavos)
                throw new RegraDeNegocioException("O valor recebido é menor que o total da venda.");

            venda.ValorRecebidoCentavos = recebido;
            venda.TrocoCentavos = recebido - venda.ValorPagoCentavos;
        }
        else
        {
            venda.ValorRecebidoCentavos = null; // as outras formas pagam exatamente o total
            venda.TrocoCentavos = 0;
        }
    }

    /// <summary>
    /// Pagamento dividido: a soma das partes (sem acréscimo) tem de fechar com o valor da venda depois do desconto. O acréscimo do
    /// crédito vale só para a parte do crédito; o troco só para a parte em dinheiro. A forma principal é a de maior valor.
    /// </summary>
    private static void CalcularPagamentoDividido(Venda venda, PedidoVenda pedido, long desconto)
    {
        var totalSemAcrescimo = venda.SubtotalCentavos - desconto;
        var resto = totalSemAcrescimo - venda.ValeTrocaCentavos;   // o vale-troca (se houver) já pagou a parte dele
        var soma = pedido.Partes!.Sum(p => p.ValorCentavos);
        if (soma != resto)
            throw new RegraDeNegocioException(soma < resto
                ? $"Faltam {Dinheiro.Formatar(resto - soma)} para fechar o valor da venda ({Dinheiro.Formatar(resto)})."
                : $"As partes passam {Dinheiro.Formatar(soma - resto)} do valor da venda ({Dinheiro.Formatar(resto)}).");

        venda.AcrescimoCentavos = 0;
        venda.ValorRecebidoCentavos = null;
        venda.TrocoCentavos = 0;
        venda.Parcelas = 1;
        venda.PrazoParteCentavos = 0;
        foreach (var parte in pedido.Partes!)
        {
            var pagamento = new PagamentoVenda { Forma = parte.Forma, ValorCentavos = parte.ValorCentavos, Parcelas = 1 };
            if (parte.Forma == FormaPagamento.CartaoCredito)
            {
                var acrescimo = TaxasCartao.Acrescimo(parte.ValorCentavos, parte.Parcelas);
                venda.AcrescimoCentavos = acrescimo;
                venda.Parcelas = parte.Parcelas;
                pagamento.Parcelas = parte.Parcelas;
                pagamento.ValorCentavos += acrescimo;
            }
            else if (parte.Forma == FormaPagamento.Dinheiro)
            {
                var recebido = parte.ValorRecebidoCentavos ?? parte.ValorCentavos;
                if (recebido < parte.ValorCentavos)
                    throw new RegraDeNegocioException("O valor recebido em dinheiro é menor que a parte paga em dinheiro.");
                pagamento.ValorRecebidoCentavos = recebido;
                pagamento.TrocoCentavos = recebido - parte.ValorCentavos;
                venda.ValorRecebidoCentavos = recebido;
                venda.TrocoCentavos = pagamento.TrocoCentavos;
            }
            else if (parte.Forma == FormaPagamento.APrazo)
            {
                venda.PrazoParteCentavos = parte.ValorCentavos;
            }
            venda.Pagamentos.Add(pagamento);
        }

        venda.TotalCentavos = totalSemAcrescimo + venda.AcrescimoCentavos;
        venda.FormaPagamento = venda.Pagamentos.OrderByDescending(p => p.ValorCentavos).First().Forma;
    }
}
