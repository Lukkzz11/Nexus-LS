using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NexusLS.Core.Models;
using NexusLS.Movel.Celular;
using NexusLS.Tests.Infra;

namespace NexusLS.Movel.Tests;

/// <summary>"Nexus do PC no celular" (docs/NEXUS_MOBILE.md 24): código do QR, sessões e o porteiro da API.</summary>
public class CelularTests
{
    private sealed class OrigemFixa(PessoaDoCelular? pessoa) : IOrigemDaPessoa
    {
        public PessoaDoCelular? PessoaAtual() => pessoa;
    }

    private static readonly PessoaDoCelular Vendedora = new(7, "Ana", Permissao.Vender);

    // ---- Códigos do QR ----

    [Fact]
    public void Codigo_vale_uma_vez_so()
    {
        var codigos = new CodigosDeEntrada();
        var codigo = codigos.Gerar(Vendedora);

        Assert.Equal(Vendedora, codigos.Usar(codigo));
        Assert.Null(codigos.Usar(codigo));
    }

    [Fact]
    public void Codigo_vence_em_2_minutos()
    {
        var agora = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);
        var codigos = new CodigosDeEntrada(() => agora);
        var codigo = codigos.Gerar(Vendedora);

        agora = agora.AddMinutes(2).AddSeconds(1);

        Assert.Null(codigos.Usar(codigo));
    }

    [Fact]
    public void Codigo_inventado_nao_entra() => Assert.Null(new CodigosDeEntrada().Usar("abc"));

    // ---- Sessões ----

    [Fact]
    public void Sessao_cai_depois_de_15_minutos_sem_contato_e_contato_renova()
    {
        var agora = new DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);
        var sessoes = new SessoesCelular(() => agora);
        var s = sessoes.Abrir(Vendedora, "Android");

        agora = agora.AddMinutes(14);
        Assert.NotNull(sessoes.Conferir(s.Id)); // renova

        agora = agora.AddMinutes(14);
        Assert.NotNull(sessoes.Conferir(s.Id));

        agora = agora.AddMinutes(16);
        Assert.Null(sessoes.Conferir(s.Id));
        Assert.Empty(sessoes.Conectadas());
    }

    [Fact]
    public void Varios_celulares_ao_mesmo_tempo_e_derrubar_so_os_de_uma_pessoa()
    {
        var sessoes = new SessoesCelular();
        var a = sessoes.Abrir(Vendedora, "A");
        var b = sessoes.Abrir(Vendedora, "B");
        var dono = sessoes.Abrir(PessoaDoCelular.Dono(), "C");

        Assert.Equal(3, sessoes.Conectadas().Count);

        sessoes.EncerrarDaPessoa(7);

        Assert.Null(sessoes.Conferir(a.Id));
        Assert.Null(sessoes.Conferir(b.Id));
        Assert.NotNull(sessoes.Conferir(dono.Id));
    }

    // ---- Servidor de verdade ----

    private static async Task<(ServidorEmExecucao Servidor, OpcoesCelular Opcoes)> Iniciar(BancoDeTeste banco, PessoaDoCelular? pessoa)
    {
        var opcoes = new OpcoesCelular(new OrigemFixa(pessoa));
        var servidor = await ServidorMovel.IniciarAsync(banco.Fabrica, "123456", porta: 0, url: "http://127.0.0.1:0", celular: opcoes);
        return (servidor, opcoes);
    }

    private static HttpClient Cliente(ServidorEmExecucao servidor) =>
        new(new HttpClientHandler { CookieContainer = new CookieContainer() })
        {
            BaseAddress = new Uri(servidor.Endereco),
            Timeout = TimeSpan.FromSeconds(15)
        };

    [Fact]
    public async Task Sem_sessao_a_api_responde_401_e_o_pin_nao_vale_mais()
    {
        using var banco = new BancoDeTeste();
        var (servidor, _) = await Iniciar(banco, Vendedora);
        await using var _s = servidor;
        using var cliente = Cliente(servidor);
        cliente.DefaultRequestHeaders.Add("X-Pin", "123456");

        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync("/api/saude")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync("/api/eu")).StatusCode);
    }

    [Fact]
    public async Task Entra_pelo_qr_ve_quem_e_e_desconectar_tira_o_acesso()
    {
        using var banco = new BancoDeTeste();
        var (servidor, opcoes) = await Iniciar(banco, Vendedora);
        await using var _s = servidor;
        using var cliente = Cliente(servidor);

        var codigo = opcoes.Codigos.Gerar(Vendedora);
        var entrar = await cliente.PostAsJsonAsync("/api/entrar", new { codigo });
        Assert.Equal(HttpStatusCode.OK, entrar.StatusCode);

        using (var eu = JsonDocument.Parse(await cliente.GetStringAsync("/api/eu")))
        {
            Assert.Equal("Ana", eu.RootElement.GetProperty("nome").GetString());
            Assert.False(eu.RootElement.GetProperty("pode").GetProperty("clientes").GetBoolean());
        }

        // As rotas que já existiam funcionam com a sessão.
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/api/saude")).StatusCode);

        // Segundo uso do mesmo QR não entra.
        using var outro = Cliente(servidor);
        Assert.Equal(HttpStatusCode.Unauthorized, (await outro.PostAsJsonAsync("/api/entrar", new { codigo })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsync("/api/sair", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync("/api/eu")).StatusCode);
        Assert.Empty(opcoes.Sessoes.Conectadas());
    }

    [Fact]
    public async Task Clientes_sem_permissao_responde_403()
    {
        using var banco = new BancoDeTeste();
        var (servidor, opcoes) = await Iniciar(banco, Vendedora);
        await using var _s = servidor;
        using var cliente = Cliente(servidor);
        await cliente.PostAsJsonAsync("/api/entrar", new { codigo = opcoes.Codigos.Gerar(Vendedora) });

        Assert.Equal(HttpStatusCode.Forbidden, (await cliente.GetAsync("/api/clientes?texto=ana")).StatusCode);
    }

    [Fact]
    public async Task Tela_do_celular_esta_embutida()
    {
        using var banco = new BancoDeTeste();
        var (servidor, _) = await Iniciar(banco, Vendedora);
        await using var _s = servidor;
        using var cliente = Cliente(servidor);

        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/celular.html")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/celular.js")).StatusCode);
    }
}
