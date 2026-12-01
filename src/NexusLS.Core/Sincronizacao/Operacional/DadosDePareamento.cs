using System.Text.Json;

namespace NexusLS.Core.Sincronizacao.Operacional;

/// <summary>
/// O que o QR de pareamento leva para o Nexus Mobile: só o endereço da nuvem da loja (projeto, chave pública da API e
/// código da loja). NUNCA leva senha: o usuário digita o e-mail e a senha dele no celular.
/// (Arquivo sem dependências: o app Android compila este mesmo arquivo.)
/// </summary>
public sealed partial record DadosDePareamento(string ProjectId, string ApiKey, string LojaId)
{
    public const string Prefixo = "nexus-mobile:1:";

    public static string Montar(string projectId, string apiKey, string lojaId) =>
        Prefixo + JsonSerializer.Serialize(new { p = projectId.Trim(), k = apiKey.Trim(), l = lojaId.Trim() });

    /// <summary>Lê o texto do QR. Devolve nulo se não for um código do Nexus Mobile.</summary>
    public static DadosDePareamento? Ler(string? texto)
    {
        if (texto is null || !texto.StartsWith(Prefixo, StringComparison.Ordinal)) return null;
        try
        {
            using var doc = JsonDocument.Parse(texto[Prefixo.Length..]);
            var r = doc.RootElement;
            string Campo(string nome) => r.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
            var d = new DadosDePareamento(Campo("p"), Campo("k"), Campo("l"));
            return d.ProjectId.Length > 0 && d.ApiKey.Length > 0 && d.LojaId.Length > 0 ? d : null;
        }
        catch (JsonException) { return null; }
    }
}
