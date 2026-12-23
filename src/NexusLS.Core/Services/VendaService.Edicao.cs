using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>Uma linha da compra depois de editada (o que o operador deixou na tela).</summary>
public sealed record ItemEditado(int ProdutoId, string Tamanho, int Quantidade, long PrecoUnitarioCentavos);

public partial class VendaService
{
    /// <summary>
    /// Corrige as peças de uma venda já feita (quantidade, tamanho, preço, tirar ou incluir peça). O estoque acompanha: o que
    /// sobrou de peça volta, o que passou sai, cada mudança vira uma movimentação "Correção" ligada à venda. O total, a conta
    /// a prazo do cliente e o pedido da venda a prazo são refeitos. O desconto e o acréscimo da venda ficam como estavam,
    /// a não ser que <paramref name="totalCentavos"/> diga o valor final: aí a diferença para a soma das peças vira desconto ou acréscimo.
    /// Só vale para venda em Dinheiro, Pix ou a prazo (sem pagamento já recebido), sem troca e sem vale-troca; nas demais
    /// (cartão, cheque, pagamento dividido) a correção mexeria em taxa e liquidação, então cancele e refaça a venda.
    /// </summary>
    public async Task<Venda> EditarItensAsync(int vendaId, IReadOnlyList<ItemEditado> novos, long? totalCentavos = null)
    {
        if (novos is null || novos.Count == 0)
            throw new RegraDeNegocioException("A compra precisa ter pelo menos uma peça. Para desfazê-la, cancele a venda.");
        foreach (var n in novos)
        {
            if (n.Quantidade <= 0) throw new RegraDeNegocioException("A quantidade de cada peça precisa ser maior que zero.");
            if (n.PrecoUnitarioCentavos < 0) throw new RegraDeNegocioException("O preço não pode ser negativo.");
        }

        if (totalCentavos < 0) throw new RegraDeNegocioException("O valor total não pode ser negativo.");

        await using var db = await _fabrica.CreateDbContextAsync();
        await using var transacao = await db.Database.BeginTransactionAsync();

        var venda = await db.Vendas.Include(v => v.Itens).Include(v => v.Pagamentos).FirstOrDefaultAsync(v => v.Id == vendaId)
            ?? throw new RegraDeNegocioException("Venda não encontrada.");
        if (venda.Cancelada) throw new RegraDeNegocioException("Venda cancelada não pode ser editada.");
        if (venda.Dividida || venda.ValeTrocaCentavos > 0 || venda.ValeTrocaId is not null)
            throw new RegraDeNegocioException("Esta venda foi paga em mais de uma forma ou com vale-troca. Cancele e refaça a venda para mudar as peças.");
        if (venda.FormaPagamento is not (FormaPagamento.Dinheiro or FormaPagamento.Pix or FormaPagamento.APrazo))
            throw new RegraDeNegocioException("Só dá para editar as peças de venda em Dinheiro, Pix ou a prazo. Em cartão ou cheque, cancele e refaça a venda.");
        if (await TrocaService.TemDevolucaoAsync(db, venda.Id))
            throw new RegraDeNegocioException("Esta venda teve troca. Não dá para mudar as peças dela.");
        if (venda.ValorAPrazoCentavos > 0 && venda.ClienteId is int cid)
        {
            var titulo = (await ClienteService.ContaAsync(db, cid)).DaVenda(venda.Id);
            if (titulo is { PagoCentavos: > 0 })
                throw new RegraDeNegocioException($"Esta venda a prazo já recebeu {Dinheiro.Formatar(titulo.PagoCentavos)} em pagamentos e não pode mudar de peças.");
        }

        var ids = novos.Select(n => n.ProdutoId).Concat(venda.Itens.Select(i => i.ProdutoId)).Distinct().ToList();
        var produtos = await db.Produtos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var grades = await db.TamanhosProduto.Where(t => ids.Contains(t.ProdutoId)).ToListAsync();

        // Quanto de cada produto+tamanho saía do estoque antes e quanto sai agora.
        var antes = new Dictionary<(int, string), int>();
        foreach (var i in venda.Itens.Where(i => i.BaixouEstoque))
            antes[(i.ProdutoId, i.Tamanho)] = antes.GetValueOrDefault((i.ProdutoId, i.Tamanho)) + i.Quantidade;

        var itens = new List<ItemVenda>();
        var depois = new Dictionary<(int, string), int>();
        foreach (var n in novos)
        {
            if (!produtos.TryGetValue(n.ProdutoId, out var produto))
                throw new RegraDeNegocioException("Produto da compra não encontrado.");
            var tamanho = NomeTamanho(n.Tamanho);
            var jaTinha = venda.Itens.FirstOrDefault(i => i.ProdutoId == n.ProdutoId);
            var baixa = jaTinha?.BaixouEstoque ?? !produto.VenderSemBaixa;
            if (baixa && !grades.Any(t => t.ProdutoId == n.ProdutoId && t.Tamanho == tamanho))
                throw new RegraDeNegocioException($"O produto \"{produto.Nome}\" não tem o tamanho {tamanho}.");
            itens.Add(new ItemVenda
            {
                ProdutoId = n.ProdutoId,
                NomeProduto = jaTinha?.NomeProduto ?? produto.Nome,
                Tamanho = tamanho,
                PrecoUnitarioCentavos = n.PrecoUnitarioCentavos,
                Quantidade = n.Quantidade,
                TotalCentavos = n.PrecoUnitarioCentavos * n.Quantidade,
                BaixouEstoque = baixa,
                CustoUnitarioCentavos = jaTinha?.CustoUnitarioCentavos ?? produto.PrecoCustoCentavos
            });
            if (baixa) depois[(n.ProdutoId, tamanho)] = depois.GetValueOrDefault((n.ProdutoId, tamanho)) + n.Quantidade;
        }

        // Estoque: confere antes de mexer em qualquer coisa.
        var agora = _agora();
        var chaves = antes.Keys.Concat(depois.Keys).Distinct().ToList();
        var faltas = new List<string>();
        foreach (var k in chaves)
        {
            var delta = depois.GetValueOrDefault(k) - antes.GetValueOrDefault(k); // > 0: sai mais estoque
            if (delta <= 0) continue;
            var linha = grades.FirstOrDefault(t => t.ProdutoId == k.Item1 && t.Tamanho == k.Item2);
            if (linha is null || linha.Estoque < delta)
                faltas.Add($"\"{produtos[k.Item1].Nome}\" {k.Item2} (faltam {delta - (linha?.Estoque ?? 0)})");
        }
        if (faltas.Count > 0)
            throw new RegraDeNegocioException("Estoque insuficiente para: " + string.Join("; ", faltas) + ".");

        foreach (var k in chaves)
        {
            var delta = depois.GetValueOrDefault(k) - antes.GetValueOrDefault(k);
            if (delta == 0) continue;
            var linha = grades.FirstOrDefault(t => t.ProdutoId == k.Item1 && t.Tamanho == k.Item2);
            if (linha is null)
            {   // tamanho tirado da grade depois da venda: recria só para a peça voltar
                linha = new ProdutoTamanho { ProdutoId = k.Item1, Tamanho = k.Item2, Estoque = 0 };
                db.TamanhosProduto.Add(linha);
                grades.Add(linha);
            }
            linha.Estoque -= delta;
            produtos[k.Item1].EstoqueAtual -= delta;
            db.Movimentacoes.Add(new MovimentacaoEstoque
            {
                ProdutoId = k.Item1, DataHora = agora, Tipo = TipoMovimentacao.Correcao, Quantidade = -delta, Tamanho = k.Item2,
                Motivo = $"Edição da venda #{venda.Id}", VendaId = venda.Id
            });
        }

        // Troca as linhas e refaz o total (desconto e acréscimo ficam como estavam).
        var totalAntigo = venda.TotalCentavos;
        var resumoAntes = string.Join(", ", venda.Itens.Select(i => $"{i.Quantidade}× {i.NomeProduto} {i.Tamanho}"));
        db.RemoveRange(venda.Itens);
        venda.Itens.Clear();
        foreach (var i in itens) venda.Itens.Add(i);
        venda.SubtotalCentavos = itens.Sum(i => i.TotalCentavos);
        var desconto = Math.Min(venda.DescontoCentavos, venda.SubtotalCentavos);
        venda.DescontoCentavos = desconto;
        if (totalCentavos is long final)
        {
            venda.DescontoCentavos = desconto = Math.Max(0, venda.SubtotalCentavos - final);
            venda.AcrescimoCentavos = Math.Max(0, final - venda.SubtotalCentavos);
        }
        venda.TotalCentavos = venda.SubtotalCentavos - desconto + venda.AcrescimoCentavos;
        if (venda.ValorRecebidoCentavos is long recebido)
        {
            if (recebido < venda.TotalCentavos) recebido = venda.TotalCentavos;
            venda.ValorRecebidoCentavos = recebido;
            venda.TrocoCentavos = recebido - venda.TotalCentavos;
        }
        if (venda.ValorAPrazoCentavos > 0 && venda.ClienteId is int clienteId && venda.TotalCentavos > totalAntigo)
            await ValidarLimiteAsync(db, clienteId, venda.TotalCentavos - totalAntigo);

        // O pedido que nasceu desta venda (a prazo) acompanha as novas peças.
        var pedidos = await db.Pedidos.Include(p => p.Itens)
            .Where(p => p.VendaId == venda.Id && p.Status != StatusPedido.Cancelado).ToListAsync();
        foreach (var p in pedidos)
        {
            db.RemoveRange(p.Itens);
            p.Itens.Clear();
            foreach (var i in itens)
                p.Itens.Add(new ItemPedido { ProdutoId = i.ProdutoId, Nome = i.NomeProduto, Tamanho = i.Tamanho, Quantidade = i.Quantidade, PrecoUnitarioCentavos = i.PrecoUnitarioCentavos });
            p.TotalCentavos = venda.TotalCentavos;
            p.AtualizadoEm = agora;
        }

        AtividadeService.Registrar(db, TipoAtividade.VendaEditada,
            $"Editou as peças da venda #{venda.Id}: {Dinheiro.Formatar(totalAntigo)} → {Dinheiro.Formatar(venda.TotalCentavos)}. Antes: {resumoAntes}. Agora: "
            + string.Join(", ", itens.Select(i => $"{i.Quantidade}× {i.NomeProduto} {i.Tamanho}")),
            $"Venda #{venda.Id}", await NomeDoOperadorAsync(db), agora);

        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return venda;
    }
}
