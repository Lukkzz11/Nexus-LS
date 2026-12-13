using System.Net.Http.Json;
using System.Text.Json;
using NexusLS.Core.Sincronizacao.Operacional;

namespace NexusLS.Android;

/// <summary>Guarda o pareamento (nuvem da loja) e o login do usuário. A senha nunca é guardada: só o token de renovação, no cofre do Android.</summary>
public static class NuvemDaLoja
{
    private const string ChavePareamento = "nuvem.pareamento";
    private const string ChaveEmail = "nuvem.email";
    private const string ChaveRenovacao = "nuvem.renovacao";
    private const string ChaveEntrou = "nuvem.entrou";

    public static DadosDePareamento? Pareamento
    {
        get
        {
            var json = Preferences.Default.Get<string?>(ChavePareamento, null);
            if (json is null) return null;
            try { return JsonSerializer.Deserialize<DadosDePareamento>(json); } catch (JsonException) { return null; }
        }
    }

    public static string? Email => Preferences.Default.Get<string?>(ChaveEmail, null);
    public static bool Entrou => Pareamento is not null && Email is not null && Preferences.Default.Get(ChaveEntrou, false);

    public static void Parear(DadosDePareamento dados)
    {
        Sair();
        Preferences.Default.Set(ChavePareamento, JsonSerializer.Serialize(dados));
    }

    private static string? _idTokenCache;
    private static DateTime _idTokenExpiraUtc;

    public static void Sair()
    {
        _idTokenCache = null;
        _idTokenExpiraUtc = DateTime.MinValue;
        Preferences.Default.Remove(ChavePareamento);
        Preferences.Default.Remove(ChaveEmail);
        Preferences.Default.Remove(ChaveEntrou);
        SecureStorage.Default.Remove(ChaveRenovacao);
    }

    /// <summary>Obtém um idToken válido do Firebase usando o refresh token guardado no cofre do Android.</summary>
    public static async Task<string?> ObterIdTokenAsync(bool forcarRenovacao = false, CancellationToken ct = default)
    {
        var dados = Pareamento;
        if (dados is null || !Entrou) return null;

        if (!forcarRenovacao && !string.IsNullOrEmpty(_idTokenCache) && DateTime.UtcNow < _idTokenExpiraUtc)
            return _idTokenCache;

        var refresh = await SecureStorage.Default.GetAsync(ChaveRenovacao);
        if (string.IsNullOrWhiteSpace(refresh)) return null;

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        using var conteudo = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refresh
        });
        using var resp = await http.PostAsync(
            $"https://securetoken.googleapis.com/v1/token?key={Uri.EscapeDataString(dados.ApiKey)}",
            conteudo, ct);
        if (!resp.IsSuccessStatusCode) return null;

        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("id_token", out var idEl)) return null;

        _idTokenCache = idEl.GetString();
        var expSeg = root.TryGetProperty("expires_in", out var expEl) && int.TryParse(expEl.GetString(), out var s) ? s : 3600;
        _idTokenExpiraUtc = DateTime.UtcNow.AddSeconds(Math.Max(60, expSeg - 120));

        if (root.TryGetProperty("refresh_token", out var novoRefEl))
        {
            var novoRef = novoRefEl.GetString();
            if (!string.IsNullOrEmpty(novoRef))
                await SecureStorage.Default.SetAsync(ChaveRenovacao, novoRef);
        }
        return _idTokenCache;
    }

    /// <summary>Entra com e-mail e senha do usuário no projeto da loja. Devolve a mensagem de erro, ou nulo se deu certo.</summary>
    public static async Task<string?> EntrarAsync(string? email, string? senha)
    {
        var dados = Pareamento;
        if (dados is null) return "Pareie o celular com o Nexus primeiro.";
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(senha)) return "Digite o e-mail e a senha.";
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            using var resposta = await http.PostAsJsonAsync(
                $"https://identitytoolkit.googleapis.com/v1/accounts:signInWithPassword?key={Uri.EscapeDataString(dados.ApiKey)}",
                new { email = email.Trim(), password = senha, returnSecureToken = true });
            var json = await resposta.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            if (!resposta.IsSuccessStatusCode) return TraduzirErro(doc.RootElement);
            var renovacao = doc.RootElement.GetProperty("refreshToken").GetString();
            if (string.IsNullOrEmpty(renovacao)) return "A nuvem não devolveu o acesso. Tente de novo.";
            await SecureStorage.Default.SetAsync(ChaveRenovacao, renovacao);
            Preferences.Default.Set(ChaveEntrou, true);
            Preferences.Default.Set(ChaveEmail, email.Trim());
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return "Sem conexão com a nuvem. Confira a internet do celular.";
        }
    }

    public static string TraduzirErro(JsonElement raiz)
    {
        var codigo = raiz.TryGetProperty("error", out var e) && e.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";
        if (codigo.StartsWith("INVALID_PASSWORD") || codigo.StartsWith("INVALID_LOGIN_CREDENTIALS") || codigo.StartsWith("EMAIL_NOT_FOUND"))
            return "E-mail ou senha incorretos.";
        if (codigo.StartsWith("USER_DISABLED")) return "Este usuário está desativado.";
        if (codigo.StartsWith("TOO_MANY_ATTEMPTS")) return "Muitas tentativas. Espere um pouco e tente de novo.";
        if (codigo.StartsWith("API_KEY") || codigo.StartsWith("INVALID_API_KEY")) return "A chave da nuvem do QR não é válida. Gere o QR de novo no Nexus.";
        return "Não consegui entrar na nuvem (" + (codigo.Length > 0 ? codigo : "erro desconhecido") + ").";
    }
}
