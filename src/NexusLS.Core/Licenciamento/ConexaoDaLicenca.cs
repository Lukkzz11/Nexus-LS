using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NexusLS.Core.Diagnostico;
using NexusLS.Core.Sincronizacao.Firebase;

namespace NexusLS.Core.Licenciamento;

/// <summary>Os dados do Firebase da loja que o License Manager guarda dentro da licença (8.24).</summary>
public record ConexaoDaLoja(string ProjectId, string ApiKey, string Email, string Senha, string? Bucket = null);

/// <summary>
/// O Firebase da loja guardado na licença, para o computador se conectar sozinho. O documento da licença pode ser lido por
/// quem souber a chave, então os dados vão CIFRADOS (AES-256-GCM, chave derivada da chave da licença por PBKDF2): quem tem
/// a licença consegue abrir, quem só viu o documento não. O License Manager (web) cifra do mesmo jeito.
/// Formato: "v1." + base64(sal 16 + nonce 12 + tag 16 + texto cifrado).
/// </summary>
public static class ConexaoDaLicenca
{
    private const string Prefixo = "v1.";
    private const int Iteracoes = 200_000;

    private static byte[] Chave(string chaveDaLicenca, byte[] sal) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(chaveDaLicenca.Trim().ToUpperInvariant()), sal, Iteracoes, HashAlgorithmName.SHA256, 32);

    public static string Cifrar(string chaveDaLicenca, ConexaoDaLoja c)
    {
        var sal = RandomNumberGenerator.GetBytes(16);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var claro = JsonSerializer.SerializeToUtf8Bytes(new { projectId = c.ProjectId, apiKey = c.ApiKey, email = c.Email, senha = c.Senha, bucket = c.Bucket });
        var cifrado = new byte[claro.Length]; var tag = new byte[16];
        using (var aes = new AesGcm(Chave(chaveDaLicenca, sal), 16)) aes.Encrypt(nonce, claro, cifrado, tag);
        return Prefixo + Convert.ToBase64String(sal.Concat(nonce).Concat(tag).Concat(cifrado).ToArray());
    }

    /// <summary>Abre os dados. Nulo se o texto está estragado ou se a chave da licença não é a certa.</summary>
    public static ConexaoDaLoja? Decifrar(string chaveDaLicenca, string? texto)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(texto) || !texto.StartsWith(Prefixo)) return null;
            var b = Convert.FromBase64String(texto[Prefixo.Length..]);
            if (b.Length < 16 + 12 + 16) return null;
            var claro = new byte[b.Length - 44];
            using (var aes = new AesGcm(Chave(chaveDaLicenca, b[..16]), 16)) aes.Decrypt(b[16..28], b[44..], b[28..44], claro);
            using var j = JsonDocument.Parse(claro);
            string? T(string n) => j.RootElement.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var c = new ConexaoDaLoja(T("projectId") ?? "", T("apiKey") ?? "", T("email") ?? "", T("senha") ?? "", T("bucket"));
            return c.ProjectId.Length > 0 && c.ApiKey.Length > 0 && c.Email.Length > 0 && c.Senha.Length > 0 ? c : null;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException or ArgumentException) { return null; }
    }

    public enum Resultado { SemConexaoNaLicenca, JaConectado, Conectou, SemInternet, NaoDeuParaAbrir }

    /// <summary>
    /// Lê (só leitura) o campo "conexaoLoja" da licença e, se este computador ainda não tem o Firebase da loja (ou tem outro),
    /// grava a configuração aqui. A senha vai protegida pelo Windows (DPAPI), como sempre.
    /// </summary>
    public static async Task<Resultado> AplicarAsync(HttpClient http, string chaveDaLicenca, ConfiguracaoFirebaseStore store, CancellationToken ct = default)
    {
        string texto;
        try
        {
            var url = $"https://firestore.googleapis.com/v1/projects/{FonteLicencaFirestore.ProjetoPadrao}/databases/(default)/documents/licencas/{Uri.EscapeDataString(chaveDaLicenca)}?key={FonteLicencaFirestore.ChaveApiPadrao}&mask.fieldPaths=conexaoLoja";
            using var r = await http.GetAsync(url, ct).ConfigureAwait(false);
            if (r.StatusCode == HttpStatusCode.NotFound) return Resultado.SemConexaoNaLicenca;
            if (!r.IsSuccessStatusCode) return Resultado.SemInternet;
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            if (!doc.RootElement.TryGetProperty("fields", out var f) || !f.TryGetProperty("conexaoLoja", out var c) || !c.TryGetProperty("stringValue", out var s))
                return Resultado.SemConexaoNaLicenca;
            texto = s.GetString() ?? "";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { return Resultado.SemInternet; }

        var dados = Decifrar(chaveDaLicenca, texto);
        if (dados is null) return Resultado.NaoDeuParaAbrir;

        var atual = store.Carregar();
        if (atual.EstaCompleta && atual.ProjectId == dados.ProjectId && atual.Email == dados.Email) return Resultado.JaConectado;
        try
        {
            store.Salvar(new ConfiguracaoFirebase { ProjectId = dados.ProjectId, ApiKey = dados.ApiKey, Bucket = dados.Bucket ?? "", Email = dados.Email }, dados.Senha);
            RegistroDeLog.Info("Firebase da loja conectado pela licença.");
            return Resultado.Conectou;
        }
        catch (Exception ex) { RegistroDeLog.Falha("conectar o Firebase pela licença", ex); return Resultado.NaoDeuParaAbrir; }
    }
}
