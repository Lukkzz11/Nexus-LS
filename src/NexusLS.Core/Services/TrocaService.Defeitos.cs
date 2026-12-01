using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>A lista de peças com defeito: consultar, ler o código da etiqueta e dar um destino.</summary>
public partial class TrocaService
{
    /// <summary>O conteúdo do código de barras da etiqueta de defeito. O prefixo evita confusão com cupom e produto.</summary>
    public static string CodigoDeDefeito(int id) => "DEF" + id.ToString(CultureInfo.InvariantCulture);

    /// <summary>O número da peça de um código de defeito ("DEF3", "def 3"); nulo se o texto não é um.</summary>
    public static int? LerCodigoDeDefeito(string? texto)
    {
        var limpo = (texto ?? "").Trim();
        if (!limpo.StartsWith("DEF", StringComparison.OrdinalIgnoreCase)) return null;
        return int.TryParse(limpo[3..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
    }

    public static string Nome(SituacaoDefeito s) => s switch
    {
        SituacaoDefeito.Aguardando => "Separada, aguardando",
        SituacaoDefeito.Consertada => "Consertada, voltou ao estoque",
        SituacaoDefeito.Descartada => "Descartada",
        SituacaoDefeito.DevolvidaAoFornecedor => "Devolvida ao fornecedor",
        _ => "Troca cancelada"
    };

    /// <summary>As peças que esperam destino primeiro; depois as mais novas.</summary>
    public async Task<IReadOnlyList<PecaDefeito>> ListarDefeitosAsync(bool soAguardando = false)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var q = db.PecasDefeito.AsNoTracking().Where(p => p.Situacao != SituacaoDefeito.Cancelada);
        if (soAguardando) q = q.Where(p => p.Situacao == SituacaoDefeito.Aguardando);
        var lista = await q.ToListAsync();
        return lista.OrderBy(p => p.Situacao != SituacaoDefeito.Aguardando).ThenByDescending(p => p.Id).ToList();
    }

    /// <summary>
    /// Separa uma peça do estoque porque está com defeito (veio assim do fornecedor, rasgou na loja...). Tira a quantidade do estoque
    /// do tamanho, deixa a movimentação no histórico e põe a peça na lista de defeitos. Sem troca de origem: <c>DevolucaoId</c> e <c>VendaId</c> ficam 0.
    /// </summary>
    public async Task<PecaDefeito> RegistrarDefeitoDoEstoqueAsync(int produtoId, string tamanho, int quantidade, string defeito)
    {
        if (quantidade <= 0) throw new RegraDeNegocioException("A quantidade com defeito deve ser maior que zero.");
        if (string.IsNullOrWhiteSpace(defeito)) throw new RegraDeNegocioException("Descreva o defeito da peça.");
        tamanho = string.IsNullOrWhiteSpace(tamanho) ? Tamanhos.SemTamanho : tamanho.Trim();

        await using var db = await _fabrica.CreateDbContextAsync();
        await using var transacao = await db.Database.BeginTransactionAsync();
        var produto = await db.Produtos.FirstOrDefaultAsync(p => p.Id == produtoId)
            ?? throw new RegraDeNegocioException("Produto não encontrado.");
        var linha = await db.TamanhosProduto.FirstOrDefaultAsync(t => t.ProdutoId == produtoId && t.Tamanho == tamanho)
            ?? throw new RegraDeNegocioException($"O tamanho {tamanho} não está cadastrado neste produto.");
        if (linha.Estoque < quantidade)
            throw new RegraDeNegocioException($"Só há {linha.Estoque} peça(s) no estoque deste tamanho.");

        var agora = _agora();
        var texto = defeito.Trim();
        linha.Estoque -= quantidade;
        produto.EstoqueAtual -= quantidade;
        var peca = new PecaDefeito
        {
            ProdutoId = produtoId,
            NomeProduto = produto.Nome,
            Tamanho = tamanho,
            Quantidade = quantidade,
            Defeito = texto.Length > 300 ? texto[..300] : texto,
            PodeVoltarAoEstoque = true,
            CriadoEm = agora,
            Operador = await NomeDoOperadorAsync(db)
        };
        db.PecasDefeito.Add(peca);
        db.Movimentacoes.Add(new MovimentacaoEstoque
        {
            ProdutoId = produtoId,
            DataHora = agora,
            Tipo = TipoMovimentacao.Perda,
            Quantidade = -quantidade,
            Tamanho = tamanho,
            Motivo = "Peça com defeito: " + peca.Defeito
        });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return peca;
    }

    /// <summary>Quantas peças (somando as quantidades) esperam destino.</summary>
    public async Task<int> ContarPecasComDefeitoAguardandoAsync()
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        return await db.PecasDefeito.AsNoTracking().Where(p => p.Situacao == SituacaoDefeito.Aguardando).SumAsync(p => (int?)p.Quantidade) ?? 0;
    }

    public async Task<PecaDefeito?> ObterDefeitoAsync(int id)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        return await db.PecasDefeito.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
    }

    /// <summary>Dá o destino da peça. Consertada devolve a quantidade ao estoque do tamanho.</summary>
    public async Task<PecaDefeito> ResolverDefeitoAsync(int id, SituacaoDefeito destino)
    {
        if (destino is not (SituacaoDefeito.Consertada or SituacaoDefeito.Descartada or SituacaoDefeito.DevolvidaAoFornecedor))
            throw new RegraDeNegocioException("Escolha o que foi feito com a peça.");

        await using var db = await _fabrica.CreateDbContextAsync();
        await using var transacao = await db.Database.BeginTransactionAsync();
        var peca = await db.PecasDefeito.FirstOrDefaultAsync(p => p.Id == id)
            ?? throw new RegraDeNegocioException("Peça com defeito não encontrada.");
        if (peca.Situacao != SituacaoDefeito.Aguardando)
            throw new RegraDeNegocioException($"Essa peça já foi resolvida: {Nome(peca.Situacao)}.");

        var agora = _agora();
        var operador = await NomeDoOperadorAsync(db);
        if (destino == SituacaoDefeito.Consertada && peca.PodeVoltarAoEstoque)
        {
            var produto = await db.Produtos.FirstOrDefaultAsync(p => p.Id == peca.ProdutoId)
                ?? throw new RegraDeNegocioException("O produto desta peça não existe mais no estoque.");
            var linha = await db.TamanhosProduto.FirstOrDefaultAsync(t => t.ProdutoId == peca.ProdutoId && t.Tamanho == peca.Tamanho);
            if (linha is null)
            {
                linha = new ProdutoTamanho { ProdutoId = peca.ProdutoId, Tamanho = peca.Tamanho, Estoque = 0 };
                db.TamanhosProduto.Add(linha);
            }
            linha.Estoque += peca.Quantidade;
            produto.EstoqueAtual += peca.Quantidade;
            db.Movimentacoes.Add(new MovimentacaoEstoque
            {
                ProdutoId = peca.ProdutoId,
                DataHora = agora,
                Tipo = TipoMovimentacao.Devolucao,
                Quantidade = peca.Quantidade,
                Tamanho = peca.Tamanho,
                Motivo = $"Peça com defeito {CodigoDeDefeito(peca.Id)} consertada",
                VendaId = peca.VendaId
            });
        }

        peca.Situacao = destino;
        peca.ResolvidoEm = agora;
        peca.ResolvidoPor = operador;
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return peca;
    }
}
