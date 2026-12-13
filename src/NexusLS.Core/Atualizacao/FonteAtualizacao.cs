using NexusLS.Core.Diagnostico;
using System.Collections.Concurrent;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace NexusLS.Core.Atualizacao;

/// <summary>Uma versão publicada: o que mudou, onde baixar e como conferir que o arquivo veio inteiro e sem alteração.</summary>
public record InfoVersao(VersaoPrograma Versao, string Notas, Uri UrlExe, long Tamanho, string? Sha256, DateTime? PublicadaEm);

/// <summary>De onde vêm as versões. Fica atrás de uma interface para testar sem internet.</summary>
public interface IFonteAtualizacao
{
    /// <summary>A versão mais nova publicada, ou nulo se ainda não há nenhuma.</summary>
    Task<InfoVersao?> UltimaAsync(CancellationToken ct = default);

    /// <summary>Baixa o arquivo da versão para <paramref name="destino"/>, avisando quantos bytes já vieram.</summary>
    Task BaixarAsync(InfoVersao versao, Stream destino, IProgress<long>? progresso, CancellationToken ct = default);
}

/// <summary>
/// Lê as versões de um repositório do GitHub (Releases). O repositório precisa ser PÚBLICO e conter só os instaladores:
/// o programa instalado no cliente não pode ter senha nem token do seu GitHub. Cada release tem o arquivo
/// <c>NexusLS.exe</c> e (se o GitHub não informar o hash sozinho) <c>NexusLS.exe.sha256</c> com o SHA-256 dele.
/// </summary>
public class FonteGitHub : IFonteAtualizacao
{
    public const string NomeDoExecutavel = "NexusLS.exe";
    public const string NomeDoHash = "NexusLS.exe.sha256";

    private static readonly string[] SufixosPermitidos = { "github.com", "githubusercontent.com" };

    /// <summary>
    /// Cache curto por HttpClient (60s) do JSON de releases/latest para que o Hub não dispare 6+ chamadas
    /// simultâneas à API pública do GitHub (limite de 60 req/hora por IP sem token).
    /// </summary>
    /// <remarks>
    /// Guarda a consulta em andamento (não só o resultado): as várias verificações que o Hub dispara juntas ao abrir
    /// esperam a mesma resposta em vez de cada uma fazer a sua chamada antes de o cache existir.
    /// Uma falha fica guardada por pouco tempo, para não insistir num GitHub que acabou de recusar.
    /// </remarks>
    private static readonly ConditionalWeakTable<HttpClient, ConcurrentDictionary<string, (DateTimeOffset Expira, Task<string?> Json)>> CacheReleases = new();
    private static readonly TimeSpan DuracaoCacheRelease = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan DuracaoCacheFalha = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Pasta onde a última resposta de cada repositório fica guardada em disco (com o ETag). Com ela: pergunta "mudou?" ao GitHub
    /// (resposta 304 não conta no limite de 60 por hora) e, se o limite estourar, usa a cópia de até um dia. Nulo = sem cache em disco.
    /// </summary>
    public static string? PastaPadraoDoCache { get; set; }

    /// <summary>Pasta do cache só desta fonte (testes); nula usa <see cref="PastaPadraoDoCache"/>.</summary>
    public string? PastaDoCache { get; init; }

    private static readonly TimeSpan IdadeMaximaDoCacheEmDisco = TimeSpan.FromHours(24);

    private sealed record CopiaDaRelease(string? ETag, DateTimeOffset SalvaEm, string Json);

    private string? CaminhoDoCache() => (PastaDoCache ?? PastaPadraoDoCache) is { Length: > 0 } pasta
        ? Path.Combine(pasta, "release-" + new string(_repositorio.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray()) + ".json")
        : null;

    private CopiaDaRelease? LerCopia()
    {
        try
        {
            return CaminhoDoCache() is { } caminho && File.Exists(caminho) ? JsonSerializer.Deserialize<CopiaDaRelease>(File.ReadAllText(caminho)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private void GuardarCopia(string? etag, string json)
    {
        try
        {
            if (CaminhoDoCache() is not { } caminho) return;
            Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
            var tmp = caminho + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(new CopiaDaRelease(etag, DateTimeOffset.UtcNow, json)));
            File.Move(tmp, caminho, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* sem cache em disco: só perde a economia */ }
    }

    private readonly HttpClient _http;
    private readonly string _repositorio;
    private readonly string _nomeDoExecutavel;
    private readonly string _nomeDoHash;
    private readonly Func<Uri, bool> _urlPermitida;

    /// <param name="repositorio">No formato dono/nome, por exemplo "Lukkzz11/Nexus-LS---Update".</param>
    /// <param name="nomeDoExecutavel">Nome do executável (ex: "NexusLS.exe" ou "NexusBarTender.exe").</param>
    /// <param name="nomeDoHash">Nome do arquivo com o hash (ex: "NexusLS.exe.sha256").</param>
    /// <param name="urlPermitida">Só para testes: troca a regra de quais endereços podem ser baixados.</param>
    public FonteGitHub(HttpClient http, string repositorio, string nomeDoExecutavel = NomeDoExecutavel, string nomeDoHash = NomeDoHash, Func<Uri, bool>? urlPermitida = null)
    {
        _http = http;
        _repositorio = repositorio.Trim().Trim('/');
        _nomeDoExecutavel = string.IsNullOrWhiteSpace(nomeDoExecutavel) ? NomeDoExecutavel : nomeDoExecutavel;
        _nomeDoHash = string.IsNullOrWhiteSpace(nomeDoHash) ? NomeDoHash : nomeDoHash;
        _urlPermitida = urlPermitida ?? EnderecoDoGitHub;
    }

    /// <summary>Só baixamos por HTTPS e só de endereços do próprio GitHub: um release adulterado não pode nos mandar para outro site.</summary>
    public static bool EnderecoDoGitHub(Uri url) =>
        url.Scheme == Uri.UriSchemeHttps && SufixosPermitidos.Any(s => url.Host == s || url.Host.EndsWith("." + s, StringComparison.OrdinalIgnoreCase));

    private Task<string?> ObterJsonUltimaReleaseAsync(CancellationToken ct)
    {
        var mapa = CacheReleases.GetOrCreateValue(_http);
        Task<string?> consulta;
        lock (mapa)
        {
            var agora = DateTimeOffset.UtcNow;
            if (mapa.TryGetValue(_repositorio, out var entrada) && Valida(entrada, agora))
            {
                consulta = entrada.Json;
            }
            else
            {
                consulta = BaixarJsonUltimaReleaseAsync();
                mapa[_repositorio] = (agora + DuracaoCacheRelease, consulta);
            }
        }
        return consulta.WaitAsync(ct);
    }

    private static bool Valida((DateTimeOffset Expira, Task<string?> Json) entrada, DateTimeOffset agora)
    {
        if (!entrada.Json.IsCompleted) return true; // ainda respondendo: espera junto
        if (entrada.Json.IsCompletedSuccessfully) return entrada.Expira > agora;
        return entrada.Expira - DuracaoCacheRelease + DuracaoCacheFalha > agora;
    }

    private async Task<string?> BaixarJsonUltimaReleaseAsync()
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{_repositorio}/releases/latest");
        pedido.Headers.UserAgent.ParseAdd("NexusLS-Atualizador");
        pedido.Headers.Accept.ParseAdd("application/vnd.github+json");
        var copia = LerCopia();
        if (copia?.ETag is { Length: > 0 } etagGuardado && System.Net.Http.Headers.EntityTagHeaderValue.TryParse(etagGuardado, out var condicao))
            pedido.Headers.IfNoneMatch.Add(condicao);

        using var resposta = await _http.SendAsync(pedido).ConfigureAwait(false);
        if (resposta.StatusCode == HttpStatusCode.NotModified && copia is not null)
        {
            GuardarCopia(copia.ETag, copia.Json);   // renova a data: continua valendo como "visto agora"
            return copia.Json;
        }
        if (resposta.StatusCode == HttpStatusCode.NotFound) return null; // repositório sem nenhuma versão publicada
        if (resposta.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
        {
            // A API recusou por limite (60/hora por IP sem login). O endereço web do GitHub não tem esse limite:
            // descobrimos a versão pelo redirecionamento de /releases/latest e montamos o mesmo JSON.
            var viaWeb = await JsonPelaPaginaWebAsync().ConfigureAwait(false);
            if (viaWeb is not null) return viaWeb;
            // Sem o plano B também: a cópia guardada (de até um dia) é melhor que nenhuma resposta.
            if (copia is not null && DateTimeOffset.UtcNow - copia.SalvaEm <= IdadeMaximaDoCacheEmDisco) return copia.Json;
            throw new RegraDeAtualizacaoException("O GitHub limitou temporariamente as consultas neste IP (limite por hora). Aguarde alguns minutos e tente novamente.");
        }
        resposta.EnsureSuccessStatusCode();
        var corpo = await resposta.Content.ReadAsStringAsync().ConfigureAwait(false);
        GuardarCopia(resposta.Headers.ETag?.ToString(), corpo);
        return corpo;
    }

    /// <summary>Plano B sem limite: lê a tag em <c>github.com/{repo}/releases/latest</c> e monta o JSON no formato da API.</summary>
    private async Task<string?> JsonPelaPaginaWebAsync()
    {
        try
        {
            using var pedido = new HttpRequestMessage(HttpMethod.Get, $"https://github.com/{_repositorio}/releases/latest");
            pedido.Headers.UserAgent.ParseAdd("NexusLS-Atualizador");
            using var resposta = await _http.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            var destino = resposta.RequestMessage?.RequestUri?.AbsolutePath ?? "";
            if ((int)resposta.StatusCode is >= 300 and < 400 && resposta.Headers.Location is { } loc) destino = loc.IsAbsoluteUri ? loc.AbsolutePath : loc.OriginalString;
            const string marca = "/releases/tag/";
            var i = destino.IndexOf(marca, StringComparison.Ordinal);
            if (i < 0) return null;
            var tag = Uri.UnescapeDataString(destino[(i + marca.Length)..]).Trim('/');
            if (tag.Length == 0 || !VersaoPrograma.TryParse(tag, out _)) return null;
            var baseUrl = $"https://github.com/{_repositorio}/releases/download/{Uri.EscapeDataString(tag)}/";
            return JsonSerializer.Serialize(new
            {
                tag_name = tag,
                draft = false,
                prerelease = false,
                body = "",
                assets = new[]
                {
                    new { name = _nomeDoExecutavel, browser_download_url = baseUrl + _nomeDoExecutavel },
                    new { name = _nomeDoHash, browser_download_url = baseUrl + _nomeDoHash },
                },
            });
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }

    public async Task<InfoVersao?> UltimaAsync(CancellationToken ct = default)
    {
        var corpoJson = await ObterJsonUltimaReleaseAsync(ct).ConfigureAwait(false);
        if (corpoJson is null) return null;

        using var json = JsonDocument.Parse(corpoJson);
        var raiz = json.RootElement;
        if (raiz.TryGetProperty("draft", out var rascunho) && rascunho.GetBoolean()) return null;
        if (raiz.TryGetProperty("prerelease", out var previa) && previa.GetBoolean()) return null;
        if (!raiz.TryGetProperty("tag_name", out var tag) || !VersaoPrograma.TryParse(tag.GetString(), out var versao)) return null;

        JsonElement? exe = null, hash = null;
        if (raiz.TryGetProperty("assets", out var assets))
            foreach (var a in assets.EnumerateArray())
            {
                var nome = a.GetProperty("name").GetString();
                if (string.Equals(nome, _nomeDoExecutavel, StringComparison.OrdinalIgnoreCase)) exe = a;
                else if (string.Equals(nome, _nomeDoHash, StringComparison.OrdinalIgnoreCase)) hash = a;
            }
        if (exe is not JsonElement arquivo) return null;

        // Se o asset fornecer "url" da API do GitHub, usamos ela como endereço preferencial.
        // O GitHub API com o cabeçalho 'Accept: application/octet-stream' redireciona via 302 direto
        // para a CDN Azure Blob (release-assets.githubusercontent.com), contornando o erro HTTP 504
        // que os gateways locais do Brasil enfrentam no endpoint web público /releases/download/.
        var urlApi = arquivo.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String ? u.GetString() : null;
        var urlDownload = arquivo.TryGetProperty("browser_download_url", out var b) ? b.GetString() : null;
        var urlEscolhida = !string.IsNullOrWhiteSpace(urlApi) ? urlApi : urlDownload;
        if (string.IsNullOrWhiteSpace(urlEscolhida)) return null;

        var url = new Uri(urlEscolhida);
        if (!_urlPermitida(url)) throw new InvalidDataException("O endereço do arquivo da atualização não é do GitHub e foi recusado.");

        var sha = Sha256Do(arquivo);
        if (sha is null && hash is JsonElement arquivoHash)
        {
            var urlHashApi = arquivoHash.TryGetProperty("url", out var uh) && uh.ValueKind == JsonValueKind.String ? uh.GetString() : null;
            var urlHashDl = arquivoHash.TryGetProperty("browser_download_url", out var bh) ? bh.GetString() : null;
            var candidatosHash = new[] { urlHashApi, urlHashDl }
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var candidato in candidatosHash)
            {
                var urlHash = new Uri(candidato!);
                if (!_urlPermitida(urlHash)) throw new InvalidDataException("O endereço do hash da atualização foi recusado.");

                using var pedidoHash = new HttpRequestMessage(HttpMethod.Get, urlHash);
                pedidoHash.Headers.UserAgent.ParseAdd("NexusLS-Atualizador/1.0");
                pedidoHash.Headers.Accept.ParseAdd("application/octet-stream");

                using var respHash = await _http.SendAsync(pedidoHash, ct).ConfigureAwait(false);
                if (respHash.IsSuccessStatusCode)
                {
                    var texto = await respHash.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    sha = texto.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant();
                    if (!string.IsNullOrWhiteSpace(sha)) break;
                }
            }
        }

        var tamanho = arquivo.TryGetProperty("size", out var t) ? t.GetInt64() : 0;
        DateTime? publicada = raiz.TryGetProperty("published_at", out var p) && p.ValueKind == JsonValueKind.String && DateTime.TryParse(p.GetString(), out var d) ? d : null;
        var notas = raiz.TryGetProperty("body", out var corpo) && corpo.ValueKind == JsonValueKind.String ? corpo.GetString() ?? "" : "";
        return new InfoVersao(versao, notas.Trim(), url, tamanho, sha, publicada);
    }

    public async Task BaixarAsync(InfoVersao versao, Stream destino, IProgress<long>? progresso, CancellationToken ct = default)
    {
        if (!_urlPermitida(versao.UrlExe)) throw new InvalidDataException("O endereço do arquivo da atualização foi recusado.");

        // Monta a lista de URLs candidatas: se a API do GitHub der 403 (rate limit), cai para o link web
        // (/releases/download/v...) que não entra no limite de 60 req/hora da API; se o link web der 504, tenta a API.
        var urlsParaTentar = new List<Uri> { versao.UrlExe };

        if (versao.UrlExe.Host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase))
        {
            var urlWeb = new Uri($"https://github.com/{_repositorio}/releases/download/v{versao.Versao}/{_nomeDoExecutavel}");
            if (_urlPermitida(urlWeb) && !urlsParaTentar.Contains(urlWeb))
                urlsParaTentar.Add(urlWeb);
        }
        else if (versao.UrlExe.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
            versao.UrlExe.AbsolutePath.Contains("/releases/download/"))
        {
            try
            {
                var infoApi = await UltimaAsync(ct).ConfigureAwait(false);
                if (infoApi != null && infoApi.UrlExe != versao.UrlExe && !urlsParaTentar.Contains(infoApi.UrlExe))
                {
                    urlsParaTentar.Insert(0, infoApi.UrlExe); // Coloca o endpoint da API na frente
                }
            }
            catch (Exception erro)
            {
                // Ignora se não conseguir consultar e segue com a lista existente
                RegistroDeLog.Falha("consultar outro endereço de download", erro);
            }
        }

        Exception? ultimoErro = null;
        foreach (var urlAtual in urlsParaTentar)
        {
            for (var tentativa = 1; tentativa <= 3; tentativa++)
            {
                try
                {
                    using var pedido = new HttpRequestMessage(HttpMethod.Get, urlAtual);
                    pedido.Headers.UserAgent.ParseAdd("NexusLS-Atualizador/1.0");
                    pedido.Headers.Accept.ParseAdd("application/octet-stream");

                    using var resposta = await _http.SendAsync(pedido, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);

                    // Rate limit na API do GitHub (403/429): pula direto para a próxima URL candidata (link web sem limite).
                    if (resposta.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                    {
                        ultimoErro = new RegraDeAtualizacaoException("O GitHub limitou temporariamente as consultas neste IP (limite por hora). Aguarde alguns minutos e tente novamente.");
                        break;
                    }

                    // Se recebeu erro transitório do gateway (ex: 502, 503, 504), tenta novamente
                    if ((int)resposta.StatusCode is 502 or 503 or 504)
                    {
                        ultimoErro = new HttpRequestException($"Servidor temporariamente indisponível ({resposta.StatusCode}) ao acessar {urlAtual.Host}.");
                        if (tentativa < 3)
                        {
                            await Task.Delay(TimeSpan.FromSeconds(1.5 * tentativa), ct).ConfigureAwait(false);
                            continue;
                        }
                        break; // Tenta próxima URL candidata se esta falhou
                    }

                    resposta.EnsureSuccessStatusCode();

                    destino.SetLength(0); // Garante stream limpo caso seja uma nova tentativa
                    await using var origem = await resposta.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                    var bloco = new byte[81920];
                    long total = 0;
                    int lidos;
                    while ((lidos = await origem.ReadAsync(bloco, ct).ConfigureAwait(false)) > 0)
                    {
                        await destino.WriteAsync(bloco.AsMemory(0, lidos), ct).ConfigureAwait(false);
                        total += lidos;
                        progresso?.Report(total);
                    }

                    return; // Download concluído com sucesso
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException && tentativa < 3 && !ct.IsCancellationRequested)
                {
                    ultimoErro = ex;
                    await Task.Delay(TimeSpan.FromSeconds(1.5 * tentativa), ct).ConfigureAwait(false);
                }
            }
        }

        if (ultimoErro != null) throw ultimoErro;
    }

    /// <summary>O GitHub informa o hash do arquivo no campo "digest" ("sha256:...").</summary>
    private static string? Sha256Do(JsonElement asset)
    {
        if (!asset.TryGetProperty("digest", out var d) || d.ValueKind != JsonValueKind.String) return null;
        var texto = d.GetString() ?? "";
        return texto.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? texto[7..].ToLowerInvariant() : null;
    }
}
