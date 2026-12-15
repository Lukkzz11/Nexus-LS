using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>O que fazer com um produto para a grade ficar como na tabela (nada é apagado se o tamanho tem estoque).</summary>
public sealed record AjusteDeGrade(int ProdutoId, string Nome, string Referencia, IReadOnlyList<string> Adicionar,
    IReadOnlyList<string> Remover, IReadOnlyList<string> Presos);

/// <summary>Resultado da conferência da tabela com o estoque da loja.</summary>
public sealed record PlanoDeTamanhos(IReadOnlyList<AjusteDeGrade> Ajustes, IReadOnlyList<string> SemProduto, int JaCertos);

/// <summary>
/// Tamanhos certos por referência (pedido do Lucas, 16/12/2026; tabela na seção 8.36/8.36b do MD). Primeiro MOSTRA o que mudaria
/// (<see cref="PlanejarAsync"/>), depois aplica (<see cref="AplicarAsync"/>). Tamanho com estoque nunca é removido (fica como "preso").
/// Regras: P a GG normal; G1 a G6 extra; G7 a G10 super; números de 2 em 2 (36, 38, 40...).
/// </summary>
public static class CorrecaoDeTamanhos
{
    private static readonly string[] Letras = { "PP", "P", "M", "G", "GG", "G1", "G2", "G3", "G4", "G5", "G6", "G7", "G8", "G9", "G10" };

    /// <summary>Referência → faixa ("40 ao 50", "G1 ao G6", "P ao GG").</summary>
    public static readonly IReadOnlyList<(string Referencia, string Faixa)> Tabela = new[]
    {
        ("1402", "40 ao 50"), ("BRM 101", "40 ao 48"), ("101", "52 ao 56"), ("003", "G1 ao G6"), ("1450", "G1 ao G6"),
        ("1509", "P ao GG"), ("1509X", "G1 ao G4"), ("1501", "P ao G2"), ("1511", "38 ao 44"), ("1510", "36 ao 48"), ("1503", "36 ao 48"),
        ("1016", "P ao GG"), ("1017", "G1 ao G6"), ("1017 Super", "G7 ao G10"), ("1015", "G1 ao G6"), ("1015 Super", "G7 ao G10"),
        ("1014", "P ao GG"), ("8606", "P ao G2"), ("1026", "G1 ao G6"), ("1018", "G1 ao G6"), ("1201", "P ao G1"), ("1205", "P ao G1"),
        ("2002", "G1 ao G6"), ("2002 Super", "G7 ao G10"), ("9000", "P ao GG"), ("10000", "G1 ao G6"), ("10000 Super", "G7 ao G10"),
        ("8000", "P ao G1"), ("001", "P ao G1"), ("0828", "P ao G4"), ("0826", "P ao G1"),
        ("1435", "P ao GG"), ("1435X", "G1 ao G6"), ("1435 Super", "G7 ao G10"),
        ("1102", "P ao GG"), ("1104", "P ao G1"), ("1108", "P ao G1"), ("1108X", "G1 ao G4"),
    };

    /// <summary>Produtos novos que o Lucas pediu para criar (preço depois): não são criados sozinhos, só listados.</summary>
    public static readonly IReadOnlyList<string> ParaCriar = new[]
    {
        "Short linho importado (próxima referência 14xx livre, P ao GG)",
        "Camisa social dry fit (1105 ou 1106, P ao G1)",
    };

    private static string Chave(string? referencia) => new string((referencia ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();

    /// <summary>Abre a faixa em tamanhos: letras na ordem de venda; números de 2 em 2.</summary>
    public static IReadOnlyList<string> Expandir(string faixa)
    {
        var partes = faixa.Split(" ao ", StringSplitOptions.TrimEntries);
        if (partes.Length != 2) throw new ArgumentException("Faixa inválida: " + faixa);
        if (int.TryParse(partes[0], out var de) && int.TryParse(partes[1], out var ate))
            return Enumerable.Range(0, Math.Max(0, (ate - de) / 2 + 1)).Select(i => (de + i * 2).ToString()).ToArray();
        var i0 = Array.IndexOf(Letras, partes[0].ToUpperInvariant());
        var i1 = Array.IndexOf(Letras, partes[1].ToUpperInvariant());
        if (i0 < 0 || i1 < i0) throw new ArgumentException("Faixa inválida: " + faixa);
        return Letras[i0..(i1 + 1)];
    }

    private static bool Especial(string tamanho) =>
        string.Equals(tamanho, Tamanhos.SemTamanho, StringComparison.OrdinalIgnoreCase)
        || string.Equals(tamanho, "Único", StringComparison.OrdinalIgnoreCase) || string.Equals(tamanho, "Unico", StringComparison.OrdinalIgnoreCase);

    public static async Task<PlanoDeTamanhos> PlanejarAsync(IDbContextFactory<PdvDbContext> fabrica, CancellationToken ct = default)
    {
        await using var db = await fabrica.CreateDbContextAsync(ct);
        var produtos = await db.Produtos.AsNoTracking().Where(p => p.Referencia != null).ToListAsync(ct);
        var tamanhos = (await db.TamanhosProduto.AsNoTracking().ToListAsync(ct)).GroupBy(t => t.ProdutoId).ToDictionary(g => g.Key, g => g.ToList());

        var ajustes = new List<AjusteDeGrade>();
        var semProduto = new List<string>();
        var certos = 0;
        foreach (var (referencia, faixa) in Tabela)
        {
            var alvo = Expandir(faixa);
            var achados = produtos.Where(p => Chave(p.Referencia) == Chave(referencia)).ToList();
            if (achados.Count == 0) { semProduto.Add(referencia); continue; }
            foreach (var p in achados)
            {
                var atuais = tamanhos.GetValueOrDefault(p.Id) ?? new();
                var nomes = atuais.Where(t => !Especial(t.Tamanho)).ToList();
                var adicionar = alvo.Where(a => !nomes.Any(t => string.Equals(t.Tamanho, a, StringComparison.OrdinalIgnoreCase))).ToList();
                var sobra = nomes.Where(t => !alvo.Contains(t.Tamanho, StringComparer.OrdinalIgnoreCase)).ToList();
                var remover = sobra.Where(t => t.Estoque == 0).Select(t => t.Tamanho).ToList();
                var presos = sobra.Where(t => t.Estoque != 0).Select(t => $"{t.Tamanho} ({t.Estoque})").ToList();
                if (adicionar.Count == 0 && remover.Count == 0 && presos.Count == 0) { certos++; continue; }
                ajustes.Add(new AjusteDeGrade(p.Id, p.Nome, referencia, adicionar, remover, presos));
            }
        }
        return new PlanoDeTamanhos(ajustes, semProduto, certos);
    }

    /// <summary>Aplica o plano: cria os tamanhos que faltam e tira os que sobram sem estoque. Devolve (adicionados, removidos).</summary>
    public static async Task<(int Adicionados, int Removidos)> AplicarAsync(IDbContextFactory<PdvDbContext> fabrica, ProdutoService produtos,
        PlanoDeTamanhos plano, CancellationToken ct = default)
    {
        int add = 0, rem = 0;
        foreach (var a in plano.Ajustes)
        {
            if (a.Adicionar.Count > 0) add += (await produtos.AdicionarGradeAsync(a.ProdutoId, a.Adicionar)).Count;
            foreach (var t in a.Remover) { await produtos.RemoverTamanhoAsync(a.ProdutoId, t); rem++; }
        }
        return (add, rem);
    }
}
