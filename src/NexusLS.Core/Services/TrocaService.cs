using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>Uma linha da venda vista para a troca: quanto foi vendido, quanto já voltou e quanto ainda pode voltar.</summary>
/// <param name="ValorLinhaCentavos">Quanto o cliente pagou pela linha inteira (preço da linha com o desconto da venda repartido).</param>
public record ItemParaTroca(int ItemVendaId, int ProdutoId, string NomeProduto, string Tamanho, int Vendidos, int JaDevolvidos,
    long ValorLinhaCentavos, long ValorJaDevolvidoCentavos = 0)
{
    /// <summary>Os tamanhos cadastrados do produto (para a troca pelo mesmo modelo).</summary>
    public IReadOnlyList<string> TamanhosDoModelo { get; init; } = Array.Empty<string>();

    public int Disponiveis => Vendidos - JaDevolvidos;

    /// <summary>Quanto vale devolver <paramref name="quantidade"/> peças agora (o mesmo cálculo da gravação).</summary>
    public long ValorPara(int quantidade) => quantidade <= 0 || quantidade > Disponiveis
        ? 0
        : TrocaService.ValorDaDevolucao(ValorLinhaCentavos, Vendidos, JaDevolvidos, quantidade, ValorJaDevolvidoCentavos);

    /// <summary>Valor de uma peça (para mostrar; o valor exato de cada devolução sai de <see cref="TrocaService.ValorDaDevolucao"/>).</summary>
    public long ValorUnitarioCentavos => Vendidos == 0 ? 0 : (long)Math.Round(ValorLinhaCentavos / (decimal)Vendidos, MidpointRounding.AwayFromZero);
}

public record VendaParaTroca(int VendaId, DateTime DataHora, long TotalCentavos, FormaPagamento Forma, string? Cliente,
    IReadOnlyList<ItemParaTroca> Itens);

/// <summary>Quantas peças de cada item da venda voltam. Com <paramref name="Defeito"/>, não vão para o estoque de venda.</summary>
/// <param name="TamanhoNovo">Só na troca pelo mesmo modelo: o tamanho que o cliente leva (nulo = o mesmo).</param>
public record ItemADevolver(int ItemVendaId, int Quantidade, string? Defeito = null, string? TamanhoNovo = null);

public record ResultadoDevolucao(Devolucao Devolucao, ValeTroca? Vale, IReadOnlyList<PecaDefeito>? Defeitos = null);

/// <summary>Situação de um vale: valor, quanto já foi usado e o saldo que ainda paga.</summary>
public record SaldoVale(int ValeId, string Codigo, long ValorCentavos, long UsadoCentavos, bool Cancelado, DateTime CriadoEm,
    string? Cliente, int? VendaOrigemId)
{
    public long SaldoCentavos => Cancelado ? 0 : ValorCentavos - UsadoCentavos;
}

public record ResumoDevolucao(int Id, DateTime DataHora, int VendaId, string? Cliente, long ValorCentavos, int Pecas, string Motivo,
    string? Operador, string? CodigoVale, bool Cancelada, string? MotivoCancelamento);

/// <summary>Filtros da lista de vendas da tela Trocas. Tudo opcional; o texto de <see cref="Produto"/> casa com nome, categoria, referência ou código de barras.</summary>
public record FiltroVendasTroca(DateTime? De = null, DateTime? Ate = null, int? NumeroCupom = null, string? Cliente = null,
    FormaPagamento? Forma = null, string? Produto = null);

/// <summary>Uma linha da lista de vendas (para escolher qual vai trocar).</summary>
public record ResumoVendaLista(int VendaId, DateTime DataHora, long TotalCentavos, FormaPagamento Forma, string? Cliente, string? Operador,
    bool Cancelada, int Pecas, bool TemTroca);

/// <summary>Uma página da lista: as vendas (da mais nova para a mais antiga) e se ainda há mais antigas.</summary>
public record PaginaVendas(IReadOnlyList<ResumoVendaLista> Vendas, bool TemMais);

public record ItemDetalheVenda(string NomeProduto, string Tamanho, string? Referencia, int Quantidade, long PrecoUnitarioCentavos,
    long TotalCentavos, int Devolvidos);

/// <summary>A venda por inteiro (itens, pagamento, operador, trocas já feitas) e se ainda dá para trocar.</summary>
public record DetalheVenda(int VendaId, DateTime DataHora, long SubtotalCentavos, long DescontoCentavos, long AcrescimoCentavos,
    long TotalCentavos, FormaPagamento Forma, int Parcelas, long ValeTrocaCentavos, long? ValorRecebidoCentavos, long TrocoCentavos,
    string? Cliente, string? Operador, bool Cancelada, string? MotivoCancelamento, IReadOnlyList<ItemDetalheVenda> Itens,
    IReadOnlyList<ResumoDevolucao> Trocas, bool PodeTrocar, string? MotivoNaoPodeTrocar);

/// <summary>
/// Troca de mercadoria: a peça devolvida volta ao estoque (do tamanho de onde saiu) e o valor pago por ela vira um
/// vale-troca, que o PDV aceita como pagamento (inteiro ou em parte). Tudo numa transação, com a trilha de atividades.
///
/// Regras:
///  - A venda original nunca muda. Não se devolve mais peças do que foram vendidas (somando as devoluções anteriores).
///  - O valor é o que o cliente pagou: o preço da linha com o desconto da venda repartido; o acréscimo do cartão não volta.
///  - Venda cancelada não troca; venda a prazo só troca depois de quitada (senão o vale seria crédito de algo não pago).
///  - Venda com devolução não se cancela (o vale já foi entregue); a devolução só se cancela se o vale não foi usado.
/// </summary>
public partial class TrocaService
{
    private const string Alfabeto = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ"; // sem 0/O e 1/I, que se confundem no papel
    private readonly IDbContextFactory<PdvDbContext> _fabrica;
    private readonly Func<DateTime> _agora;

    public TrocaService(IDbContextFactory<PdvDbContext> fabrica, Func<DateTime>? agora = null)
    {
        _fabrica = fabrica;
        _agora = agora ?? (() => DateTime.Now);
    }

    /// <summary>A venda com o que ainda pode voltar de cada item. Erro se a venda não existe ou não pode trocar.</summary>
    public async Task<VendaParaTroca> VendaParaTrocaAsync(int vendaId)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var venda = await db.Vendas.AsNoTracking().Include(v => v.Itens).Include(v => v.Cliente).FirstOrDefaultAsync(v => v.Id == vendaId)
            ?? throw new RegraDeNegocioException($"Venda #{vendaId} não encontrada.");
        await ExigirQuePodeTrocarAsync(db, venda);
        var devolvidos = await DevolvidosPorItemAsync(db, venda.Id);
        var valoresJa = await ValoresDevolvidosPorItemAsync(db, venda.Id);
        var partes = PartesDasLinhas(venda);
        var atuais = await TamanhosAtuaisAsync(db, venda);
        var ids = venda.Itens.Select(i => i.ProdutoId).Distinct().ToList();
        var grades = await db.TamanhosProduto.AsNoTracking().Where(t => ids.Contains(t.ProdutoId)).OrderBy(t => t.Id).ToListAsync();
        var itens = venda.Itens.OrderBy(i => i.Id)
            .Select(i => new ItemParaTroca(i.Id, i.ProdutoId, i.NomeProduto, atuais.GetValueOrDefault(i.Id, i.Tamanho), i.Quantidade,
                devolvidos.GetValueOrDefault(i.Id), partes[i.Id], valoresJa.GetValueOrDefault(i.Id))
            {
                TamanhosDoModelo = grades.Where(t => t.ProdutoId == i.ProdutoId).Select(t => t.Tamanho).ToList()
            })
            .ToList();
        return new VendaParaTroca(venda.Id, venda.DataHora, venda.TotalCentavos, venda.FormaPagamento, venda.Cliente?.Nome, itens);
    }

    /// <summary>
    /// Lista as vendas, da mais nova para a mais antiga, em páginas (a próxima começa antes de <paramref name="antesDoId"/>),
    /// para a tela não carregar o banco inteiro. Só lê o necessário (sem os itens), então aguenta muitas vendas.
    /// </summary>
    public async Task<PaginaVendas> ListarVendasAsync(FiltroVendasTroca? filtro = null, int? antesDoId = null, int tamanho = 50)
    {
        filtro ??= new FiltroVendasTroca();
        tamanho = Math.Clamp(tamanho, 1, 500);
        await using var db = await _fabrica.CreateDbContextAsync();
        IQueryable<Venda> q = db.Vendas.AsNoTracking();
        if (antesDoId is int antes) q = q.Where(v => v.Id < antes);
        if (filtro.NumeroCupom is int n) q = q.Where(v => v.Id == n);
        if (filtro.De is DateTime de) { var ini = de.Date; q = q.Where(v => v.DataHora >= ini); }
        if (filtro.Ate is DateTime ate) { var fim = ate.Date.AddDays(1); q = q.Where(v => v.DataHora < fim); }
        if (filtro.Forma is FormaPagamento f) q = q.Where(v => v.FormaPagamento == f || v.Pagamentos.Any(p => p.Forma == f));   // venda dividida: acha por qualquer parte
        var cliente = (filtro.Cliente ?? "").Trim();
        if (cliente.Length > 0)
        {
            var padrao = $"%{cliente}%";
            q = q.Where(v => v.Cliente != null && EF.Functions.Like(v.Cliente.Nome, padrao));
        }
        var produto = (filtro.Produto ?? "").Trim();
        if (produto.Length > 0)
        {
            var padrao = $"%{produto}%";
            q = q.Where(v => v.Itens.Any(i => EF.Functions.Like(i.NomeProduto, padrao)
                || db.Produtos.Any(p => p.Id == i.ProdutoId && (EF.Functions.Like(p.Categoria, padrao)
                    || EF.Functions.Like(p.Referencia, padrao) || p.CodigoBarras == produto))));
        }

        var linhas = await q.OrderByDescending(v => v.Id).Take(tamanho + 1)
            .Select(v => new ResumoVendaLista(v.Id, v.DataHora, v.TotalCentavos, v.FormaPagamento, v.Cliente != null ? v.Cliente.Nome : null,
                v.Operador, v.Cancelada, v.Itens.Sum(i => i.Quantidade),
                db.Devolucoes.Any(d => d.VendaId == v.Id && !d.Cancelada)))
            .ToListAsync();
        return new PaginaVendas(linhas.Take(tamanho).ToList(), linhas.Count > tamanho);
    }

    /// <summary>A venda completa para conferir antes de trocar. Erro só se a venda não existe.</summary>
    public async Task<DetalheVenda> DetalharVendaAsync(int vendaId)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var venda = await db.Vendas.AsNoTracking().Include(v => v.Itens).Include(v => v.Cliente).FirstOrDefaultAsync(v => v.Id == vendaId)
            ?? throw new RegraDeNegocioException($"Venda #{vendaId} não encontrada.");
        var devolvidos = await DevolvidosPorItemAsync(db, venda.Id);
        var ids = venda.Itens.Select(i => i.ProdutoId).Distinct().ToList();
        var refs = await db.Produtos.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Referencia);
        var itens = venda.Itens.OrderBy(i => i.Id)
            .Select(i => new ItemDetalheVenda(i.NomeProduto, i.Tamanho, refs.GetValueOrDefault(i.ProdutoId), i.Quantidade,
                i.PrecoUnitarioCentavos, i.TotalCentavos, devolvidos.GetValueOrDefault(i.Id)))
            .ToList();

        string? motivo = null;
        try { await ExigirQuePodeTrocarAsync(db, venda); }
        catch (RegraDeNegocioException ex) { motivo = ex.Message; }
        if (motivo is null && itens.All(i => i.Devolvidos >= i.Quantidade))
            motivo = "Todas as peças desta venda já voltaram em trocas anteriores.";

        var trocas = await ListarDevolucoesDaVendaAsync(db, venda.Id);
        return new DetalheVenda(venda.Id, venda.DataHora, venda.SubtotalCentavos, venda.DescontoCentavos, venda.AcrescimoCentavos,
            venda.TotalCentavos, venda.FormaPagamento, venda.Parcelas, venda.ValeTrocaCentavos, venda.ValorRecebidoCentavos,
            venda.TrocoCentavos, venda.Cliente?.Nome, venda.Operador, venda.Cancelada, venda.MotivoCancelamento, itens, trocas,
            motivo is null, motivo);
    }

    private static async Task<IReadOnlyList<ResumoDevolucao>> ListarDevolucoesDaVendaAsync(PdvDbContext db, int vendaId)
    {
        var lista = await db.Devolucoes.AsNoTracking().Include(d => d.Itens).Where(d => d.VendaId == vendaId).ToListAsync();
        var codigos = await db.ValesTroca.AsNoTracking().Where(v => v.DevolucaoId != null && db.Devolucoes.Any(d => d.Id == v.DevolucaoId && d.VendaId == vendaId))
            .ToDictionaryAsync(v => v.DevolucaoId!.Value, v => v.Codigo);
        var nomes = await NomesDosClientesAsync(db, lista.Select(d => d.ClienteId));
        return lista.OrderByDescending(d => d.DataHora).ThenByDescending(d => d.Id)
            .Select(d => new ResumoDevolucao(d.Id, d.DataHora, d.VendaId, d.ClienteId is int c ? nomes.GetValueOrDefault(c) : null,
                d.ValorCentavos, d.Itens.Sum(i => i.Quantidade), d.Motivo, d.Operador, codigos.GetValueOrDefault(d.Id), d.Cancelada,
                d.MotivoCancelamento))
            .ToList();
    }

    /// <summary>
    /// Registra a devolução: as peças voltam ao estoque e o valor vira um vale-troca (com código único). Tudo ou nada.
    /// Com <paramref name="mesmoModelo"/>, o cliente sai com outra peça do mesmo produto: a nova sai do estoque, não há
    /// vale nem valor, e a peça continua podendo ser trocada depois.
    /// </summary>
    public async Task<ResultadoDevolucao> DevolverAsync(int vendaId, IReadOnlyList<ItemADevolver> itens, string motivo, bool mesmoModelo = false)
    {
        var texto = (motivo ?? "").Trim();
        if (texto.Length < 3) throw new RegraDeNegocioException("Informe o motivo da troca (pelo menos 3 letras).");
        if (texto.Length > 200) throw new RegraDeNegocioException("O motivo pode ter no máximo 200 caracteres.");
        var pedidos = itens.Where(i => i.Quantidade != 0).ToList();
        if (pedidos.Count == 0) throw new RegraDeNegocioException("Escolha pelo menos uma peça para devolver.");
        if (pedidos.Any(i => i.Quantidade < 0)) throw new RegraDeNegocioException("A quantidade devolvida não pode ser negativa.");
        if (pedidos.Any(i => i.Defeito is not null && i.Defeito.Trim().Length is < 3 or > 300))
            throw new RegraDeNegocioException("Escreva qual é o defeito (de 3 a 300 letras).");
        if (pedidos.GroupBy(i => i.ItemVendaId).Any(g => g.Count() > 1))
            throw new RegraDeNegocioException("Cada item da venda aparece uma vez só na devolução.");

        await using var db = await _fabrica.CreateDbContextAsync();
        await using var transacao = await db.Database.BeginTransactionAsync();

        var venda = await db.Vendas.AsNoTracking().Include(v => v.Itens).Include(v => v.Cliente).FirstOrDefaultAsync(v => v.Id == vendaId)
            ?? throw new RegraDeNegocioException($"Venda #{vendaId} não encontrada.");
        await ExigirQuePodeTrocarAsync(db, venda);

        var devolvidos = await DevolvidosPorItemAsync(db, venda.Id);
        var valoresJa = await ValoresDevolvidosPorItemAsync(db, venda.Id);
        var partes = PartesDasLinhas(venda);
        var atuais = await TamanhosAtuaisAsync(db, venda);
        var agora = _agora();
        var operador = await NomeDoOperadorAsync(db);

        var devolucao = new Devolucao
        {
            VendaId = venda.Id,
            ClienteId = venda.ClienteId,
            DataHora = agora,
            Operador = operador,
            Motivo = texto,
            MesmoModelo = mesmoModelo
        };

        var ids = venda.Itens.Select(i => i.ProdutoId).Distinct().ToList();
        var produtos = await db.Produtos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var grades = await db.TamanhosProduto.Where(t => ids.Contains(t.ProdutoId)).ToListAsync();

        var defeitos = new List<PecaDefeito>();
        foreach (var pedido in pedidos)
        {
            var item = venda.Itens.FirstOrDefault(i => i.Id == pedido.ItemVendaId)
                ?? throw new RegraDeNegocioException("Item não pertence a esta venda.");
            var ja = devolvidos.GetValueOrDefault(item.Id);
            if (ja + pedido.Quantidade > item.Quantidade)
                throw new RegraDeNegocioException(
                    $"\"{item.NomeProduto}\" {item.Tamanho}: foram vendidas {item.Quantidade} e já voltaram {ja}. Dá para devolver no máximo {item.Quantidade - ja}.");

            var tamanho = atuais.GetValueOrDefault(item.Id, item.Tamanho);
            var novo = !mesmoModelo ? null : string.IsNullOrWhiteSpace(pedido.TamanhoNovo) ? tamanho : pedido.TamanhoNovo.Trim();
            var valor = mesmoModelo ? 0 : ValorDaDevolucao(partes[item.Id], item.Quantidade, ja, pedido.Quantidade, valoresJa.GetValueOrDefault(item.Id));
            // Peça com defeito não volta para o estoque de venda: vai para a lista de defeitos.
            var volta = item.BaixouEstoque && pedido.Defeito is null;
            if (pedido.Defeito is not null)
                defeitos.Add(new PecaDefeito
                {
                    VendaId = venda.Id,
                    ProdutoId = item.ProdutoId,
                    NomeProduto = item.NomeProduto,
                    Tamanho = tamanho,
                    Quantidade = pedido.Quantidade,
                    Defeito = pedido.Defeito.Trim(),
                    PodeVoltarAoEstoque = item.BaixouEstoque,
                    CriadoEm = agora,
                    Operador = operador
                });
            devolucao.Itens.Add(new ItemDevolucao
            {
                ItemVendaId = item.Id,
                ProdutoId = item.ProdutoId,
                NomeProduto = item.NomeProduto,
                Tamanho = tamanho,
                TamanhoNovo = novo,
                Quantidade = pedido.Quantidade,
                ValorCentavos = valor,
                CustoUnitarioCentavos = item.CustoUnitarioCentavos,
                DevolveuEstoque = volta
            });

            if (!produtos.TryGetValue(item.ProdutoId, out var produto)) continue;
            if (volta)
            {
                produto.EstoqueAtual += pedido.Quantidade;
                var linha = grades.FirstOrDefault(t => t.ProdutoId == item.ProdutoId && t.Tamanho == tamanho);
                if (linha is null)
                {
                    linha = new ProdutoTamanho { ProdutoId = item.ProdutoId, Tamanho = tamanho, Estoque = 0 };
                    db.TamanhosProduto.Add(linha);
                    grades.Add(linha);
                }
                linha.Estoque += pedido.Quantidade;
            }

            // A peça que o cliente leva no lugar sai do estoque (a que voltou boa já foi somada acima).
            if (novo is null || !item.BaixouEstoque) continue;
            var sai = grades.FirstOrDefault(t => t.ProdutoId == item.ProdutoId && t.Tamanho == novo);
            if (sai is null || sai.Estoque < pedido.Quantidade)
                throw new RegraDeNegocioException(
                    $"Não há \"{item.NomeProduto}\" {novo} no estoque para entregar. Escolha outro tamanho ou faça a troca com vale.");
            sai.Estoque -= pedido.Quantidade;
            produto.EstoqueAtual -= pedido.Quantidade;
        }

        devolucao.ValorCentavos = devolucao.Itens.Sum(i => i.ValorCentavos);
        db.Devolucoes.Add(devolucao);
        await db.SaveChangesAsync();
        foreach (var d in defeitos) d.DevolucaoId = devolucao.Id;
        db.PecasDefeito.AddRange(defeitos);

        foreach (var i in devolucao.Itens.Where(i => i.DevolveuEstoque))
            db.Movimentacoes.Add(new MovimentacaoEstoque
            {
                ProdutoId = i.ProdutoId,
                DataHora = agora,
                Tipo = TipoMovimentacao.Devolucao,
                Quantidade = i.Quantidade,
                Tamanho = i.Tamanho,
                Motivo = $"Troca #{devolucao.Id} da venda #{venda.Id}: {texto}",
                VendaId = venda.Id
            });

        foreach (var i in devolucao.Itens.Where(i => i.TamanhoNovo is not null && venda.Itens.Any(v => v.Id == i.ItemVendaId && v.BaixouEstoque)))
            db.Movimentacoes.Add(new MovimentacaoEstoque
            {
                ProdutoId = i.ProdutoId,
                DataHora = agora,
                Tipo = TipoMovimentacao.Devolucao,
                Quantidade = -i.Quantidade,
                Tamanho = i.TamanhoNovo!,
                Motivo = $"Troca #{devolucao.Id} da venda #{venda.Id}: peça entregue no lugar",
                VendaId = venda.Id
            });

        ValeTroca? vale = null;
        if (devolucao.ValorCentavos > 0)
        {
            vale = new ValeTroca
            {
                Codigo = await NovoCodigoAsync(db),
                ValorCentavos = devolucao.ValorCentavos,
                DevolucaoId = devolucao.Id,
                ClienteId = venda.ClienteId,
                CriadoEm = agora,
                Operador = operador
            };
            db.ValesTroca.Add(vale);
        }

        var pecas = devolucao.Itens.Sum(i => i.Quantidade);
        AtividadeService.Registrar(db, TipoAtividade.DevolucaoRegistrada,
            $"Troca #{devolucao.Id}: {pecas} peça(s) da venda #{venda.Id} voltaram" + (mesmoModelo ? "; trocadas pelo mesmo modelo" : "")
            + (vale is null ? "" : $"; vale-troca {vale.Codigo} de {Dinheiro.Formatar(vale.ValorCentavos)}") + $": {texto}",
            $"Venda #{venda.Id}", operador, agora);

        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return new ResultadoDevolucao(devolucao, vale, defeitos);
    }

    /// <summary>
    /// Cancela a devolução (com motivo): as peças saem de novo do estoque e o vale é cancelado. Só se o vale não pagou
    /// nada ainda e se as peças ainda estão no estoque.
    /// </summary>
    public async Task CancelarDevolucaoAsync(int devolucaoId, string motivo)
    {
        var texto = (motivo ?? "").Trim();
        if (texto.Length < 3) throw new RegraDeNegocioException("Informe o motivo do cancelamento (pelo menos 3 letras).");
        if (texto.Length > 200) throw new RegraDeNegocioException("O motivo pode ter no máximo 200 caracteres.");

        await using var db = await _fabrica.CreateDbContextAsync();
        await using var transacao = await db.Database.BeginTransactionAsync();
        var devolucao = await db.Devolucoes.Include(d => d.Itens).FirstOrDefaultAsync(d => d.Id == devolucaoId)
            ?? throw new RegraDeNegocioException("Troca não encontrada.");
        if (devolucao.Cancelada) throw new RegraDeNegocioException("Esta troca já está cancelada.");

        var vale = await db.ValesTroca.FirstOrDefaultAsync(v => v.DevolucaoId == devolucao.Id);
        if (vale is not null)
        {
            var usado = await UsadoDoValeAsync(db, vale.Id);
            if (usado > 0)
                throw new RegraDeNegocioException(
                    $"O vale {vale.Codigo} já pagou {Dinheiro.Formatar(usado)} em vendas. Cancele essas vendas antes de cancelar a troca.");
        }

        var defeitos = await db.PecasDefeito.Where(p => p.DevolucaoId == devolucao.Id).ToListAsync();
        if (defeitos.Any(p => p.Situacao != SituacaoDefeito.Aguardando))
            throw new RegraDeNegocioException("A peça com defeito desta troca já foi resolvida. A troca não pode ser cancelada.");
        foreach (var p in defeitos) p.Situacao = SituacaoDefeito.Cancelada;

        var ids = devolucao.Itens.Select(i => i.ProdutoId).Distinct().ToList();
        var produtos = await db.Produtos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var grades = await db.TamanhosProduto.Where(t => ids.Contains(t.ProdutoId)).ToListAsync();
        var agora = _agora();

        // Troca pelo mesmo modelo: primeiro a peça entregue no lugar volta ao estoque.
        var idsItens = devolucao.Itens.Select(i => i.ItemVendaId).ToList();
        var baixaram = await db.Vendas.AsNoTracking().Where(v => v.Id == devolucao.VendaId).SelectMany(v => v.Itens)
            .Where(i => idsItens.Contains(i.Id) && i.BaixouEstoque).Select(i => i.Id).ToListAsync();
        foreach (var i in devolucao.Itens.Where(i => i.TamanhoNovo is not null && baixaram.Contains(i.ItemVendaId)))
        {
            var entregue = grades.FirstOrDefault(t => t.ProdutoId == i.ProdutoId && t.Tamanho == i.TamanhoNovo);
            if (entregue is null || !produtos.TryGetValue(i.ProdutoId, out var produto)) continue;
            entregue.Estoque += i.Quantidade;
            produto.EstoqueAtual += i.Quantidade;
            db.Movimentacoes.Add(new MovimentacaoEstoque
            {
                ProdutoId = i.ProdutoId,
                DataHora = agora,
                Tipo = TipoMovimentacao.CancelamentoDevolucao,
                Quantidade = i.Quantidade,
                Tamanho = i.TamanhoNovo!,
                Motivo = $"Cancelamento da troca #{devolucao.Id}: {texto}",
                VendaId = devolucao.VendaId
            });
        }

        foreach (var i in devolucao.Itens.Where(i => i.DevolveuEstoque))
        {
            var linha = grades.FirstOrDefault(t => t.ProdutoId == i.ProdutoId && t.Tamanho == i.Tamanho);
            if (linha is null || linha.Estoque < i.Quantidade || !produtos.ContainsKey(i.ProdutoId))
                throw new RegraDeNegocioException(
                    $"\"{i.NomeProduto}\" {i.Tamanho} não tem mais {i.Quantidade} peça(s) no estoque (já foi vendida de novo?). A troca não pode ser cancelada.");
            linha.Estoque -= i.Quantidade;
            produtos[i.ProdutoId].EstoqueAtual -= i.Quantidade;
            db.Movimentacoes.Add(new MovimentacaoEstoque
            {
                ProdutoId = i.ProdutoId,
                DataHora = agora,
                Tipo = TipoMovimentacao.CancelamentoDevolucao,
                Quantidade = -i.Quantidade,
                Tamanho = i.Tamanho,
                Motivo = $"Cancelamento da troca #{devolucao.Id}: {texto}",
                VendaId = devolucao.VendaId
            });
        }

        var operador = await NomeDoOperadorAsync(db);
        devolucao.Cancelada = true;
        devolucao.DataCancelamento = agora;
        devolucao.MotivoCancelamento = texto;
        devolucao.CanceladoPor = operador;
        if (vale is not null) vale.Cancelado = true;

        AtividadeService.Registrar(db, TipoAtividade.DevolucaoCancelada,
            $"Cancelou a troca #{devolucao.Id} da venda #{devolucao.VendaId} ({Dinheiro.Formatar(devolucao.ValorCentavos)})"
            + (vale is null ? "" : $"; vale {vale.Codigo} cancelado") + $": {texto}",
            $"Venda #{devolucao.VendaId}", operador, agora);

        await db.SaveChangesAsync();
        await transacao.CommitAsync();
    }

    /// <summary>O vale pelo código (como impresso ou lido pelo leitor). Nulo se não existe.</summary>
    public async Task<SaldoVale?> ConsultarValeAsync(string codigo)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var vale = await AcharValeAsync(db, codigo);
        return vale is null ? null : await SaldoAsync(db, vale);
    }

    /// <summary>Vales do mais novo para o mais antigo; <paramref name="soComSaldo"/> esconde os usados e os cancelados.</summary>
    public async Task<IReadOnlyList<SaldoVale>> ListarValesAsync(bool soComSaldo = false)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var vales = await db.ValesTroca.AsNoTracking().OrderByDescending(v => v.Id).ToListAsync();
        var usos = await db.Vendas.AsNoTracking().Where(v => v.ValeTrocaId != null && !v.Cancelada)
            .GroupBy(v => v.ValeTrocaId!.Value).Select(g => new { Id = g.Key, Usado = g.Sum(v => v.ValeTrocaCentavos) })
            .ToDictionaryAsync(x => x.Id, x => x.Usado);
        var nomes = await NomesDosClientesAsync(db, vales.Select(v => v.ClienteId));
        var origens = await db.Devolucoes.AsNoTracking().Select(d => new { d.Id, d.VendaId }).ToDictionaryAsync(d => d.Id, d => d.VendaId);
        var lista = vales.Select(v => new SaldoVale(v.Id, v.Codigo, v.ValorCentavos, usos.GetValueOrDefault(v.Id), v.Cancelado, v.CriadoEm,
            v.ClienteId is int c ? nomes.GetValueOrDefault(c) : null,
            v.DevolucaoId is int d && origens.TryGetValue(d, out var vo) ? vo : null)).ToList();
        return soComSaldo ? lista.Where(v => v.SaldoCentavos > 0).ToList() : lista;
    }

    /// <summary>Trocas de um período (data da troca), da mais recente para a mais antiga, incluindo as canceladas.</summary>
    public async Task<IReadOnlyList<ResumoDevolucao>> ListarDevolucoesAsync(DateTime de, DateTime ate)
    {
        var inicio = de.Date;
        var fim = ate.Date.AddDays(1);
        await using var db = await _fabrica.CreateDbContextAsync();
        var lista = await db.Devolucoes.AsNoTracking().Include(d => d.Itens)
            .Where(d => d.DataHora >= inicio && d.DataHora < fim).ToListAsync();
        var idsDev = lista.Select(d => (int?)d.Id).ToList();
        var codigos = await db.ValesTroca.AsNoTracking().Where(v => idsDev.Contains(v.DevolucaoId))
            .ToDictionaryAsync(v => v.DevolucaoId!.Value, v => v.Codigo);
        var nomes = await NomesDosClientesAsync(db, lista.Select(d => d.ClienteId));
        return lista.OrderByDescending(d => d.DataHora).ThenByDescending(d => d.Id)
            .Select(d => new ResumoDevolucao(d.Id, d.DataHora, d.VendaId, d.ClienteId is int c ? nomes.GetValueOrDefault(c) : null,
                d.ValorCentavos, d.Itens.Sum(i => i.Quantidade), d.Motivo, d.Operador, codigos.GetValueOrDefault(d.Id), d.Cancelada,
                d.MotivoCancelamento))
            .ToList();
    }

    // ================= usados também pelo VendaService (mesma transação da venda) =================

    /// <summary>Código como o operador digitou ou o leitor leu: sem espaços nem traços, em maiúsculas.</summary>
    public static string NormalizarCodigo(string? codigo) =>
        new string((codigo ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    /// <summary>Último dia em que o vale vale (nulo = não vence).</summary>
    public static DateTime? VencimentoDoVale(DateTime criadoEm, int validadeDias) =>
        validadeDias > 0 ? criadoEm.Date.AddDays(validadeDias) : null;

    /// <summary>O vale passou da validade? O último dia ainda vale; só no dia seguinte ele vence.</summary>
    public static bool ValeVencido(DateTime criadoEm, int validadeDias, DateTime agora) =>
        VencimentoDoVale(criadoEm, validadeDias) is { } ultimo && agora.Date > ultimo;

    internal static Task<ValeTroca?> AcharValeAsync(PdvDbContext db, string? codigo)
    {
        var limpo = NormalizarCodigo(codigo);
        return limpo.Length == 0 ? Task.FromResult<ValeTroca?>(null) : db.ValesTroca.FirstOrDefaultAsync(v => v.Codigo == limpo);
    }

    internal static async Task<long> UsadoDoValeAsync(PdvDbContext db, int valeId) =>
        await db.Vendas.Where(v => v.ValeTrocaId == valeId && !v.Cancelada).SumAsync(v => v.ValeTrocaCentavos);

    internal static async Task<SaldoVale> SaldoAsync(PdvDbContext db, ValeTroca vale)
    {
        var usado = await UsadoDoValeAsync(db, vale.Id);
        var cliente = vale.ClienteId is int c ? await db.Clientes.AsNoTracking().Where(x => x.Id == c).Select(x => x.Nome).FirstOrDefaultAsync() : null;
        var origem = vale.DevolucaoId is int d ? await db.Devolucoes.AsNoTracking().Where(x => x.Id == d).Select(x => (int?)x.VendaId).FirstOrDefaultAsync() : null;
        return new SaldoVale(vale.Id, vale.Codigo, vale.ValorCentavos, usado, vale.Cancelado, vale.CriadoEm, cliente, origem);
    }

    /// <summary>A venda tem devolução que vale (não cancelada)? Então ela não pode mais ser cancelada.</summary>
    internal static Task<bool> TemDevolucaoAsync(PdvDbContext db, int vendaId) =>
        db.Devolucoes.AnyAsync(d => d.VendaId == vendaId && !d.Cancelada);

    // ================= cálculo do valor =================

    /// <summary>
    /// Quanto o cliente pagou por cada linha: a base da venda (subtotal − desconto, sem o acréscimo do cartão) repartida
    /// pelas linhas na proporção do total de cada uma. Os centavos que sobram do arredondamento vão para as linhas de maior
    /// resto, então a soma das linhas é exatamente a base.
    /// </summary>
    public static Dictionary<int, long> PartesDasLinhas(Venda venda)
    {
        var baseVenda = venda.SubtotalCentavos - venda.DescontoCentavos;
        var itens = venda.Itens.OrderBy(i => i.Id).ToList();
        var subtotal = itens.Sum(i => i.TotalCentavos);
        if (subtotal <= 0 || baseVenda <= 0) return itens.ToDictionary(i => i.Id, _ => 0L);

        var exatos = itens.Select(i => (i.Id, Exato: (decimal)i.TotalCentavos * baseVenda / subtotal)).ToList();
        var partes = exatos.ToDictionary(x => x.Id, x => (long)Math.Floor(x.Exato));
        var sobra = baseVenda - partes.Values.Sum();
        foreach (var x in exatos.OrderByDescending(x => x.Exato - Math.Floor(x.Exato)).ThenBy(x => x.Id).Take((int)sobra))
            partes[x.Id]++;
        return partes;
    }

    /// <summary>
    /// Valor de <paramref name="quantidade"/> peças de uma linha, sabendo quantas já voltaram e quanto já foi pago por elas.
    /// Quem leva a última peça leva o que sobrou da linha, então devolver tudo, aos poucos, soma exatamente o valor da linha.
    /// </summary>
    public static long ValorDaDevolucao(long valorLinha, int vendidos, int jaDevolvidos, int quantidade, long valorJaDevolvido)
    {
        if (vendidos <= 0 || quantidade <= 0) return 0;
        if (jaDevolvidos + quantidade >= vendidos) return valorLinha - valorJaDevolvido;
        var ateAgora = (long)Math.Round(valorLinha * (decimal)(jaDevolvidos + quantidade) / vendidos, MidpointRounding.AwayFromZero);
        return ateAgora - valorJaDevolvido;
    }

    // ================= apoio =================

    private static async Task ExigirQuePodeTrocarAsync(PdvDbContext db, Venda venda)
    {
        if (venda.Cancelada) throw new RegraDeNegocioException($"A venda #{venda.Id} está cancelada: não há o que trocar.");
        if (venda.ValorAPrazoCentavos > 0 && venda.ClienteId is int cid)
        {
            var titulo = (await ClienteService.ContaAsync(db, cid)).Titulos.FirstOrDefault(t => t.VendaId == venda.Id);
            if (titulo is { SaldoCentavos: > 0 })
                throw new RegraDeNegocioException(
                    $"A venda #{venda.Id} é a prazo e o cliente ainda deve {Dinheiro.Formatar(titulo.SaldoCentavos)}. " +
                    "Troca com vale só depois de quitada (ou ajuste o título em Clientes).");
        }
        if (await db.ChequesRecebidos.AnyAsync(c => c.VendaId == venda.Id && c.Situacao == SituacaoCheque.Devolvido))
            throw new RegraDeNegocioException($"O cheque da venda #{venda.Id} voltou do banco: resolva o cheque antes da troca.");
    }

    private static async Task<Dictionary<int, int>> DevolvidosPorItemAsync(PdvDbContext db, int vendaId) =>
        await db.ItensDevolucao.AsNoTracking()
            .Where(i => db.Devolucoes.Any(d => d.Id == i.DevolucaoId && d.VendaId == vendaId && !d.Cancelada && !d.MesmoModelo))
            .GroupBy(i => i.ItemVendaId).Select(g => new { g.Key, Qtd = g.Sum(i => i.Quantidade) })
            .ToDictionaryAsync(x => x.Key, x => x.Qtd);

    private static async Task<Dictionary<int, long>> ValoresDevolvidosPorItemAsync(PdvDbContext db, int vendaId) =>
        await db.ItensDevolucao.AsNoTracking()
            .Where(i => db.Devolucoes.Any(d => d.Id == i.DevolucaoId && d.VendaId == vendaId && !d.Cancelada && !d.MesmoModelo))
            .GroupBy(i => i.ItemVendaId).Select(g => new { g.Key, Valor = g.Sum(i => i.ValorCentavos) })
            .ToDictionaryAsync(x => x.Key, x => x.Valor);

    /// <summary>
    /// O tamanho que está com o cliente depois de trocas pelo mesmo modelo. Só em linhas de uma peça (com várias, não dá
    /// para saber qual delas mudou).
    /// </summary>
    private static async Task<Dictionary<int, string>> TamanhosAtuaisAsync(PdvDbContext db, Venda venda)
    {
        var umaPeca = venda.Itens.Where(i => i.Quantidade == 1).Select(i => i.Id).ToList();
        var trocados = await db.ItensDevolucao.AsNoTracking()
            .Where(i => umaPeca.Contains(i.ItemVendaId) && i.TamanhoNovo != null
                        && db.Devolucoes.Any(d => d.Id == i.DevolucaoId && !d.Cancelada))
            .OrderBy(i => i.Id).Select(i => new { i.ItemVendaId, i.TamanhoNovo }).ToListAsync();
        return trocados.GroupBy(x => x.ItemVendaId).ToDictionary(g => g.Key, g => g.Last().TamanhoNovo!);
    }

    private static async Task<Dictionary<int, string>> NomesDosClientesAsync(PdvDbContext db, IEnumerable<int?> ids)
    {
        var lista = ids.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        return await db.Clientes.AsNoTracking().Where(c => lista.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Nome);
    }

    private static async Task<string> NovoCodigoAsync(PdvDbContext db)
    {
        for (var tentativa = 0; tentativa < 20; tentativa++)
        {
            var codigo = "VT" + new string(Enumerable.Range(0, 8).Select(_ => Alfabeto[RandomNumberGenerator.GetInt32(Alfabeto.Length)]).ToArray());
            if (!await db.ValesTroca.AnyAsync(v => v.Codigo == codigo) && !db.ValesTroca.Local.Any(v => v.Codigo == codigo))
                return codigo;
        }
        throw new InvalidOperationException("Não foi possível gerar um código de vale único.");
    }

    private static async Task<string> NomeDoOperadorAsync(PdvDbContext db)
    {
        if (!string.IsNullOrWhiteSpace(OperadorAtual.Nome)) return OperadorAtual.Nome!;
        var nome = await db.ConfiguracoesLoja.AsNoTracking().Where(c => c.Id == 1).Select(c => c.NomeOperador).FirstOrDefaultAsync();
        return string.IsNullOrWhiteSpace(nome) ? "Caixa" : nome;
    }
}
