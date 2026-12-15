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

    /// <summary>
    /// Acrescenta o login (e-mail e senha) ao código de pareamento, para o celular entrar sozinho ao ler o QR.
    /// Só deve aparecer na tela do PC, na hora, para o dono: quem ler esse QR tem acesso à loja.
    /// </summary>
    public static string AcrescentarLogin(string codigo, string email, string senha)
    {
        if (!codigo.StartsWith(Prefixo, StringComparison.Ordinal)) return codigo;
        var json = System.Text.Json.Nodes.JsonNode.Parse(codigo[Prefixo.Length..])!.AsObject();
        json["e"] = email.Trim();
        json["s"] = senha;
        return Prefixo + json.ToJsonString();
    }

    /// <summary>Lê o login que veio no QR (se o dono gerou o QR com login). Nulo se o QR não trouxe e-mail e senha.</summary>
    public static (string Email, string Senha)? LerLogin(string? texto)
    {
        if (texto is null || !texto.StartsWith(Prefixo, StringComparison.Ordinal)) return null;
        try
        {
            using var doc = JsonDocument.Parse(texto[Prefixo.Length..]);
            var r = doc.RootElement;
            string Campo(string nome) => r.TryGetProperty(nome, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            var email = Campo("e").Trim();
            var senha = Campo("s");
            return email.Length > 0 && senha.Length > 0 ? (email, senha) : null;
        }
        catch (JsonException) { return null; }
    }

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
