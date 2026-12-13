using System.Net;
using System.Text;
using System.Text.Json;
using NexusLS.Core.Atualizacao;

namespace NexusLS.Tests;

/// <summary>A resposta do GitHub fica guardada em disco: o ETag evita gastar o limite por hora e a cópia segura quando ele estoura.</summary>
public sealed class CacheEmDiscoDasVersoesTests : IDisposable
{
    private const string Api = "https://api.github.com/repos/Loja/Nexus-Releases/releases/latest";
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "cache-rel-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { if (Directory.Exists(_pasta)) Directory.Delete(_pasta, true); }

    private static string Release(string tag) => $$"""
        { "tag_name": "{{tag}}", "draft": false, "prerelease": false, "body": "notas",
          "assets": [ { "name": "NexusLS.exe", "size": 5000, "digest": "sha256:aa", "browser_download_url": "https://github.com/Loja/Nexus-Releases/releases/download/{{tag}}/NexusLS.exe" } ] }
        """;

    private sealed class Manipulador : HttpMessageHandler
    {
        public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.OK);
        public List<HttpRequestMessage> Pedidos { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Pedidos.Add(request);
            if (request.RequestUri!.Host == "github.com") throw new HttpRequestException("sem plano B");
            return Task.FromResult(Responder(request));
        }
    }

    private FonteGitHub Fonte(Manipulador m) => new(new HttpClient(m), "Loja/Nexus-Releases") { PastaDoCache = _pasta };   // HttpClient novo: sem o cache de 60 s da memória

    [Fact]
    public async Task Segunda_consulta_pergunta_ao_github_se_mudou_e_usa_a_copia_quando_responde_304()
    {
        var primeiro = new Manipulador
        {
            Responder = _ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(Release("v1.3.0"), Encoding.UTF8, "application/json"),
                Headers = { ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"abc123\"") }
            }
        };
        Assert.Equal("1.3.0", (await Fonte(primeiro).UltimaAsync())!.Versao.ToString());

        var segundo = new Manipulador { Responder = _ => new HttpResponseMessage(HttpStatusCode.NotModified) };
        var info = await Fonte(segundo).UltimaAsync();

        Assert.Equal("1.3.0", info!.Versao.ToString());
        Assert.Equal("\"abc123\"", segundo.Pedidos.Single().Headers.IfNoneMatch.Single().Tag);
    }

    [Fact]
    public async Task Com_o_limite_estourado_usa_a_copia_guardada()
    {
        var bom = new Manipulador { Responder = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Release("v1.3.0")) } };
        await Fonte(bom).UltimaAsync();

        var limitado = new Manipulador { Responder = _ => new HttpResponseMessage(HttpStatusCode.Forbidden) };
        var info = await Fonte(limitado).UltimaAsync();

        Assert.Equal("1.3.0", info!.Versao.ToString());
    }

    [Fact]
    public async Task Copia_com_mais_de_um_dia_nao_vale_e_o_limite_continua_dando_erro()
    {
        Directory.CreateDirectory(_pasta);
        var velha = new { ETag = (string?)null, SalvaEm = DateTimeOffset.UtcNow.AddDays(-2), Json = Release("v1.3.0") };
        File.WriteAllText(Path.Combine(_pasta, "release-Loja_Nexus-Releases.json"), JsonSerializer.Serialize(velha));

        var limitado = new Manipulador { Responder = _ => new HttpResponseMessage(HttpStatusCode.Forbidden) };

        await Assert.ThrowsAsync<RegraDeAtualizacaoException>(() => Fonte(limitado).UltimaAsync());
    }

    [Fact]
    public async Task Sem_pasta_de_cache_nada_e_gravado_em_disco_e_o_comportamento_e_o_de_antes()
    {
        var m = new Manipulador { Responder = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Release("v1.3.0")) } };
        await new FonteGitHub(new HttpClient(m), "Loja/Nexus-Releases").UltimaAsync();

        Assert.Empty(m.Pedidos.Single().Headers.IfNoneMatch);
        Assert.False(Directory.Exists(_pasta));
    }
}
