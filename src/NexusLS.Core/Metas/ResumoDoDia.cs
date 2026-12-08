using NexusLS.Core.Services;

namespace NexusLS.Core.Metas;

/// <summary>
/// Resumo do dia (8.4), mostrado ao fechar o caixa em quatro telas curtas: quanto vendeu, o produto campeão, a hora de
/// pico e a comparação com o mesmo dia da semana passada (e a meta).
/// </summary>
public sealed record ResumoDoDia(
    DateTime Dia,
    long TotalCentavos,
    int Vendas,
    long TicketMedioCentavos,
    string? CampeaoNome,
    int CampeaoQuantidade,
    long CampeaoCentavos,
    int? CampeaoProdutoId,
    int? HoraDePico,
    IReadOnlyList<long> PorHora,           // 24 posições: quanto vendeu em cada hora cheia
    long TotalSemanaPassadaCentavos,
    int? VariacaoPercentual,               // null quando não há o mesmo dia na semana passada
    bool MetaBatida,
    bool TemMeta)
{
    /// <summary>Monta o resumo com as vendas do dia (hora e valor) e o total do mesmo dia da semana passada.</summary>
    public static ResumoDoDia Montar(DateTime dia, IReadOnlyList<(DateTime Hora, long Centavos)> vendasDoDia, long totalSemanaPassada,
        ProdutoMaisVendido? campeao, SituacaoMeta? meta)
    {
        var total = vendasDoDia.Sum(v => v.Centavos);
        var porHora = new long[24];
        foreach (var v in vendasDoDia) porHora[v.Hora.Hour] += v.Centavos;
        int? pico = total > 0 ? Array.IndexOf(porHora, porHora.Max()) : null;
        int? variacao = totalSemanaPassada > 0
            ? (int)Math.Round((total - totalSemanaPassada) * 100m / totalSemanaPassada, MidpointRounding.AwayFromZero)
            : null;
        return new ResumoDoDia(dia.Date, total, vendasDoDia.Count, vendasDoDia.Count > 0 ? total / vendasDoDia.Count : 0,
            campeao?.Nome, campeao?.Quantidade ?? 0, campeao?.FaturamentoCentavos ?? 0, campeao?.ProdutoId, pico, porHora,
            totalSemanaPassada, variacao, meta?.Batida ?? false, meta is { TemMeta: true });
    }

    /// <summary>As telas que valem a pena mostrar: quem não vendeu nada ou não tem campeão pula as que não fazem sentido.</summary>
    public IReadOnlyList<string> Telas()
    {
        var t = new List<string> { "total" };
        if (CampeaoNome is not null) t.Add("campeao");
        if (HoraDePico is not null) t.Add("pico");
        if (VariacaoPercentual is not null || TemMeta) t.Add("comparacao");
        return t;
    }
}
