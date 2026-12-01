using System.Net;
using System.Text.Json;
using NexusLS.Core.Models;
using NexusLS.Tests.Infra;

namespace NexusLS.Movel.Tests;

/// <summary>Aba Painel do dono no celular: vendas do dia, caixa, contas a pagar, crediário e estoque baixo.</summary>
public class PainelDonoMovelTests
{
    private const string Pin = "123456";

    private static Task<ServidorEmExecucao> Iniciar(BancoDeTeste banco) =>
        ServidorMovel.IniciarAsync(banco.Fabrica, Pin, porta: 0, url: "http://127.0.0.1:0");

    private static HttpClient CriarCliente(ServidorEmExecucao servidor, string? pin = Pin)
    {
        var cliente = new HttpClient { BaseAddress = new Uri(servidor.Endereco), Timeout = TimeSpan.FromSeconds(15) };
        if (pin is not null) cliente.DefaultRequestHeaders.Add("X-Pin", pin);
        return cliente;
    }

    private static void SemearCenario(BancoDeTeste banco)
    {
        var camisa = DadosDeTeste.SemearProduto(banco, "CAMISA GOLA CARECA", "1019", 5000, 0, null, ("P", 1, 5), ("M", 2, 5));
        var bermuda = DadosDeTeste.SemearProduto(banco, "BERMUDA CARGO", "1402", 7000, 0, null, ("M", 1, 5));
        var agora = DateTime.Now;

        using var db = banco.CriarContexto();

        // Ajusta estoque mínimo/atual para testar estoque baixo (camisa: 3 < 10; bermuda: 5 >= 2).
        var pCamisa = db.Produtos.Find(camisa)!;
        pCamisa.EstoqueAtual = 3;
        pCamisa.EstoqueMinimo = 10;
        var pBermuda = db.Produtos.Find(bermuda)!;
        pBermuda.EstoqueAtual = 5;
        pBermuda.EstoqueMinimo = 2;

        // Turno de caixa aberto.
        db.TurnosCaixa.Add(new TurnoCaixa
        {
            DataAbertura = agora.AddHours(-2),
            Operador = "Operador Secreto"
        });

        // Cliente para venda a prazo e venda hoje.
        var cliente = new Cliente { Nome = "CLIENTE SECRETO PAINEL" };
        db.Clientes.Add(cliente);
        db.SaveChanges();

        // Venda hoje (Pix, 2 peças, R$ 100,00).
        var vendaHoje = new Venda
        {
            DataHora = agora,
            FormaPagamento = FormaPagamento.Pix,
            SubtotalCentavos = 10000,
            TotalCentavos = 10000,
            Cancelada = false,
            Operador = "Vendedora Secreta",
            ClienteId = cliente.Id
        };
        vendaHoje.Itens.Add(new ItemVenda
        {
            ProdutoId = camisa,
            NomeProduto = "CAMISA GOLA CARECA",
            Tamanho = "M",
            Quantidade = 2,
            PrecoUnitarioCentavos = 5000,
            CustoUnitarioCentavos = 2000,
            TotalCentavos = 10000
        });
        db.Vendas.Add(vendaHoje);

        // Venda cancelada hoje (fica fora dos totais, conta apenas em canceladas).
        var vendaCancelada = new Venda
        {
            DataHora = agora,
            FormaPagamento = FormaPagamento.Dinheiro,
            SubtotalCentavos = 7000,
            TotalCentavos = 7000,
            Cancelada = true,
            Operador = "Vendedora Secreta",
            ClienteId = cliente.Id
        };
        vendaCancelada.Itens.Add(new ItemVenda
        {
            ProdutoId = bermuda,
            NomeProduto = "BERMUDA CARGO",
            Tamanho = "M",
            Quantidade = 1,
            PrecoUnitarioCentavos = 7000,
            CustoUnitarioCentavos = 3000,
            TotalCentavos = 7000
        });
        db.Vendas.Add(vendaCancelada);

        // Venda ontem (R$ 50,00) para comparativo (+100%).
        var vendaOntem = new Venda
        {
            DataHora = agora.Date.AddDays(-1).AddHours(11),
            FormaPagamento = FormaPagamento.Dinheiro,
            SubtotalCentavos = 5000,
            TotalCentavos = 5000,
            Cancelada = false,
            Operador = "Vendedora Secreta",
            ClienteId = cliente.Id
        };
        vendaOntem.Itens.Add(new ItemVenda
        {
            ProdutoId = camisa,
            NomeProduto = "CAMISA GOLA CARECA",
            Tamanho = "P",
            Quantidade = 1,
            PrecoUnitarioCentavos = 5000,
            CustoUnitarioCentavos = 2000,
            TotalCentavos = 5000
        });
        db.Vendas.Add(vendaOntem);

        // Venda a prazo vencida (gera dívida no crediário).
        var vendaPrazo = new Venda
        {
            DataHora = agora.Date.AddDays(-40),
            FormaPagamento = FormaPagamento.APrazo,
            SubtotalCentavos = 15000,
            TotalCentavos = 15000,
            Cancelada = false,
            Operador = "Vendedora Secreta",
            ClienteId = cliente.Id
        };
        vendaPrazo.Itens.Add(new ItemVenda
        {
            ProdutoId = bermuda,
            NomeProduto = "BERMUDA CARGO",
            Tamanho = "M",
            Quantidade = 2,
            PrecoUnitarioCentavos = 7500,
            CustoUnitarioCentavos = 3000,
            TotalCentavos = 15000
        });
        db.Vendas.Add(vendaPrazo);

        // Contas a pagar: 1 atrasada (R$ 300,00) + 1 a vencer em 3 dias (R$ 200,00).
        db.Lancamentos.Add(new Lancamento
        {
            Tipo = TipoLancamento.Despesa,
            Descricao = "ALUGUEL LOJA",
            Contraparte = "IMOBILIARIA SECRETA LTDA",
            ValorCentavos = 30000,
            Vencimento = agora.Date.AddDays(-2)
        });
        db.Lancamentos.Add(new Lancamento
        {
            Tipo = TipoLancamento.Despesa,
            Descricao = "ENERGIA ELETRICA",
            Contraparte = "CONCESSIONARIA SECRETA",
            ValorCentavos = 20000,
            Vencimento = agora.Date.AddDays(3)
        });

        db.SaveChanges();
    }

    [Fact]
    public async Task Painel_sem_pin_responde_401()
    {
        using var banco = new BancoDeTeste();
        await using var servidor = await Iniciar(banco);
        using var cliente = CriarCliente(servidor, pin: null);

        var resposta = await cliente.GetAsync("/api/painel");

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Painel_retorna_vendas_caixa_contas_crediario_estoque_e_ultimos_dias()
    {
        using var banco = new BancoDeTeste();
        SemearCenario(banco);
        await using var servidor = await Iniciar(banco);
        using var cliente = CriarCliente(servidor);

        var json = await cliente.GetStringAsync("/api/painel");
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;

        // Vendas hoje: R$ 100,00 (1 venda, 2 peças, 1 cancelada) vs ontem R$ 50,00 (+100%).
        var vendas = r.GetProperty("vendasHoje");
        Assert.Equal(10000, vendas.GetProperty("totalCentavos").GetInt64());
        Assert.Equal(1, vendas.GetProperty("quantidade").GetInt32());
        Assert.Equal(2, vendas.GetProperty("pecas").GetInt32());
        Assert.Equal(10000, vendas.GetProperty("ticketMedioCentavos").GetInt64());
        Assert.Equal(1, vendas.GetProperty("canceladas").GetInt32());
        Assert.Equal(5000, vendas.GetProperty("totalOntemCentavos").GetInt64());
        Assert.Equal(100m, vendas.GetProperty("variacaoOntemPct").GetDecimal());

        // Caixa aberto.
        var caixa = r.GetProperty("caixa");
        Assert.True(caixa.GetProperty("aberto").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(caixa.GetProperty("abertoDesde").GetString()));

        // Contas a pagar: 2 contas, R$ 500,00 total, R$ 300,00 atrasadas.
        var contas = r.GetProperty("contasAPagar");
        Assert.Equal(2, contas.GetProperty("quantidade").GetInt32());
        Assert.Equal(50000, contas.GetProperty("totalCentavos").GetInt64());
        Assert.Equal(30000, contas.GetProperty("atrasadasCentavos").GetInt64());
        Assert.Equal(2, contas.GetProperty("itens").GetArrayLength());

        // Crediário: 1 cliente devendo R$ 150,00 (vencido).
        var cred = r.GetProperty("crediario");
        Assert.Equal(1, cred.GetProperty("clientesComDivida").GetInt32());
        Assert.Equal(15000, cred.GetProperty("dividaTotalCentavos").GetInt64());
        Assert.Equal(1, cred.GetProperty("clientesComVencida").GetInt32());
        Assert.Equal(15000, cred.GetProperty("dividaVencidaCentavos").GetInt64());

        // Estoque baixo: apenas CAMISA GOLA CARECA (3 < 10).
        var est = r.GetProperty("estoqueBaixo");
        Assert.Equal(1, est.GetProperty("totalAbaixoDoMinimo").GetInt32());
        var piores = est.GetProperty("piores").EnumerateArray().ToList();
        Assert.Single(piores);
        Assert.Equal("CAMISA GOLA CARECA", piores[0].GetProperty("nome").GetString());
        Assert.Equal(3, piores[0].GetProperty("estoque").GetInt32());
        Assert.Equal(10, piores[0].GetProperty("minimo").GetInt32());

        // Últimos 7 dias.
        Assert.Equal(7, r.GetProperty("ultimosDias").GetArrayLength());
    }

    [Fact]
    public async Task Painel_nao_vaza_dados_pessoais_de_clientes_contrapartes_nem_funcionarios()
    {
        using var banco = new BancoDeTeste();
        SemearCenario(banco);
        await using var servidor = await Iniciar(banco);
        using var cliente = CriarCliente(servidor);

        var json = await cliente.GetStringAsync("/api/painel");

        Assert.DoesNotContain("CLIENTE SECRETO", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("IMOBILIARIA SECRETA", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CONCESSIONARIA SECRETA", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Operador Secreto", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Vendedora Secreta", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Pagina_inicial_e_script_do_painel_estao_embutidos()
    {
        using var banco = new BancoDeTeste();
        await using var servidor = await Iniciar(banco);
        using var cliente = CriarCliente(servidor, pin: null);

        var html = await cliente.GetStringAsync("/");
        Assert.Contains("aba-btn-painel", html);
        Assert.Contains("/painel.js", html);

        var respJs = await cliente.GetAsync("/painel.js");
        Assert.Equal(HttpStatusCode.OK, respJs.StatusCode);
        var js = await respJs.Content.ReadAsStringAsync();
        Assert.Contains("/api/painel", js);
    }
}
