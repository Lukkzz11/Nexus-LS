using System.Net;
using System.Security.Cryptography;
using System.Text;
using NexusLS.Core.Atualizacao;

namespace NexusLS.Tests;

public sealed class AtualizadorTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "nexus-atualizador-" + Guid.NewGuid().ToString("N"));

    public AtualizadorTests() => Directory.CreateDirectory(_pasta);

    public void Dispose()
    {
        try { Directory.Delete(_pasta, true); } catch (IOException) { }
    }

    // ---------- versões ----------

    [Theory]
    [InlineData("1.2.3", 1, 2, 3)]
    [InlineData("v1.2.3", 1, 2, 3)]
    [InlineData("V2.0", 2, 0, 0)]
    [InlineData("3", 3, 0, 0)]
    [InlineData("1.4.2+abc123", 1, 4, 2)]
    [InlineData("1.4.2-beta", 1, 4, 2)]
    [InlineData("1.4.2.0", 1, 4, 2)]
    public void Le_varios_formatos_de_versao(string texto, int maior, int menor, int correcao)
    {
        Assert.True(VersaoPrograma.TryParse(texto, out var v));
        Assert.Equal(new VersaoPrograma(maior, menor, correcao), v);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("versão nova")]
    public void Texto_que_nao_e_versao_e_recusado(string texto)
    {
        Assert.False(VersaoPrograma.TryParse(texto, out _));
        Assert.Throws<FormatException>(() => VersaoPrograma.Parse(texto));
    }

    [Fact]
    public void Compara_por_numero_e_nao_por_texto()
    {
        Assert.True(VersaoPrograma.Parse("1.10.0") > VersaoPrograma.Parse("1.9.9"));
        Assert.True(VersaoPrograma.Parse("2.0.0") > VersaoPrograma.Parse("1.99.99"));
        Assert.True(VersaoPrograma.Parse("1.0.1") > VersaoPrograma.Parse("1.0.0"));
        Assert.Equal(VersaoPrograma.Parse("v1.2"), VersaoPrograma.Parse("1.2.0"));
        Assert.Equal("1.2.0", VersaoPrograma.Parse("v1.2").ToString());
    }

    // ---------- fonte do GitHub (respostas simuladas) ----------

    private sealed class ManipuladorFalso : HttpMessageHandler
    {
        public Dictionary<string, (HttpStatusCode Codigo, byte[] Corpo)> Respostas { get; } = new();
        public List<string> Pedidos { get; } = new();
        /// <summary>Atraso da resposta, para simular a rede e chamadas que chegam juntas.</summary>
        public TimeSpan Atraso { get; set; }

        public void Json(string url, string json, HttpStatusCode codigo = HttpStatusCode.OK) => Respostas[url] = (codigo, Encoding.UTF8.GetBytes(json));
        public void Bytes(string url, byte[] bytes) => Respostas[url] = (HttpStatusCode.OK, bytes);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            Pedidos.Add(url);
            if (!Respostas.TryGetValue(url, out var r)) throw new HttpRequestException("sem rota: " + url);
            var resposta = new HttpResponseMessage(r.Codigo) { Content = new ByteArrayContent(r.Corpo) };
            return Atraso > TimeSpan.Zero
                ? Task.Delay(Atraso, cancellationToken).ContinueWith(_ => resposta, cancellationToken)
                : Task.FromResult(resposta);
        }
    }

    private const string Api = "https://api.github.com/repos/Loja/Nexus-Releases/releases/latest";
    private const string UrlExe = "https://github.com/Loja/Nexus-Releases/releases/download/v1.3.0/NexusLS.exe";
    private const string UrlHash = "https://github.com/Loja/Nexus-Releases/releases/download/v1.3.0/NexusLS.exe.sha256";

    private static string Release(string tag, string assets, bool draft = false, bool previa = false) =>
        $$"""{ "tag_name": "{{tag}}", "draft": {{draft.ToString().ToLower()}}, "prerelease": {{previa.ToString().ToLower()}}, "body": "- Contas e saldos\n- Atualizador", "published_at": "2026-10-20T17:00:00Z", "assets": [ {{assets}} ] }""";

    private static string AssetExe(string url = UrlExe, long tamanho = 1234, string? digest = null) =>
        $$"""{ "name": "NexusLS.exe", "size": {{tamanho}}, "browser_download_url": "{{url}}"{{(digest is null ? "" : $", \"digest\": \"{digest}\"")}} }""";

    private const string AssetHash = $$"""{ "name": "NexusLS.exe.sha256", "size": 70, "browser_download_url": "{{UrlHash}}" }""";

    private static FonteGitHub Fonte(ManipuladorFalso falso) => new(new HttpClient(falso), "Loja/Nexus-Releases");

    [Fact]
    public async Task Fonte_le_versao_notas_tamanho_e_o_hash_do_proprio_github()
    {
        var falso = new ManipuladorFalso();
        falso.Json(Api, Release("v1.3.0", AssetExe(tamanho: 5000, digest: "sha256:ABCDEF0123")));

        var info = await Fonte(falso).UltimaAsync();

        Assert.NotNull(info);
        Assert.Equal(new VersaoPrograma(1, 3, 0), info!.Versao);
        Assert.Equal(5000, info.Tamanho);
        Assert.Equal("abcdef0123", info.Sha256);
        Assert.Contains("Atualizador", info.Notas);
        Assert.Single(falso.Pedidos); // não precisou baixar o arquivo de hash
    }

    [Fact]
    public async Task Fonte_baixa_o_arquivo_de_hash_quando_o_github_nao_informa()
    {
        var falso = new ManipuladorFalso();
        falso.Json(Api, Release("v1.3.0", AssetExe() + "," + AssetHash));
        falso.Bytes(UrlHash, Encoding.UTF8.GetBytes("ABCDEF0123  NexusLS.exe\n"));

        var info = await Fonte(falso).UltimaAsync();

        Assert.Equal("abcdef0123", info!.Sha256);
    }

    [Fact]
    public async Task Fonte_sem_nenhuma_versao_publicada_devolve_nulo()
    {
        var falso = new ManipuladorFalso();
        falso.Json(Api, "{}", HttpStatusCode.NotFound);

        Assert.Null(await Fonte(falso).UltimaAsync());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Rascunho_e_versao_de_teste_nao_sao_oferecidos(bool rascunho, bool previa)
    {
        var falso = new ManipuladorFalso();
        falso.Json(Api, Release("v9.0.0", AssetExe(digest: "sha256:aa"), rascunho, previa));

        Assert.Null(await Fonte(falso).UltimaAsync());
    }

    [Fact]
    public async Task Release_sem_o_arquivo_do_programa_ou_com_tag_estranha_e_ignorado()
    {
        var falso = new ManipuladorFalso();
        falso.Json(Api, Release("v1.3.0", "{ \"name\": \"outro.zip\", \"size\": 1, \"browser_download_url\": \"" + UrlExe + "\" }"));
        Assert.Null(await Fonte(falso).UltimaAsync());

        falso.Json(Api, Release("lancamento-de-natal", AssetExe(digest: "sha256:aa")));
        Assert.Null(await Fonte(falso).UltimaAsync());
    }

    [Theory]
    [InlineData("http://github.com/Loja/Nexus-Releases/releases/download/v1.3.0/NexusLS.exe")]   // sem HTTPS
    [InlineData("https://site-malicioso.example/NexusLS.exe")]                                      // fora do GitHub
    [InlineData("https://github.com.site-malicioso.example/NexusLS.exe")]                           // domínio que só parece
    public async Task Endereco_fora_do_github_ou_sem_https_e_recusado(string url)
    {
        var falso = new ManipuladorFalso();
        falso.Json(Api, Release("v1.3.0", AssetExe(url, digest: "sha256:aa")));

        await Assert.ThrowsAsync<InvalidDataException>(() => Fonte(falso).UltimaAsync());
    }

    [Fact]
    public void Enderecos_do_github_aceitos()
    {
        Assert.True(FonteGitHub.EnderecoDoGitHub(new Uri("https://github.com/a/b/releases/download/v1/x.exe")));
        Assert.True(FonteGitHub.EnderecoDoGitHub(new Uri("https://objects.githubusercontent.com/abc")));
        Assert.True(FonteGitHub.EnderecoDoGitHub(new Uri("https://release-assets.githubusercontent.com/abc")));
        Assert.False(FonteGitHub.EnderecoDoGitHub(new Uri("https://evilgithub.com/x")));
    }

    [Fact]
    public async Task Fonte_reaproveita_cache_do_mesmo_httpclient_sem_repetir_chamada_na_api()
    {
        var falso = new ManipuladorFalso();
        falso.Json(Api, Release("v1.3.0",
            AssetExe(tamanho: 5000, digest: "sha256:aa") + "," +
            """{ "name": "NexusLojaOnline.exe", "size": 4000, "digest": "sha256:bb", "browser_download_url": "https://github.com/Loja/Nexus-Releases/releases/download/v1.3.0/NexusLojaOnline.exe" }"""));
        using var http = new HttpClient(falso);

        var nexus = await new FonteGitHub(http, "Loja/Nexus-Releases", "NexusLS.exe", "NexusLS.exe.sha256").UltimaAsync();
        var catalogo = await new FonteGitHub(http, "Loja/Nexus-Releases", "NexusLojaOnline.exe", "NexusLojaOnline.exe.sha256").UltimaAsync();

        Assert.NotNull(nexus);
        Assert.NotNull(catalogo);
        Assert.Single(falso.Pedidos); // compartilhou o cache da mesma chamada releases/latest
    }

    [Fact]
    public async Task Fonte_consultas_simultaneas_esperam_a_mesma_chamada_na_api()
    {
        var falso = new ManipuladorFalso { Atraso = TimeSpan.FromMilliseconds(150) };
        falso.Json(Api, Release("v1.3.0", AssetExe(tamanho: 5000, digest: "sha256:aa")));
        using var http = new HttpClient(falso);

        // Ao abrir, o Hub dispara várias verificações juntas, antes de qualquer resposta chegar.
        var consultas = Enumerable.Range(0, 6)
            .Select(_ => new FonteGitHub(http, "Loja/Nexus-Releases").UltimaAsync())
            .ToList();
        var resultados = await Task.WhenAll(consultas);

        Assert.All(resultados, Assert.NotNull);
        Assert.Single(falso.Pedidos);
    }

    [Fact]
    public async Task Baixar_cai_para_url_web_quando_api_github_retorna_403()
    {
        var falso = new ManipuladorFalso();
        var urlApi = "https://api.github.com/repos/Loja/Nexus-Releases/releases/assets/99";
        var urlWeb = "https://github.com/Loja/Nexus-Releases/releases/download/v1.3.0/NexusLojaOnline.exe";
        falso.Json(urlApi, """{"message":"API rate limit exceeded"}""", HttpStatusCode.Forbidden);
        var bytesEsperados = Encoding.UTF8.GetBytes("MZ-CONTEUDO-CATALOGO");
        falso.Bytes(urlWeb, bytesEsperados);

        var fonte = new FonteGitHub(new HttpClient(falso), "Loja/Nexus-Releases", "NexusLojaOnline.exe", "NexusLojaOnline.exe.sha256");
        var info = new InfoVersao(new VersaoPrograma(1, 3, 0), "", new Uri(urlApi), bytesEsperados.Length, "aa", null);
        using var destino = new MemoryStream();

        await fonte.BaixarAsync(info, destino, progresso: null);

        Assert.Equal(bytesEsperados, destino.ToArray());
    }

    private sealed class ManipuladorComRedirecionamento : HttpMessageHandler
    {
        public List<string> Pedidos { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            Pedidos.Add(url);
            if (url == Api) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("{}") });
            if (url == "https://github.com/Loja/Nexus-Releases/releases/latest")
            {
                var r = new HttpResponseMessage(HttpStatusCode.Found);
                r.Headers.Location = new Uri("https://github.com/Loja/Nexus-Releases/releases/tag/v1.3.0");
                return Task.FromResult(r);
            }
            if (url == UrlHash) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(new string('a', 64) + " NexusLS.exe") });
            throw new HttpRequestException("sem rota: " + url);
        }
    }

    [Fact]
    public async Task Fonte_usa_a_pagina_web_quando_a_api_do_github_esta_no_limite()
    {
        var info = await new FonteGitHub(new HttpClient(new ManipuladorComRedirecionamento()), "Loja/Nexus-Releases").UltimaAsync();

        Assert.NotNull(info);
        Assert.Equal(new VersaoPrograma(1, 3, 0), info!.Versao);
        Assert.Equal(new Uri(UrlExe), info.UrlExe);
        Assert.Equal(new string('a', 64), info.Sha256);
    }

    // ---------- verificar ----------

    private sealed class FonteFalsa : IFonteAtualizacao
    {
        public InfoVersao? Ultima { get; set; }
        public Exception? Erro { get; set; }
        public byte[] Conteudo { get; set; } = Array.Empty<byte>();

        public Task<InfoVersao?> UltimaAsync(CancellationToken ct = default) =>
            Erro is not null ? throw Erro : Task.FromResult(Ultima);

        public async Task BaixarAsync(InfoVersao versao, Stream destino, IProgress<long>? progresso, CancellationToken ct = default)
        {
            // entrega em 4 pedaços, como uma conexão de verdade
            var passo = Math.Max(1, Conteudo.Length / 4);
            long total = 0;
            for (var i = 0; i < Conteudo.Length; i += passo)
            {
                var n = Math.Min(passo, Conteudo.Length - i);
                await destino.WriteAsync(Conteudo.AsMemory(i, n), ct);
                total += n;
                progresso?.Report(total);
            }
        }
    }

    private static byte[] Programa(int tamanho = 4096, byte semente = 7)
    {
        var bytes = new byte[tamanho];
        for (var i = 0; i < bytes.Length; i++) bytes[i] = (byte)(i * semente);
        bytes[0] = (byte)'M';
        bytes[1] = (byte)'Z';
        return bytes;
    }

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static InfoVersao Info(string versao, byte[] conteudo, string? sha = "auto", long? tamanho = null) =>
        new(VersaoPrograma.Parse(versao), "notas", new Uri(UrlExe), tamanho ?? conteudo.Length, sha == "auto" ? Sha(conteudo) : sha, null);

    private AtualizadorService Servico(FonteFalsa fonte, string atual = "1.0.0") =>
        new(fonte, Path.Combine(_pasta, "baixados"), VersaoPrograma.Parse(atual));

    [Fact]
    public async Task Versao_maior_e_oferecida_e_igual_ou_menor_nao()
    {
        var c = Programa();
        var fonte = new FonteFalsa { Ultima = Info("1.3.0", c) };

        var nova = await Servico(fonte, "1.2.9").VerificarAsync();
        Assert.Equal(EstadoVerificacao.Disponivel, nova.Estado);
        Assert.Equal(new VersaoPrograma(1, 3, 0), nova.Nova!.Versao);

        Assert.Equal(EstadoVerificacao.SemNovidade, (await Servico(fonte, "1.3.0").VerificarAsync()).Estado);
        Assert.Equal(EstadoVerificacao.SemNovidade, (await Servico(fonte, "2.0.0").VerificarAsync()).Estado);
        fonte.Ultima = null;
        Assert.Equal(EstadoVerificacao.SemNovidade, (await Servico(fonte).VerificarAsync()).Estado);
    }

    [Fact]
    public async Task Arquivo_com_mesmo_hash_do_github_e_considerado_atualizado()
    {
        var conteudo = Programa();
        var arquivoLocal = Path.Combine(_pasta, "NexusLS.exe");
        await File.WriteAllBytesAsync(arquivoLocal, conteudo);

        // Git está na versão 1.4.0 e release tem o mesmo hash do arquivo local
        var fonte = new FonteFalsa { Ultima = Info("1.4.0", conteudo) };

        // Mesmo com a versão base configurada como 1.2.0, como o hash do arquivo bate com o Git,
        // o sistema reconhece como SemNovidade (já sincronizado)
        var servico = Servico(fonte, "1.2.0");
        var resultado = await servico.VerificarAsync(arquivoLocal);

        Assert.Equal(EstadoVerificacao.SemNovidade, resultado.Estado);
        Assert.Equal(new VersaoPrograma(1, 4, 0), resultado.Atual);
        Assert.Null(resultado.Nova);
        Assert.Contains("sincronizada", resultado.Mensagem, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Sem_internet_nao_estoura_erro_so_avisa()
    {
        var fonte = new FonteFalsa { Erro = new HttpRequestException("sem rede") };

        var r = await Servico(fonte).VerificarAsync();

        Assert.Equal(EstadoVerificacao.SemConexao, r.Estado);
        Assert.Null(r.Nova);
        Assert.Contains("Não foi possível consultar", r.Mensagem);
    }

    // ---------- baixar ----------

    [Fact]
    public async Task Baixa_confere_e_devolve_o_arquivo_com_progresso_ate_100_por_cento()
    {
        var c = Programa(8000);
        var servico = Servico(new FonteFalsa { Conteudo = c });
        var passos = new List<double>();

        var caminho = await servico.BaixarAsync(Info("1.3.0", c), new Progress<double>(passos.Add));

        Assert.True(File.Exists(caminho));
        Assert.Equal(c, await File.ReadAllBytesAsync(caminho));
        Assert.False(File.Exists(caminho + ".parte"));
        await Task.Delay(50); // o Progress<T> entrega na fila da tela
        Assert.Equal(1.0, passos.Max());
    }

    [Fact]
    public async Task Arquivo_alterado_e_descartado_e_nada_fica_na_pasta()
    {
        var verdadeiro = Programa(8000, 7);
        var adulterado = Programa(8000, 9); // mesmo tamanho, conteúdo diferente
        var fonte = new FonteFalsa { Conteudo = adulterado };
        var servico = Servico(fonte);

        var erro = await Assert.ThrowsAsync<RegraDeAtualizacaoException>(() => servico.BaixarAsync(Info("1.3.0", verdadeiro)));

        Assert.Contains("não confere", erro.Message);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_pasta, "baixados")));
    }

    [Fact]
    public async Task Arquivo_incompleto_e_descartado()
    {
        var c = Programa(8000);
        var fonte = new FonteFalsa { Conteudo = c[..6000] };

        var erro = await Assert.ThrowsAsync<RegraDeAtualizacaoException>(() => Servico(fonte).BaixarAsync(Info("1.3.0", c)));

        Assert.Contains("incompleto", erro.Message);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_pasta, "baixados")));
    }

    [Fact]
    public async Task Versao_sem_hash_nao_e_instalada()
    {
        var c = Programa();
        var erro = await Assert.ThrowsAsync<RegraDeAtualizacaoException>(() =>
            Servico(new FonteFalsa { Conteudo = c }).BaixarAsync(Info("1.3.0", c, sha: null)));

        Assert.Contains("SHA-256", erro.Message);
    }

    [Fact]
    public async Task Arquivo_que_nao_e_um_programa_e_descartado_mesmo_com_hash_certo()
    {
        var lixo = Encoding.UTF8.GetBytes(new string('x', 4096)); // não começa com MZ
        var erro = await Assert.ThrowsAsync<RegraDeAtualizacaoException>(() =>
            Servico(new FonteFalsa { Conteudo = lixo }).BaixarAsync(Info("1.3.0", lixo)));

        Assert.Contains("não é um programa", erro.Message);
    }

    [Fact]
    public async Task Cancelar_o_download_apaga_o_pedaco()
    {
        var c = Programa(8000);
        using var cancelar = new CancellationTokenSource();
        cancelar.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Servico(new FonteFalsa { Conteudo = c }).BaixarAsync(Info("1.3.0", c), null, cancelar.Token));

        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_pasta, "baixados")));
    }

    // ---------- trocar o executável ----------

    [Fact]
    public void Troca_deixa_o_antigo_ao_lado_e_o_novo_no_lugar_e_depois_limpa()
    {
        var exe = Path.Combine(_pasta, "NexusLS.exe");
        var novo = Path.Combine(_pasta, "novo.exe");
        File.WriteAllBytes(exe, Programa(2000, 3));
        File.WriteAllBytes(novo, Programa(3000, 5));

        AtualizadorService.TrocarExecutavel(exe, novo);

        Assert.Equal(3000, new FileInfo(exe).Length);                                  // o novo ocupa o nome do programa
        Assert.Equal(2000, new FileInfo(exe + AtualizadorService.SufixoDoAntigo).Length); // o antigo sobrou ao lado
        Assert.False(File.Exists(novo));

        AtualizadorService.LimparRestos(exe);
        Assert.False(File.Exists(exe + AtualizadorService.SufixoDoAntigo));
        Assert.True(File.Exists(exe));
    }

    [Fact]
    public void Troca_sem_o_arquivo_novo_nao_mexe_em_nada()
    {
        var exe = Path.Combine(_pasta, "NexusLS.exe");
        File.WriteAllBytes(exe, Programa(2000));

        Assert.Throws<RegraDeAtualizacaoException>(() => AtualizadorService.TrocarExecutavel(exe, Path.Combine(_pasta, "nao-existe.exe")));

        Assert.Equal(2000, new FileInfo(exe).Length);
        Assert.False(File.Exists(exe + AtualizadorService.SufixoDoAntigo));
    }

    [Fact]
    public void Troca_substitui_um_antigo_que_sobrou_de_uma_atualizacao_anterior()
    {
        var exe = Path.Combine(_pasta, "NexusLS.exe");
        var novo = Path.Combine(_pasta, "novo.exe");
        File.WriteAllBytes(exe, Programa(2000));
        File.WriteAllBytes(exe + AtualizadorService.SufixoDoAntigo, Programa(500));
        File.WriteAllBytes(novo, Programa(3000));

        AtualizadorService.TrocarExecutavel(exe, novo);

        Assert.Equal(2000, new FileInfo(exe + AtualizadorService.SufixoDoAntigo).Length);
        Assert.Equal(3000, new FileInfo(exe).Length);
    }

    [Fact]
    public void Troca_descarta_a_copia_pela_metade_de_uma_troca_interrompida()
    {
        // Se o programa foi fechado no meio da cópia, sobra um "NexusLS.exe.novo". Ele não pode ser usado:
        // a próxima troca joga a sobra fora e põe o arquivo novo de verdade no lugar.
        var exe = Path.Combine(_pasta, "NexusLS.exe");
        var novo = Path.Combine(_pasta, "novo.exe");
        File.WriteAllBytes(exe, Programa(2000));
        File.WriteAllBytes(exe + ".novo", Programa(1200)); // cópia interrompida
        File.WriteAllBytes(novo, Programa(3000));

        AtualizadorService.TrocarExecutavel(exe, novo);

        Assert.Equal(3000, new FileInfo(exe).Length);
        Assert.False(File.Exists(exe + ".novo"));
    }

    [Fact]
    public void LimparRestos_apaga_a_sobra_da_copia_pela_metade()
    {
        var exe = Path.Combine(_pasta, "NexusLS.exe");
        File.WriteAllBytes(exe, Programa(2000));
        File.WriteAllBytes(exe + ".novo", Programa(1200));

        AtualizadorService.LimparRestos(exe);

        Assert.False(File.Exists(exe + ".novo"));
        Assert.True(File.Exists(exe));
    }

    [Fact]
    public void Limpeza_apaga_instaladores_antigos_de_todos_os_programas_e_poupa_o_que_acabou_de_baixar()
    {
        var downloads = Path.Combine(_pasta, "downloads");
        Directory.CreateDirectory(downloads);
        string Criar(string nome, int horas)
        {
            var caminho = Path.Combine(downloads, nome);
            File.WriteAllBytes(caminho, Programa(1200));
            File.SetLastWriteTimeUtc(caminho, DateTime.UtcNow.AddHours(-horas));
            return caminho;
        }
        var velhos = new[] { Criar("atualizador-1.2.1.exe", 3), Criar("atualizador-1.2.2.exe.parte", 3),
            Criar("NexusBarTender-1.2.3.exe", 3), Criar("NexusLojaOnline-1.2.4.exe", 3) };
        var baixando = Criar("atualizador-1.2.9.exe.parte", 0);
        var outro = Criar("anotacoes.txt", 3);

        AtualizadorService.LimparDownloadsAntigos(downloads);

        Assert.All(velhos, f => Assert.False(File.Exists(f), f));
        Assert.True(File.Exists(baixando));
        Assert.True(File.Exists(outro));
    }
}
