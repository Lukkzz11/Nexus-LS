namespace NexusLS.Core.Metas;

/// <summary>Uma venda do dia no Pulso: a hora (em horas decimais, 14,5 = 14h30) e o valor.</summary>
public sealed record PontoDoPulso(double Hora, long Centavos);

/// <summary>
/// Pulso da loja (8.4): a linha do dia (o acumulado vendido hora a hora), cada venda um ponto, sobre a faixa do
/// movimento normal do mesmo dia da semana (média do acumulado nas últimas 4 semanas, com mínimo e máximo).
/// </summary>
public sealed record PulsoDaLoja(
    IReadOnlyList<PontoDoPulso> Pontos,
    IReadOnlyList<long> Acumulado,          // por hora cheia 0..24: quanto já tinha sido vendido até ali (hoje)
    IReadOnlyList<long> NormalMedia,        // por hora cheia 0..24: acumulado médio do mesmo dia da semana
    IReadOnlyList<long> NormalMinimo,
    IReadOnlyList<long> NormalMaximo,
    double HoraAgora,
    string? Aviso)
{
    public const int Semanas = 4;
    public const double MinutosParaAviso = 90;

    /// <summary>Monta o pulso de <paramref name="agora"/> com as vendas de hoje e as das últimas semanas.</summary>
    public static PulsoDaLoja Montar(IReadOnlyList<(DateTime Hora, long Centavos)> vendas, DateTime agora)
    {
        var hoje = agora.Date;
        var pontos = vendas.Where(v => v.Hora.Date == hoje && v.Hora <= agora)
            .Select(v => new PontoDoPulso(v.Hora.TimeOfDay.TotalHours, v.Centavos)).ToList();
        var horaAgora = agora.TimeOfDay.TotalHours;

        long[] AcumuladoDe(DateTime dia, double ate)
        {
            var r = new long[25];
            for (var h = 0; h <= 24; h++)
                r[h] = h > ate ? r[Math.Max(0, h - 1)] : vendas.Where(v => v.Hora.Date == dia && v.Hora.TimeOfDay.TotalHours <= h).Sum(v => v.Centavos);
            return r;
        }

        var semanas = Enumerable.Range(1, Semanas).Select(s => hoje.AddDays(-7 * s))
            .Where(d => vendas.Any(v => v.Hora.Date == d)).Select(d => AcumuladoDe(d, 24)).ToList();
        long[] media = new long[25], minimo = new long[25], maximo = new long[25];
        if (semanas.Count > 0)
            for (var h = 0; h <= 24; h++)
            {
                var col = semanas.Select(s => s[h]).ToList();
                media[h] = (long)col.Average();
                minimo[h] = col.Min();
                maximo[h] = col.Max();
            }

        var acumulado = new long[25];
        for (var h = 0; h <= 24; h++)
            acumulado[h] = h > horaAgora ? acumulado[Math.Max(0, h - 1)] : pontos.Where(p => p.Hora <= h).Sum(p => p.Centavos);

        return new PulsoDaLoja(pontos, acumulado, media, minimo, maximo, horaAgora, AvisoDeParada(vendas, agora));
    }

    /// <summary>
    /// Aviso discreto: a loja está parada há mais de 90 min num horário em que, nas últimas semanas, costumava vender
    /// (alguma venda nesta hora do mesmo dia da semana). Nulo quando está tudo normal.
    /// </summary>
    public static string? AvisoDeParada(IReadOnlyList<(DateTime Hora, long Centavos)> vendas, DateTime agora)
    {
        var hoje = agora.Date;
        var ultima = vendas.Where(v => v.Hora <= agora && v.Hora.Date == hoje).Select(v => v.Hora).DefaultIfEmpty(hoje.AddHours(8)).Max();
        if ((agora - ultima).TotalMinutes < MinutosParaAviso) return null;
        var costumaVender = Enumerable.Range(1, Semanas).Select(s => hoje.AddDays(-7 * s))
            .Count(d => vendas.Any(v => v.Hora.Date == d && Math.Abs(v.Hora.TimeOfDay.TotalHours - agora.TimeOfDay.TotalHours) <= 1)) >= 2;
        if (!costumaVender) return null;
        var min = (int)(agora - ultima).TotalMinutes;
        return $"Sem vendas há {min / 60}h{min % 60:00}. Nesse horário a loja costuma vender.";
    }
}
