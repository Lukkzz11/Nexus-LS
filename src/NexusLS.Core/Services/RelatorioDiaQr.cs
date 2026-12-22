using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>Uma venda dentro do relatório completo do dia (nunca leva custo nem lucro).</summary>
public sealed record VendaDoRelatorio(int Id, DateTime DataHora, string Vendedor, string Cliente, string Pagamento,
    long TotalCentavos, int Pecas, bool Cancelada);

/// <summary>O relatório completo de um dia, o que o celular mostra depois de ler o QR.</summary>
public sealed record RelatorioDiaCompleto(
    DateTime Dia, int Vendas, int Canceladas, int Pecas, long TotalCentavos, long DescontoCentavos,
    long AcrescimoCentavos, IReadOnlyList<ResumoForma> PorForma, IReadOnlyList<VendaDoRelatorio> Lista);

/// <summary>
/// "Imprimir relatório": o papel leva só o código do dia num QR Code (nenhum valor). Os números ficam no computador
/// e só aparecem para quem entrou no Nexus pelo celular.
/// </summary>
public static class RelatorioDiaQr
{
    private const string Prefixo = "NEXUS-DIA:";

    public static string Codigo(DateTime dia) => Prefixo + dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>O dia escrito no código, ou null se o QR não é um relatório do Nexus.</summary>
    public static DateTime? LerCodigo(string? texto)
    {
        texto = texto?.Trim();
        if (texto is null || !texto.StartsWith(Prefixo, StringComparison.OrdinalIgnoreCase)) return null;
        return DateTime.TryParseExact(texto[Prefixo.Length..], "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var dia) ? dia : null;
    }

    /// <summary>O texto do papel (o QR é desenhado embaixo pela impressora). Sem valores de propósito.</summary>
    public static string TextoDoPapel(DateTime dia, string? nomeLoja, int colunas, DateTime agora)
    {
        string Centro(string t) => t.Length >= colunas ? t[..colunas] : new string(' ', (colunas - t.Length) / 2) + t;
        return string.Join('\n',
            Centro((nomeLoja ?? "").Trim().ToUpper(CultureInfo.GetCultureInfo("pt-BR"))),
            Centro("RELATORIO DO DIA"),
            Centro(dia.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)),
            "",
            Centro("Leia o QR no Nexus do celular"),
            Centro("Impresso " + agora.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture)));
    }

    public static async Task<RelatorioDiaCompleto> MontarAsync(IDbContextFactory<PdvDbContext> fabrica, DateTime dia,
        CancellationToken ct = default)
    {
        var inicio = dia.Date;
        var fim = inicio.AddDays(1);
        await using var db = await fabrica.CreateDbContextAsync(ct);
        var vendas = await db.Vendas.AsNoTracking().Include(v => v.Itens).Include(v => v.Pagamentos).Include(v => v.Cliente)
            .Where(v => v.DataHora >= inicio && v.DataHora < fim)
            .OrderBy(v => v.DataHora).ThenBy(v => v.Id).ToListAsync(ct);
        return Montar(vendas, inicio);
    }

    public static RelatorioDiaCompleto Montar(IReadOnlyList<Venda> vendas, DateTime dia)
    {
        var validas = vendas.Where(v => !v.Cancelada).ToList();
        return new RelatorioDiaCompleto(dia.Date, validas.Count, vendas.Count - validas.Count,
            validas.Sum(v => v.Itens.Sum(i => i.Quantidade)), validas.Sum(v => v.TotalCentavos),
            validas.Sum(v => v.DescontoCentavos), validas.Sum(v => v.AcrescimoCentavos),
            RelatorioService.ResumoPorForma(vendas),
            vendas.Select(v => new VendaDoRelatorio(v.Id, v.DataHora, v.Operador?.Trim() ?? "", v.Cliente?.Nome ?? "",
                v.PagamentoTexto, v.TotalCentavos, v.Itens.Sum(i => i.Quantidade), v.Cancelada)).ToList());
    }
}
