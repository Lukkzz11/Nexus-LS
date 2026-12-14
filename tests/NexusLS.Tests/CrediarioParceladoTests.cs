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

/// <summary>Ajuste do título de uma venda parcelada: cada parcela tem o seu valor e vencimento, e as outras ficam como estão.</summary>
public sealed class AjusteDeParcelaTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly DateTime _agora = new(2026, 12, 1, 10, 0, 0);
    public void Dispose() => _banco.Dispose();

    private async Task<(int clienteId, int vendaId, TituloPrazoService titulos, ClienteService clientes)> PrepararAsync(int parcelas)
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        var clientes = new ClienteService(_banco.Fabrica);
        var vendas = new VendaService(_banco.Fabrica, () => _agora);
        var p = await produtos.CadastrarAsync(new DadosProduto("Camiseta", "1", 9000, 3000, 1), 5);
        var cliente = await clientes.CadastrarAsync(new DadosCliente("Maria", LimiteCreditoCentavos: 0));
        var venda = await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(p.Id, 1) }, 0, FormaPagamento.APrazo,
            ClienteId: cliente.Id, ParcelasPrazo: parcelas));
        return (cliente.Id, venda.Id, new TituloPrazoService(_banco.Fabrica, () => _agora), clientes);
    }

    [Fact]
    public async Task Ajusta_so_a_parcela_escolhida_e_as_outras_ficam_iguais()
    {
        var (clienteId, vendaId, titulos, clientes) = await PrepararAsync(3);

        await titulos.EditarAsync(vendaId, 2500, _agora.AddDays(75), "Cliente pediu desconto", parcela: 2);

        var conta = await clientes.ContaAsync(clienteId);
        Assert.Equal(3, conta.Titulos.Count);
        Assert.Equal(new long[] { 3000, 2500, 3000 }, conta.Titulos.Select(t => t.TotalCentavos));
        Assert.Equal(new[] { false, true, false }, conta.Titulos.Select(t => t.Ajustado));
        Assert.Equal(_agora.AddDays(75).Date, conta.Titulos[1].Vencimento.Date);
        Assert.Equal(_agora.AddDays(30).Date, conta.Titulos[0].Vencimento.Date);   // a 1ª não mudou
        Assert.Equal(3000, conta.Titulos[1].ValorOriginalCentavos);                // o original da parcela 2 era 3000
        Assert.Equal(8500, conta.SaldoDevedorCentavos);
    }

    [Fact]
    public async Task Ajuste_de_uma_parcela_nao_mexe_nas_outras_nem_o_pagamento_deixa_de_abater_a_mais_antiga()
    {
        var (clienteId, vendaId, titulos, clientes) = await PrepararAsync(3);
        await clientes.RegistrarPagamentoAsync(clienteId, 3500, FormaPagamento.Dinheiro, null);

        await titulos.EditarAsync(vendaId, 2600, null, "Acordo", parcela: 3);

        var conta = await clientes.ContaAsync(clienteId);
        Assert.True(conta.Titulos[0].Quitado);                       // 3000 pagos
        Assert.Equal(500, conta.Titulos[1].PagoCentavos);            // sobra de 500 na 2ª
        Assert.Equal(2600, conta.Titulos[2].TotalCentavos);
        Assert.Equal(2500 + 2600, conta.SaldoDevedorCentavos);
    }

    [Fact]
    public async Task Nao_deixa_o_valor_da_parcela_abaixo_do_que_ela_ja_recebeu()
    {
        var (clienteId, vendaId, titulos, clientes) = await PrepararAsync(3);
        await clientes.RegistrarPagamentoAsync(clienteId, 3500, FormaPagamento.Dinheiro, null);   // 3000 + 500 na parcela 2

        await Assert.ThrowsAsync<RegraDeNegocioException>(() => titulos.EditarAsync(vendaId, 400, null, "Acordo", parcela: 2));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => titulos.EditarAsync(vendaId, 2000, null, "Acordo", parcela: 4));   // não existe
    }

    [Fact]
    public async Task Receita_do_ajuste_soma_so_as_parcelas_ajustadas()
    {
        var (clienteId, vendaId, titulos, _) = await PrepararAsync(3);
        await titulos.EditarAsync(vendaId, 2500, null, "Desconto", parcela: 1);
        await titulos.EditarAsync(vendaId, 3200, null, "Multa", parcela: 3);

        await using var db = _banco.CriarContexto();
        var venda = db.Vendas.Single(v => v.Id == vendaId);
        var ajustes = db.AjustesTitulosPrazo.ToList();
        Assert.Equal(-500 + 200, ContaCorrente.AjustesNaReceita(new[] { venda }, ajustes));
        Assert.Equal(2, (await titulos.HistoricoDoClienteAsync(clienteId)).Count);
    }

    [Fact]
    public async Task Venda_de_uma_parcela_continua_ajustando_como_antes()
    {
        var (clienteId, vendaId, titulos, clientes) = await PrepararAsync(1);

        await titulos.EditarAsync(vendaId, 8000, _agora.AddDays(45), "Desconto");

        var conta = await clientes.ContaAsync(clienteId);
        var t = Assert.Single(conta.Titulos);
        Assert.Equal(8000, t.TotalCentavos);
        Assert.Equal(9000, t.ValorOriginalCentavos);
        Assert.True(t.Ajustado);
    }
}

/// <summary>Parcelas do crediário no pagamento dividido (F9): a parte a prazo escolhe quantas vezes e a venda grava.</summary>
public sealed class CrediarioParceladoDivididoTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    public void Dispose() => _banco.Dispose();

    [Fact]
    public void Parte_a_prazo_conta_as_parcelas_com_as_setas_e_leva_ao_pedido()
    {
        var sel = new SelecaoPagamentoDividido(10000, clienteId: 5);
        sel.ValorTexto = "40,00";
        Assert.Null(sel.Lancar());                       // dinheiro 40,00
        for (var i = 0; i < 3; i++) sel.Proxima();       // Pix → débito → crédito → a prazo (o dinheiro já foi)
        Assert.Equal(FormaPagamento.APrazo, sel.Forma);

        Assert.True(sel.MaisParcelas()); Assert.True(sel.MaisParcelas());
        Assert.Equal(3, sel.ParcelasPrazo);
        Assert.True(sel.MenosParcelas());
        Assert.Equal(2, sel.ParcelasPrazo);
        Assert.True(sel.MaisParcelas());                 // 3
        Assert.Null(sel.Lancar());                       // a prazo com o que falta

        Assert.True(sel.Completo);
        Assert.Equal(3, sel.ParcelasPrazoDaParteLancada);
        var pedido = sel.ParaPedido(new Carrinho(), new DescontoResolvido(0, null, 0));
        Assert.Equal(3, pedido.ParcelasPrazo);
    }

    [Fact]
    public void Sem_parte_a_prazo_ou_com_o_limite_as_parcelas_ficam_em_1_e_no_maximo_12()
    {
        var sel = new SelecaoPagamentoDividido(10000, clienteId: 5);
        Assert.False(sel.MaisParcelas());                // dinheiro não tem parcelas
        for (var i = 0; i < 4; i++) sel.Proxima();
        for (var i = 0; i < 20; i++) sel.MaisParcelas();
        Assert.Equal(VendaService.ParcelasPrazoMaximo, sel.ParcelasPrazo);
        Assert.False(sel.MenosParcelas() && sel.ParcelasPrazo < 1);
        sel.Proxima();                                    // trocar de forma zera
        Assert.Equal(1, sel.ParcelasPrazo);
        Assert.Equal(1, sel.ParcelasPrazoDaParteLancada);
    }

    [Fact]
    public async Task Venda_dividida_com_parte_a_prazo_em_3_vezes_grava_3_parcelas_so_da_parte_a_prazo()
    {
        var agora = new DateTime(2026, 12, 1, 10, 0, 0);
        var produtos = new ProdutoService(_banco.Fabrica);
        var clientes = new ClienteService(_banco.Fabrica);
        var vendas = new VendaService(_banco.Fabrica, () => agora);
        var p = await produtos.CadastrarAsync(new DadosProduto("Prancha", "9", 10000, 4000, 1), 3);
        var cliente = await clientes.CadastrarAsync(new DadosCliente("Maria", LimiteCreditoCentavos: 0));

        var venda = await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(p.Id, 1) }, 0, FormaPagamento.Dinheiro,
            ClienteId: cliente.Id, ParcelasPrazo: 3,
            Partes: new[] { new ParteDoPagamento(FormaPagamento.Dinheiro, 4000, 1, 4000), new ParteDoPagamento(FormaPagamento.APrazo, 6000, 1, null) }));

        Assert.Equal(3, venda.ParcelasPrazo);
        var conta = await clientes.ContaAsync(cliente.Id);
        Assert.Equal(new long[] { 2000, 2000, 2000 }, conta.Titulos.Select(t => t.TotalCentavos));
        Assert.Equal(6000, conta.SaldoDevedorCentavos);
    }
}
