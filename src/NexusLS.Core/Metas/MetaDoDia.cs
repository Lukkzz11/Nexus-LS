using System.Text.Json;

namespace NexusLS.Core.Metas;

/// <summary>
/// Meta do dia (8.4): ligada por padrão. Sem valor fixo, a meta é sugerida pela média do mesmo dia da semana nas
/// últimas 4 semanas (os dias com venda), arredondada para cima em R$ 50.
/// </summary>
public sealed record ConfiguracaoMeta(bool Ligada = true, long ValorFixoCentavos = 0, Dictionary<string, long>? PorVendedor = null,
    bool MostrarNoPdv = true, bool MostrarNoInicio = true, bool MostrarPulso = true, bool MostrarNoResumo = true,
    long MetaSemanaCentavos = 0, long MetaMesCentavos = 0)
{
    /// <summary>A meta combinada para um vendedor (zero/nulo = não tem meta própria).</summary>
    public long DoVendedor(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome) || PorVendedor is null) return 0;
        foreach (var (k, v) in PorVendedor) if (string.Equals(k.Trim(), nome.Trim(), StringComparison.OrdinalIgnoreCase)) return Math.Max(0, v);
        return 0;
    }

    /// <summary>Lê "Nome = 800,00" (uma por linha). Linha que não dá para entender volta em <paramref name="erro"/>.</summary>
    public static Dictionary<string, long> LerPorVendedor(string texto, out string? erro)
    {
        erro = null;
        var d = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var bruta in (texto ?? "").Replace("\r", "").Split((char)10))
        {
            var linha = bruta.Trim();
            if (linha.Length == 0) continue;
            var corte = linha.LastIndexOf('=');
            if (corte <= 0 || !Services.Dinheiro.TentarConverter(linha[(corte + 1)..].Trim(), out var valor) || valor <= 0)
            { erro = $"Não entendi a linha \"{linha}\". Escreva assim: Ana = 800,00"; continue; }
            d[linha[..corte].Trim()] = valor;
        }
        return d;
    }

    public static string TextoPorVendedor(Dictionary<string, long>? d) =>
        d is null ? "" : string.Join(Environment.NewLine, d.OrderBy(x => x.Key).Select(x => $"{x.Key} = {Services.Dinheiro.Formatar(x.Value).Replace("R$ ", "")}"));
}

public sealed class ConfiguracaoMetaStore(string caminho)
{
    public static string CaminhoPadrao() =>
        Path.Combine(NexusLS.Core.Data.PastasDoUsuario.LocalAppData, "NexusLS", "meta-do-dia.json");

    public ConfiguracaoMeta Ler()
    {
        try
        {
            if (!File.Exists(caminho)) return new();
            return JsonSerializer.Deserialize<ConfiguracaoMeta>(File.ReadAllText(caminho)) ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Salvar(ConfiguracaoMeta c)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        File.WriteAllText(caminho, JsonSerializer.Serialize(c));
    }
}

/// <summary>Como está a meta agora.</summary>
public sealed record SituacaoMeta(long FeitoCentavos, long MetaCentavos)
{
    public bool TemMeta => MetaCentavos > 0;
    public double Fracao => TemMeta ? Math.Clamp((double)FeitoCentavos / MetaCentavos, 0, 1) : 0;
    public bool Batida => TemMeta && FeitoCentavos >= MetaCentavos;
    public long FaltaCentavos => Math.Max(0, MetaCentavos - FeitoCentavos);
}

public static class MetaDoDia
{
    public const long Arredondamento = 5000; // R$ 50
    public const int Semanas = 4;

    /// <summary>
    /// A meta sugerida para <paramref name="hoje"/>: média do mesmo dia da semana nas últimas semanas (só dias com venda);
    /// sem nenhum, a média dos dias com venda dos últimos 28 dias; sem venda nenhuma, zero (sem meta).
    /// </summary>
    public static long Sugerir(IReadOnlyDictionary<DateTime, long> totaisPorDia, DateTime hoje)
    {
        var dia = hoje.Date;
        var mesmoDia = Enumerable.Range(1, Semanas).Select(s => dia.AddDays(-7 * s))
            .Select(d => totaisPorDia.TryGetValue(d, out var t) ? t : 0).Where(t => t > 0).ToList();
        if (mesmoDia.Count == 0)
            mesmoDia = totaisPorDia.Where(kv => kv.Key.Date < dia && kv.Key.Date >= dia.AddDays(-7 * Semanas) && kv.Value > 0)
                .Select(kv => kv.Value).ToList();
        if (mesmoDia.Count == 0) return 0;
        var media = (long)mesmoDia.Average();
        return (media + Arredondamento - 1) / Arredondamento * Arredondamento;
    }

    /// <summary>A meta valendo: o valor fixo da configuração ou a sugerida; zero quando a meta está desligada.</summary>
    public static long Valendo(ConfiguracaoMeta c, IReadOnlyDictionary<DateTime, long> totaisPorDia, DateTime hoje) =>
        !c.Ligada ? 0 : c.ValorFixoCentavos > 0 ? c.ValorFixoCentavos : Sugerir(totaisPorDia, hoje);

    /// <summary>Como está a meta de hoje (nulo quando não há meta: desligada ou sem histórico para sugerir).</summary>
    public static async Task<SituacaoMeta?> SituacaoDeHojeAsync(Services.VendaService vendas, ConfiguracaoMeta config, DateTime hoje)
    {
        if (!config.Ligada) return null;
        var totais = await vendas.TotaisPorDiaAsync(hoje.Date.AddDays(-7 * Semanas), hoje.Date);
        var meta = Valendo(config, totais, hoje);
        return meta <= 0 ? null : new SituacaoMeta(totais.TryGetValue(hoje.Date, out var feito) ? feito : 0, meta);
    }

    /// <summary>A segunda-feira da semana de <paramref name="dia"/> (a semana da meta vai de segunda a domingo).</summary>
    public static DateTime InicioDaSemana(DateTime dia)
    {
        var d = dia.Date;
        return d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
    }

    /// <summary>Como está a meta da semana (segunda até hoje) ou do mês (dia 1 até hoje). Nulo quando não há meta (valor zero).</summary>
    public static async Task<SituacaoMeta?> SituacaoDoPeriodoAsync(Services.VendaService vendas, long metaCentavos, DateTime de, DateTime hoje)
    {
        if (metaCentavos <= 0) return null;
        var totais = await vendas.TotaisPorDiaAsync(de.Date, hoje.Date);
        return new SituacaoMeta(totais.Where(kv => kv.Key.Date >= de.Date && kv.Key.Date <= hoje.Date).Sum(kv => kv.Value), metaCentavos);
    }

    /// <summary>A venda nova fez a meta virar batida agora (antes não estava)?</summary>
    public static bool BateuAgora(SituacaoMeta antes, SituacaoMeta depois) => !antes.Batida && depois.Batida;
}
