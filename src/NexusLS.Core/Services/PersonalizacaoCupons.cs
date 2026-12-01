using System.Text.Json;

namespace NexusLS.Core.Services;

/// <summary>O que a loja ajustou num documento impresso. Vazio/nulo = o padrão do Nexus.</summary>
public sealed class PersonalizacaoDocumento
{
    public const int TituloMaximo = 40;
    public const int TextoMaximo = 300;

    /// <summary>Troca o título do documento (ex.: "COMPROVANTE DE TROCA").</summary>
    public string? Titulo { get; set; }
    /// <summary>Mensagem logo abaixo do título.</summary>
    public string? Topo { get; set; }
    /// <summary>Mensagem no fim do documento. No vale e no comprovante para presente, substitui o texto padrão.</summary>
    public string? Rodape { get; set; }
    /// <summary>Linhas em branco no fim (0 a 15). Nulo = o padrão do documento.</summary>
    public int? LinhasFinais { get; set; }

    public bool EstaVazio => string.IsNullOrWhiteSpace(Titulo) && string.IsNullOrWhiteSpace(Topo)
                             && string.IsNullOrWhiteSpace(Rodape) && LinhasFinais is null;
}

/// <summary>
/// Os ajustes dos documentos impressos (além do cupom de venda, que tem a sua própria tela): guardados em JSON numa
/// coluna só da configuração da loja. JSON ruim ou vazio vale como "tudo no padrão".
/// </summary>
public sealed class PersonalizacaoCupons
{
    public const string Presente = "presente";
    public const string Troca = "troca";
    public const string Vale = "vale";
    public const string Defeito = "defeito";
    public const string Separacao = "separacao";
    public const int JsonMaximo = 8000;

    private static readonly JsonSerializerOptions Opcoes = new() { WriteIndented = false };

    /// <summary>Aviso embaixo do código de barras de troca (cupom de venda e comprovante para presente).</summary>
    public bool AvisoTrocaLigado { get; set; } = true;
    public string? AvisoTroca { get; set; }
    public Dictionary<string, PersonalizacaoDocumento> Documentos { get; set; } = new();

    public PersonalizacaoDocumento Doc(string chave) =>
        Documentos.TryGetValue(chave, out var d) && d is not null ? d : new PersonalizacaoDocumento();

    public static PersonalizacaoCupons Ler(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new PersonalizacaoCupons();
        try { return JsonSerializer.Deserialize<PersonalizacaoCupons>(json, Opcoes) ?? new PersonalizacaoCupons(); }
        catch (JsonException ex)
        {
            Diagnostico.RegistroDeLog.Falha("ler os ajustes dos cupons (voltando ao padrão)", ex);
            return new PersonalizacaoCupons();
        }
    }

    /// <summary>JSON para guardar; vazio quando nada foi mudado.</summary>
    public string Gravar()
    {
        foreach (var chave in Documentos.Where(p => p.Value is null || p.Value.EstaVazio).Select(p => p.Key).ToList())
            Documentos.Remove(chave);
        if (AvisoTrocaLigado && string.IsNullOrWhiteSpace(AvisoTroca) && Documentos.Count == 0) return "";
        return JsonSerializer.Serialize(this, Opcoes);
    }
}
