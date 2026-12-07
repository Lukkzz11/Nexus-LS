using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace NexusLS.Catalogo.Services;

public sealed record ResultadoDeployNuvem(
    bool Sucesso,
    string Mensagem,
    string? UrlPublicada = null,
    string? InstrucaoDns = null);

/// <summary>
/// Publica o site gerado diretamente via API REST na Vercel ou na Netlify — sem precisar de Node, npm ou Git.
/// Também vincula domínio próprio na Vercel e devolve o registro DNS exato para o lojista apontar.
/// </summary>
public sealed class DeployNuvemService
{
    private readonly HttpClient _http;

    public DeployNuvemService(HttpClient? http = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
    }

    public async Task<ResultadoDeployNuvem> PublicarVercelAsync(
        string pastaSite,
        string token,
        string nomeProjeto,
        string? dominioProprio = null,
        IProgress<string>? progresso = null)
    {
        if (string.IsNullOrWhiteSpace(token))
            return new ResultadoDeployNuvem(false, "Informe o Token da API da Vercel (vercel.com/account/tokens).");

        var projeto = LimparNomeProjeto(nomeProjeto);
        if (string.IsNullOrWhiteSpace(projeto))
            return new ResultadoDeployNuvem(false, "Informe o nome do projeto na Vercel (ex.: catalogo-minhaloja).");

        progresso?.Report("Empacotando arquivos do site para a Vercel...");
        var arquivos = new List<object>();
        foreach (var caminho in Directory.EnumerateFiles(pastaSite, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(pastaSite, caminho).Replace('\\', '/');
            var bytes = await File.ReadAllBytesAsync(caminho);
            arquivos.Add(new
            {
                file = rel,
                data = Convert.ToBase64String(bytes),
                encoding = "base64"
            });
        }

        var payload = new
        {
            name = projeto,
            files = arquivos,
            target = "production",
            projectSettings = new { framework = (string?)null }
        };

        progresso?.Report($"Enviando {arquivos.Count} arquivo(s) para a Vercel...");
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.vercel.com/v13/deployments");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var resp = await _http.SendAsync(req);
        var corpo = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            return new ResultadoDeployNuvem(false, $"Vercel retornou erro {(int)resp.StatusCode}: {ExtrairErroJson(corpo)}");

        string? url = null;
        try
        {
            using var doc = JsonDocument.Parse(corpo);
            if (doc.RootElement.TryGetProperty("url", out var u) && u.GetString() is { } s)
                url = s.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? s : $"https://{s}";
        }
        catch { /* segue */ }

        string? instrucaoDns = null;
        var domLimpo = (dominioProprio ?? "").Replace("https://", "").Replace("http://", "").Trim().TrimEnd('/');
        if (!string.IsNullOrWhiteSpace(domLimpo) && domLimpo.Contains('.') && !domLimpo.EndsWith(".vercel.app", StringComparison.OrdinalIgnoreCase))
        {
            progresso?.Report($"Vinculando domínio próprio {domLimpo} na Vercel...");
            instrucaoDns = await VincularDominioVercelAsync(token.Trim(), projeto, domLimpo);
        }

        return new ResultadoDeployNuvem(
            true,
            $"Site publicado na Vercel com sucesso! ({arquivos.Count} arquivo(s))",
            url ?? $"https://{projeto}.vercel.app",
            instrucaoDns);
    }

    private async Task<string> VincularDominioVercelAsync(string token, string projeto, string dominio)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"https://api.vercel.com/v10/projects/{Uri.EscapeDataString(projeto)}/domains");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            req.Content = new StringContent(JsonSerializer.Serialize(new { name = dominio }), Encoding.UTF8, "application/json");
            using var resp = await _http.SendAsync(req);
            var ehSubdominio = dominio.Split('.').Length >= 3;
            return ehSubdominio
                ? $"No painel do seu domínio (Registro.br / Cloudflare / GoDaddy), crie um registro CNAME apontando '{dominio.Split('.')[0]}' para 'cname.vercel-dns.com'."
                : $"No painel do seu domínio, crie um registro A apontando '@' para '76.76.21.21' (e CNAME 'www' para 'cname.vercel-dns.com').";
        }
        catch
        {
            return "No painel DNS do seu domínio, aponte CNAME para 'cname.vercel-dns.com'.";
        }
    }

    public async Task<ResultadoDeployNuvem> PublicarNetlifyAsync(
        string caminhoZip,
        string token,
        string siteId,
        IProgress<string>? progresso = null)
    {
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(siteId))
            return new ResultadoDeployNuvem(false, "Informe o Token da Netlify e o Site ID.");

        progresso?.Report("Enviando pacote ZIP para a Netlify...");
        var bytes = await File.ReadAllBytesAsync(caminhoZip);
        using var req = new HttpRequestMessage(HttpMethod.Post, $"https://api.netlify.com/api/v1/sites/{Uri.EscapeDataString(siteId.Trim())}/deploys");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        req.Content = new ByteArrayContent(bytes);
        req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");

        using var resp = await _http.SendAsync(req);
        var corpo = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            return new ResultadoDeployNuvem(false, $"Netlify retornou erro {(int)resp.StatusCode}: {ExtrairErroJson(corpo)}");

        string? url = null;
        try
        {
            using var doc = JsonDocument.Parse(corpo);
            if (doc.RootElement.TryGetProperty("ssl_url", out var u) && u.GetString() is { } s) url = s;
            else if (doc.RootElement.TryGetProperty("url", out var u2) && u2.GetString() is { } s2) url = s2;
        }
        catch { /* segue */ }

        return new ResultadoDeployNuvem(true, "Site publicado na Netlify com sucesso!", url);
    }

    private static string LimparNomeProjeto(string nome)
    {
        var sb = new StringBuilder();
        foreach (var ch in (nome ?? "").ToLowerInvariant())
            if (char.IsLetterOrDigit(ch) || ch == '-') sb.Append(ch);
            else if (ch == ' ' || ch == '_') sb.Append('-');
        return sb.ToString().Trim('-');
    }

    private static string ExtrairErroJson(string corpo)
    {
        try
        {
            using var doc = JsonDocument.Parse(corpo);
            if (doc.RootElement.TryGetProperty("error", out var e) && e.TryGetProperty("message", out var m))
                return m.GetString() ?? corpo;
            if (doc.RootElement.TryGetProperty("message", out var m2))
                return m2.GetString() ?? corpo;
        }
        catch { /* texto puro */ }
        return corpo.Length > 180 ? corpo[..180] : corpo;
    }
}
