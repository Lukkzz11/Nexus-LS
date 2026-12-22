using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Movel.Celular;
using NexusLS.Tests.Infra;
using ZXing;
using ZXing.QrCode;

namespace NexusLS.Movel.Tests;

/// <summary>Relatório do dia pelo QR, fechar o caixa e desligar o computador (sempre com um PC de mentira).</summary>
public class RelatorioCelularTests
{
    private sealed class Origem(PessoaDoCelular pessoa) : IOrigemDaPessoa
    {
        public PessoaDoCelular? PessoaAtual() => pessoa;
    }

    private sealed class PcFalso : IPcDaLoja
    {
        public bool VendaEmAndamento { get; set; }
        public List<DateTime> Impressos { get; } = new();
        public int Depois, Desligou, Cancelou;
        public Task ImprimirRelatorioAsync(DateTime dia) { Impressos.Add(dia); return Task.CompletedTask; }
        public Task DepoisDeFecharCaixaAsync() { Depois++; return Task.CompletedTask; }
        public void Desligar(int segundos) => Desligou++;
        public void CancelarDesligamento() => Cancelou++;
    }

    private static async Task<(ServidorEmExecucao, HttpClient, PcFalso)> Entrar(BancoDeTeste banco, PessoaDoCelular pessoa)
    {
        var pc = new PcFalso();
        var opcoes = new OpcoesCelular(new Origem(pessoa)) { Pc = pc };
        var servidor = await ServidorMovel.IniciarAsync(banco.Fabrica, "123456", porta: 0, url: "http://127.0.0.1:0", celular: opcoes);
        var http = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer() })
        {
            BaseAddress = new Uri(servidor.Endereco),
            Timeout = TimeSpan.FromSeconds(20)
        };
        (await http.PostAsJsonAsync("/api/entrar", new { codigo = opcoes.Codigos.Gerar(pessoa) })).EnsureSuccessStatusCode();
        return (servidor, http, pc);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r)
    {
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    private static void Vender(BancoDeTeste banco, long total, FormaPagamento forma, bool cancelada = false)
    {
        using var db = banco.CriarContexto();
        var venda = new Venda { DataHora = DateTime.Now, FormaPagamento = forma, SubtotalCentavos = total, TotalCentavos = total, Operador = "Maria", Cancelada = cancelada };
        venda.Itens.Add(new ItemVenda { ProdutoId = 1, NomeProduto = "CAMISA", Quantidade = 2, PrecoUnitarioCentavos = total / 2, TotalCentavos = total });
        db.Vendas.Add(venda);
        db.SaveChanges();
    }

    private static byte[] FotoDoQr(string texto, int lado)
    {
        var m = new QRCodeWriter().encode(texto, BarcodeFormat.QR_CODE, lado, lado);
        var pontos = new byte[lado * lado];
        for (var y = 0; y < lado; y++)
            for (var x = 0; x < lado; x++)
                pontos[y * lado + x] = m[x, y] ? (byte)0 : (byte)255;
        return pontos;
    }

    [Fact]
    public async Task Foto_do_qr_vira_o_dia_e_o_relatorio_traz_os_totais()
    {
        using var banco = new BancoDeTeste();
        Vender(banco, 10000, FormaPagamento.Pix);
        Vender(banco, 5000, FormaPagamento.Dinheiro);
        Vender(banco, 9999, FormaPagamento.Dinheiro, cancelada: true);
        var (servidor, http, pc) = await Entrar(banco, PessoaDoCelular.Dono());
        await using var _s = servidor;

        var foto = new ByteArrayContent(FotoDoQr(RelatorioDiaQr.Codigo(DateTime.Today), 300));
        var lido = await Json(await http.PostAsync("/api/relatorio/ler?largura=300&altura=300", foto));
        var dia = lido.GetProperty("data").GetString();
        Assert.Equal(DateTime.Today.ToString("yyyy-MM-dd"), dia);

        var r = await Json(await http.GetAsync("/api/relatorio/dia?data=" + dia));
        Assert.Equal(15000, r.GetProperty("totalCentavos").GetInt64());
        Assert.Equal(2, r.GetProperty("vendas").GetInt32());
        Assert.Equal(1, r.GetProperty("canceladas").GetInt32());
        Assert.Equal(2, r.GetProperty("porForma").GetArrayLength());
        Assert.Equal(3, r.GetProperty("lista").GetArrayLength());
        Assert.DoesNotContain("custo", r.GetRawText(), StringComparison.OrdinalIgnoreCase);

        (await http.PostAsJsonAsync("/api/relatorio/imprimir", new { data = dia })).EnsureSuccessStatusCode();
        Assert.Single(pc.Impressos);
    }

    [Fact]
    public async Task Qr_de_outra_coisa_foto_sem_qr_e_foto_cortada_sao_recusados()
    {
        using var banco = new BancoDeTeste();
        var (servidor, http, _) = await Entrar(banco, PessoaDoCelular.Dono());
        await using var _s = servidor;

        var outro = await http.PostAsync("/api/relatorio/ler?largura=300&altura=300", new ByteArrayContent(FotoDoQr("https://exemplo", 300)));
        Assert.Equal(HttpStatusCode.BadRequest, outro.StatusCode);
        var branca = new byte[300 * 300];
        Array.Fill(branca, (byte)255);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsync("/api/relatorio/ler?largura=300&altura=300", new ByteArrayContent(branca))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsync("/api/relatorio/ler?largura=300&altura=300", new ByteArrayContent(new byte[10]))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsync("/api/relatorio/ler?largura=99999&altura=99999", new ByteArrayContent(new byte[10]))).StatusCode);
    }

    [Fact]
    public async Task Fecha_o_caixa_pelo_celular_e_nao_fecha_duas_vezes()
    {
        using var banco = new BancoDeTeste();
        await new CaixaService(banco.Fabrica).AbrirAsync(1000);
        Vender(banco, 5000, FormaPagamento.Dinheiro);
        var (servidor, http, pc) = await Entrar(banco, PessoaDoCelular.Dono());
        await using var _s = servidor;

        Assert.Equal(6000, (await Json(await http.GetAsync("/api/caixa"))).GetProperty("dinheiroCentavos").GetInt64());

        pc.VendaEmAndamento = true;
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/caixa/fechar", new { imprimir = false })).StatusCode);
        pc.VendaEmAndamento = false;

        // Diferença sem observação não fecha.
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/caixa/fechar", new { dinheiroCentavos = 1 })).StatusCode);

        var fechado = await Json(await http.PostAsJsonAsync("/api/caixa/fechar", new { imprimir = true }));
        Assert.Equal(0, fechado.GetProperty("diferencaCentavos").GetInt64());
        Assert.Equal(1, pc.Depois);
        Assert.Single(pc.Impressos);
        Assert.False((await Json(await http.GetAsync("/api/caixa"))).GetProperty("aberto").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/caixa/fechar", new { imprimir = false })).StatusCode);
    }

    [Fact]
    public async Task Desligar_avisa_antes_e_so_desliga_com_confirmacao()
    {
        using var banco = new BancoDeTeste();
        await new CaixaService(banco.Fabrica).AbrirAsync(0);
        var (servidor, http, pc) = await Entrar(banco, PessoaDoCelular.Dono());
        await using var _s = servidor;

        var aviso = await http.PostAsJsonAsync("/api/pc/desligar", new { mesmoAssim = false });
        Assert.Equal(HttpStatusCode.Conflict, aviso.StatusCode);
        Assert.Equal(0, pc.Desligou);

        (await http.PostAsJsonAsync("/api/pc/desligar", new { mesmoAssim = true })).EnsureSuccessStatusCode();
        Assert.Equal(1, pc.Desligou);
        (await http.PostAsJsonAsync("/api/pc/cancelar-desligamento", new { })).EnsureSuccessStatusCode();
        Assert.Equal(1, pc.Cancelou);
    }

    [Fact]
    public async Task Vendedor_nao_ve_relatorio_nao_fecha_caixa_e_nao_desliga()
    {
        using var banco = new BancoDeTeste();
        var (servidor, http, pc) = await Entrar(banco, new PessoaDoCelular(7, "Vendedor", Permissao.Vender));
        await using var _s = servidor;

        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/relatorio/dia?data=2026-01-01")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/caixa")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/api/caixa/fechar", new { imprimir = false })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/api/pc/desligar", new { mesmoAssim = true })).StatusCode);
        Assert.Equal(0, pc.Desligou);
    }
}
