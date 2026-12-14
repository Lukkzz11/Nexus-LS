using System.Security.Cryptography;
using System.Text.Json;
using NexusLS.Core.Atualizacao;

namespace NexusLS.Android;

/// <summary>Uma versão nova do Nexus Mobile publicada no GitHub.</summary>
public sealed record VersaoNova(VersaoPrograma Versao, Uri Url, long Tamanho, string? Sha256, string? Novidades = null);

/// <summary>
/// Atualização do app pelo mesmo caminho do Nexus do computador: o repositório público de releases do GitHub.
/// Cada release traz <c>NexusMobile.apk</c> (e o hash SHA-256). Só baixamos de endereços HTTPS do GitHub
/// e só instalamos se o hash conferir; o Android ainda exige que o APK novo tenha a mesma assinatura do instalado.
/// </summary>
public static class AtualizadorDoApp
{
    public const string Repositorio = "Lukkzz11/Nexus-LS---Update";
    public const string NomeDoApk = "NexusMobile.apk";
    private static readonly string[] Sufixos = { "github.com", "githubusercontent.com" };

    public static bool EnderecoDoGitHub(Uri u) =>
        u.Scheme == Uri.UriSchemeHttps && Sufixos.Any(s => u.Host == s || u.Host.EndsWith("." + s, StringComparison.OrdinalIgnoreCase));

    /// <summary>Lê o JSON do "release mais recente" e devolve a versão nova se ela é maior que <paramref name="atual"/>.</summary>
    public static VersaoNova? Analisar(string json, VersaoPrograma atual)
    {
        using var doc = JsonDocument.Parse(json);
        var raiz = doc.RootElement;
        if (raiz.TryGetProperty("draft", out var r) && r.GetBoolean()) return null;
        if (raiz.TryGetProperty("prerelease", out var p) && p.GetBoolean()) return null;
        if (!raiz.TryGetProperty("tag_name", out var tag) || !VersaoPrograma.TryParse(tag.GetString(), out var versao)) return null;
        if (versao <= atual) return null;
        if (!raiz.TryGetProperty("assets", out var assets)) return null;
        var novidades = raiz.TryGetProperty("body", out var bodyEl) && bodyEl.ValueKind == JsonValueKind.String
            ? bodyEl.GetString()
            : null;
        foreach (var a in assets.EnumerateArray())
        {
            if (!string.Equals(a.GetProperty("name").GetString(), NomeDoApk, StringComparison.OrdinalIgnoreCase)) continue;
            var texto = a.TryGetProperty("browser_download_url", out var b) ? b.GetString() : null;
            if (string.IsNullOrWhiteSpace(texto)) return null;
            var url = new Uri(texto);
            if (!EnderecoDoGitHub(url)) return null;
            string? sha = null;
            if (a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String && d.GetString()!.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                sha = d.GetString()![7..].ToLowerInvariant();
            return new VersaoNova(versao, url, a.TryGetProperty("size", out var t) ? t.GetInt64() : 0, sha, novidades);
        }
        return null;
    }

    public static async Task<VersaoNova?> VerificarAsync(HttpClient http, VersaoPrograma atual, CancellationToken ct = default)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repositorio}/releases/latest");
        pedido.Headers.UserAgent.ParseAdd("NexusMobile-Atualizador");
        pedido.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var resposta = await http.SendAsync(pedido, ct);
        if (!resposta.IsSuccessStatusCode) return null;
        return Analisar(await resposta.Content.ReadAsStringAsync(ct), atual);
    }

    /// <summary>Baixa o APK para <paramref name="destino"/> e confere o hash. Baixa num arquivo ".parcial" e só troca o nome se conferir, então nunca sobra APK pela metade.</summary>
    public static async Task BaixarAsync(
        HttpClient http,
        VersaoNova nova,
        string destino,
        CancellationToken ct = default,
        IProgress<(long Baixados, long Total)>? progresso = null,
        Action? aoIniciarConferencia = null)
    {
        if (string.IsNullOrEmpty(nova.Sha256)) throw new InvalidDataException("A atualização não traz o código de conferência (SHA-256).");
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        var parcial = destino + ".parcial";
        if (File.Exists(destino)) File.Delete(destino);
        try
        {
            using (var pedido = new HttpRequestMessage(HttpMethod.Get, nova.Url))
            {
                pedido.Headers.UserAgent.ParseAdd("NexusMobile-Atualizador");
                using var resposta = await http.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead, ct);
                resposta.EnsureSuccessStatusCode();
                var total = resposta.Content.Headers.ContentLength ?? nova.Tamanho;
                await using var origem = await resposta.Content.ReadAsStreamAsync(ct);
                await using var arquivo = File.Create(parcial);

                var buffer = new byte[81920];
                long baixados = 0;
                int lidos;
                var ultimoEnvio = Environment.TickCount64;
                progresso?.Report((0, total));

                while ((lidos = await origem.ReadAsync(buffer, ct)) > 0)
                {
                    await arquivo.WriteAsync(buffer.AsMemory(0, lidos), ct);
                    baixados += lidos;
                    var agora = Environment.TickCount64;
                    if (agora - ultimoEnvio >= 70)
                    {
                        ultimoEnvio = agora;
                        progresso?.Report((baixados, total));
                    }
                }
                progresso?.Report((baixados, total > 0 ? total : baixados));
            }
            aoIniciarConferencia?.Invoke();
            string hash;
            await using (var lido = File.OpenRead(parcial)) hash = Convert.ToHexString(await SHA256.HashDataAsync(lido, ct)).ToLowerInvariant();
            if (hash != nova.Sha256)
                throw new InvalidDataException("O arquivo baixado não confere com o publicado. A atualização foi descartada.");
            File.Move(parcial, destino);
        }
        catch
        {
            if (File.Exists(parcial)) File.Delete(parcial);
            throw;
        }
    }
}
