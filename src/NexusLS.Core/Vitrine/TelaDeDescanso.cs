using System.Text.Json;
using NexusLS.Core.Models;

namespace NexusLS.Core.Vitrine;

/// <summary>
/// Tela de descanso do PDV (seção 8.2, nº 4 do VISUAL_NOVO): depois de alguns minutos sem venda a tela do cliente vira
/// uma vitrine com o logo, um relógio, as promoções passando e uma faixa de avisos.
/// </summary>
public sealed record ConfiguracaoTelaDeDescanso(bool Ligada = true, int Minutos = ConfiguracaoTelaDeDescanso.MinutosPadrao, string? Avisos = null)
{
    public const int MinutosPadrao = 3;
    public const int MinutosMaximo = 120;

    public const string AvisosPadrao =
        "Aceitamos Pix, cartão de débito e crédito\nPeça sua nota fiscal\nPromoções válidas enquanto durar o estoque\nObrigado pela preferência!";

    /// <summary>Os minutos que valem: 1 a 120 (fora disso, o padrão).</summary>
    public int MinutosValidos => Minutos is >= 1 and <= MinutosMaximo ? Minutos : MinutosPadrao;

    /// <summary>Os avisos da faixa, um por linha; vazio usa os de exemplo.</summary>
    public IReadOnlyList<string> ListaDeAvisos()
    {
        var texto = string.IsNullOrWhiteSpace(Avisos) ? AvisosPadrao : Avisos;
        return texto.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => l.Length > 0).ToList();
    }

    /// <summary>A faixa pronta para correr: os avisos separados por " • ".</summary>
    public string TextoDaFaixa() => string.Join("    •    ", ListaDeAvisos());
}

/// <summary>Guarda a configuração da tela de descanso num arquivo desta instalação (é deste computador/caixa).</summary>
public sealed class ConfiguracaoTelaDeDescansoStore
{
    private readonly string _caminho;
    public ConfiguracaoTelaDeDescansoStore(string caminho) => _caminho = caminho;

    public static string CaminhoPadrao() => Path.Combine(
        NexusLS.Core.Data.PastasDoUsuario.LocalAppData, "NexusLS", "tela-de-descanso.json");

    public ConfiguracaoTelaDeDescanso Ler()
    {
        try
        {
            if (!File.Exists(_caminho)) return new();
            return JsonSerializer.Deserialize<ConfiguracaoTelaDeDescanso>(File.ReadAllText(_caminho)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Salvar(ConfiguracaoTelaDeDescanso config)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_caminho)!);
        var tmp = _caminho + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, _caminho, overwrite: true);
    }
}

/// <summary>Uma promoção da vitrine: o selo ("Oferta", "Destaque"), o produto, o "de" riscado e o "por".</summary>
public sealed record PromocaoDaVitrine(string Selo, string Nome, string? De, string Por, string? Foto);

public static class PromocoesDaVitrine
{
    public const int Maximo = 12;

    /// <summary>
    /// As promoções vêm do cadastro: primeiro os produtos com preço promocional (menor que o preço normal), depois os
    /// marcados como destaque. Só produtos ativos e com estoque (ou que vendem sem baixa). No máximo <see cref="Maximo"/>.
    /// </summary>
    public static List<PromocaoDaVitrine> Montar(IEnumerable<Produto> produtos,
        IReadOnlyDictionary<string, AjusteProdutoCatalogo> ajustes, Func<string?, string?>? caminhoDaFoto = null)
    {
        var ofertas = new List<(PromocaoDaVitrine P, long Desconto)>();
        var destaques = new List<PromocaoDaVitrine>();
        foreach (var p in produtos)
        {
            if (!p.Ativo || p.Sobra || p.PrecoVendaCentavos <= 0) continue;
            if (!p.VenderSemBaixa && p.EstoqueAtual <= 0) continue;
            if (!ajustes.TryGetValue(p.Guid.ToString(), out var aj) || !aj.Visivel) continue;
            var foto = caminhoDaFoto?.Invoke(p.FotoArquivo);
            if (aj.PromocaoCentavos > 0 && aj.PromocaoCentavos < p.PrecoVendaCentavos)
                ofertas.Add((new PromocaoDaVitrine("Oferta", p.Nome, Services.Dinheiro.Formatar(p.PrecoVendaCentavos),
                    Services.Dinheiro.Formatar(aj.PromocaoCentavos), foto), p.PrecoVendaCentavos - aj.PromocaoCentavos));
            else if (aj.Destaque)
                destaques.Add(new PromocaoDaVitrine("Destaque", p.Nome, null, Services.Dinheiro.Formatar(p.PrecoVendaCentavos), foto));
        }
        return ofertas.OrderByDescending(o => o.Desconto).Select(o => o.P)
            .Concat(destaques)
            .Take(Maximo).ToList();
    }
}
