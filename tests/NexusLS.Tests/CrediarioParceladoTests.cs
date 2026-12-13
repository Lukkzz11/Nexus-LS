using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>Venda a prazo em várias parcelas: uma por mês, o pagamento do cliente abate a mais antiga, e as regras olham a venda toda.</summary>
public sealed class CrediarioParceladoTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly DateTime _agora = new(2026, 12, 1, 10, 0, 0);
    public void Dispose() => _banco.Dispose();

    private static Venda Venda(int id, long prazo, int parcelas, DateTime quando) => new()
    {
        Id = id, DataHora = quando, FormaPagamento = FormaPagamento.APrazo, TotalCentavos = prazo, SubtotalCentavos = prazo, ParcelasPrazo = parcelas
    };

    [Fact]
    public void Divide_em_parcelas_mensais_e_a_ultima_leva_a_sobra_dos_centavos()
    {
        var conta = ContaCorrente.Calcular(new[] { Venda(7, 10000, 3, _agora) }, Array.Empty<PagamentoCliente>(), Array.Empty<AjusteTituloPrazo>());

        Assert.Equal(new long[] { 3333, 3333, 3334 }, conta.Titulos.Select(t => t.TotalCentavos));
        Assert.Equal(new[] { _agora.AddDays(30), _agora.AddDays(60), _agora.AddDays(90) }, conta.Titulos.Select(t => t.Vencimento));
        Assert.Equal(new[] { 1, 2, 3 }, conta.Titulos.Select(t => t.Parcela));
        Assert.Equal("venda nº 7 (2 de 3)", conta.Titulos[1].Rotulo);
        Assert.Equal(10000, conta.SaldoDevedorCentavos);
    }

    [Fact]
    public void Pagamento_abate_a_parcela_mais_antiga_primeiro()
    {
        var pago = new PagamentoCliente { ValorCentavos = 5000 };

        var conta = ContaCorrente.Calcular(new[] { Venda(7, 9000, 3, _agora) }, new[] { pago }, Array.Empty<AjusteTituloPrazo>());

        Assert.Equal(new long[] { 3000, 2000, 0 }, conta.Titulos.Select(t => t.PagoCentavos));
        Assert.True(conta.Titulos[0].Quitado);
        Assert.Equal(4000, conta.SaldoDevedorCentavos);
    }

    [Fact]
    public void Venda_de_uma_parcela_continua_igual_a_antes()
    {
        var conta = ContaCorrente.Calcular(new[] { Venda(1, 5000, 1, _agora), Venda(2, 5000, 0, _agora.AddDays(1)) }, Array.Empty<PagamentoCliente>(), Array.Empty<AjusteTituloPrazo>());

        Assert.Equal(2, conta.Titulos.Count);
        Assert.All(conta.Titulos, t => Assert.Equal(1, t.TotalParcelas));
        Assert.Equal(_agora.AddDays(30), conta.Titulos[0].Vencimento);
    }

    [Fact]
    public void DaVenda_junta_as_parcelas_para_as_regras_de_cancelar_e_trocar()
    {
        var pago = new PagamentoCliente { ValorCentavos = 1000 };
        var conta = ContaCorrente.Calcular(new[] { Venda(7, 9000, 3, _agora) }, new[] { pago }, Array.Empty<AjusteTituloPrazo>());

        var venda = conta.DaVenda(7)!;

        Assert.Equal(9000, venda.TotalCentavos);
        Assert.Equal(1000, venda.PagoCentavos);
        Assert.Equal(8000, venda.SaldoCentavos);
        Assert.Null(conta.DaVenda(99));
    }

    [Fact]
    public async Task Venda_finalizada_grava_as_parcelas_e_recusa_numero_invalido()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        var clientes = new ClienteService(_banco.Fabrica);
        var vendas = new VendaService(_banco.Fabrica, () => _agora);
        var p = await produtos.CadastrarAsync(new DadosProduto("Camiseta", "1", 9000, 3000, 1), 5);
        var cliente = await clientes.CadastrarAsync(new DadosCliente("Maria", LimiteCreditoCentavos: 0));
        PedidoVenda Pedido(int parcelas, FormaPagamento forma = FormaPagamento.APrazo) =>
            new(new[] { new ItemCarrinho(p.Id, 1) }, 0, forma, ClienteId: cliente.Id, ParcelasPrazo: parcelas);

        var venda = await vendas.FinalizarAsync(Pedido(3));

        Assert.Equal(3, venda.ParcelasPrazo);
        var conta = await clientes.ContaAsync(cliente.Id);
        Assert.Equal(3, conta.Titulos.Count);
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => vendas.FinalizarAsync(Pedido(13)));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => vendas.FinalizarAsync(Pedido(2, FormaPagamento.Pix)));
    }
}
