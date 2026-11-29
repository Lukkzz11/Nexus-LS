using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>O primeiro uso: loja sem nome, sem produtos e sem vendas. Loja em funcionamento nunca cai aqui.</summary>
public static class PrimeiroUso
{
    public static async Task<bool> PrecisaAsync(IDbContextFactory<PdvDbContext> fabrica)
    {
        await using var db = await fabrica.CreateDbContextAsync();
        var nome = await db.ConfiguracoesLoja.AsNoTracking().Where(c => c.Id == 1).Select(c => c.NomeLoja).FirstOrDefaultAsync();
        return (nome is null || nome == new ConfiguracaoLoja().NomeLoja)
               && !await db.Produtos.AnyAsync()
               && !await db.Vendas.AnyAsync();
    }
}
