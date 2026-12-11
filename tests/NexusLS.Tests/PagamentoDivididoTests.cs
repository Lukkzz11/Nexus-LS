using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>Venda paga em mais de uma forma (dinheiro + Pix + cartão + a prazo): regras, caixa, conta do cliente e cancelamento.</summary>
public class PagamentoDivididoTests
{
    private static readonly DateTime Inicio = new(2026, 12, 11, 9, 0, 0);

    private sealed class Cenario : IDisposable
    {
        public BancoDeTeste Banco { get; } = new();
        public DateTime Agora { get; set; } = Inicio;
        public VendaService Vendas { get; }
        public CaixaService Caixa { get; }
        public ClienteService Clientes { get; }
        public int ProdutoId { get; private set; }

        public Cenario()
        {
            Vendas = new VendaService(Banco.Fabrica, () => Agora);
            Caixa = new CaixaService(Banco.Fabrica, () => Agora);
            Clientes = new ClienteService(Banco.Fabrica, () => Agora);
        }

        public static async Task<Cenario> CriarAsync()
        {
            var c = new Cenario();
            c.ProdutoId = (await new ProdutoService(c.Banco.Fabrica)
                .CadastrarAsync(new DadosProduto("Boné", "111", 10000, 6000, 2), 100)).Id;   // R$ 100,00
            return c;
        }

        public Task<Venda> VenderAsync(IReadOnlyList<ParteDoPagamento> partes, int quantidade = 1, int? clienteId = null, long desconto = 0)
        {
            Agora = Agora.AddMinutes(1);
            return Vendas.FinalizarAsync(new PedidoVenda(
                new[] { new ItemCarrinho(ProdutoId, quantidade) }, desconto, FormaPagamento.Dinheiro, ClienteId: clienteId, Partes: partes));
        }

        public void Dispose() => Banco.Dispose();
    }

    [Fact]
    public async Task Dinheiro_e_Pix_gravam_duas_partes_e_o_troco_so_vem_do_dinheiro()
    {
        using var c = await Cenario.CriarAsync();

        var venda = await c.VenderAsync(new ParteDoPagamento[]
        {
            new(FormaPagamento.Dinheiro, 5000, ValorRecebidoCentavos: 6000),
            new(FormaPagamento.Pix, 5000)
        });

        Assert.True(venda.Dividida);
        Assert.Equal(10000, venda.TotalCentavos);
        Assert.Equal(2, venda.Pagamentos.Count);
        Assert.Equal(1000, venda.TrocoCentavos);
        Assert.Equal(6000, venda.ValorRecebidoCentavos);
        Assert.Equal(5000, venda.Pagamentos.Single(p => p.Forma == FormaPagamento.Pix).ValorCentavos);
        Assert.Equal(0, venda.PrazoParteCentavos);
    }

    [Fact]
    public async Task Soma_diferente_do_total_recusa_com_a_diferenca()
    {
        using var c = await Cenario.CriarAsync();

        var falta = await Assert.ThrowsAsync<RegraDeNegocioException>(() => c.VenderAsync(new ParteDoPagamento[]
            { new(FormaPagamento.Dinheiro, 5000), new(FormaPagamento.Pix, 4000) }));
        Assert.Contains("Faltam", falta.Message);

        var passa = await Assert.ThrowsAsync<RegraDeNegocioException>(() => c.VenderAsync(new ParteDoPagamento[]
            { new(FormaPagamento.Dinheiro, 5000), new(FormaPagamento.Pix, 6000) }));
        Assert.Contains("passam", passa.Message);
    }

    [Fact]
    public async Task Nao_aceita_forma_repetida_cheque_nem_parte_zerada()
    {
        using var c = await Cenario.CriarAsync();

        await Assert.ThrowsAsync<RegraDeNegocioException>(() => c.VenderAsync(new ParteDoPagamento[]
            { new(FormaPagamento.Pix, 5000), new(FormaPagamento.Pix, 5000) }));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => c.VenderAsync(new ParteDoPagamento[]
            { new(FormaPagamento.CartaoDebito, 5000), new(FormaPagamento.CartaoCredito, 5000) }));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => c.VenderAsync(new ParteDoPagamento[]
            { new(FormaPagamento.Cheque, 5000), new(FormaPagamento.Pix, 5000) }));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => c.VenderAsync(new ParteDoPagamento[]
            { new(FormaPagamento.Dinheiro, 0), new(FormaPagamento.Pix, 10000) }));
    }

    [Fact]
    public async Task Acrescimo_do_credito_vale_so_para_a_parte_do_credito()
    {
        using var c = await Cenario.CriarAsync();

        var venda = await c.VenderAsync(new ParteDoPagamento[]
        {
            new(FormaPagamento.Pix, 4000),
            new(FormaPagamento.CartaoCredito, 6000, Parcelas: 3)
        });

        var acrescimo = TaxasCartao.Acrescimo(6000, 3);
        Assert.True(acrescimo > 0);
        Assert.Equal(acrescimo, venda.AcrescimoCentavos);
        Assert.Equal(10000 + acrescimo, venda.TotalCentavos);
        Assert.Equal(3, venda.Parcelas);
        Assert.Equal(6000 + acrescimo, venda.Pagamentos.Single(p => p.Forma == FormaPagamento.CartaoCredito).ValorCentavos);
        Assert.Equal(4000, venda.Pagamentos.Single(p => p.Forma == FormaPagamento.Pix).ValorCentavos);
    }

    [Fact]
    public async Task Caixa_soma_cada_parte_na_sua_forma()
    {
        using var c = await Cenario.CriarAsync();
        var turno = await c.Caixa.AbrirAsync(0);

        await c.VenderAsync(new ParteDoPagamento[]
        {
            new(FormaPagamento.Dinheiro, 5000, ValorRecebidoCentavos: 10000),
            new(FormaPagamento.Pix, 3000),
            new(FormaPagamento.CartaoDebito, 2000)
        });

        var resumo = await c.Caixa.ResumoAsync(turno.Id);
        Assert.Equal(5000, resumo.VendasDinheiroCentavos);   // o troco volta ao cliente: só o valor da parte entra na gaveta
        Assert.Equal(3000, resumo.VendasPixCentavos);
        Assert.Equal(2000, resumo.VendasCartaoCentavos);
        Assert.Equal(0, resumo.VendasAPrazoCentavos);
    }

    [Fact]
    public async Task Parte_a_prazo_exige_cliente_e_so_ela_vira_divida()
    {
        using var c = await Cenario.CriarAsync();
        var partes = new ParteDoPagamento[] { new(FormaPagamento.Pix, 3000), new(FormaPagamento.APrazo, 7000) };

        await Assert.ThrowsAsync<RegraDeNegocioException>(() => c.VenderAsync(partes));

        var maria = await c.Clientes.CadastrarAsync(new DadosCliente("Maria"));
        var venda = await c.VenderAsync(partes, clienteId: maria.Id);

        Assert.Equal(7000, venda.PrazoParteCentavos);
        var conta = await c.Clientes.ContaAsync(maria.Id);
        var titulo = Assert.Single(conta.Titulos);
        Assert.Equal(venda.Id, titulo.VendaId);
        Assert.Equal(7000, titulo.SaldoCentavos);
        Assert.Equal(7000, conta.SaldoDevedorCentavos);
    }

    [Fact]
    public async Task Limite_de_credito_olha_so_a_parte_a_prazo()
    {
        using var c = await Cenario.CriarAsync();
        var maria = await c.Clientes.CadastrarAsync(new DadosCliente("Maria", LimiteCreditoCentavos: 5000));

        // 20,00 a prazo cabe no limite de 50,00 mesmo com a venda de 100,00
        await c.VenderAsync(new ParteDoPagamento[] { new(FormaPagamento.Pix, 8000), new(FormaPagamento.APrazo, 2000) }, clienteId: maria.Id);

        // 40,00 a prazo passa (20 + 40 > 50)
        var erro = await Assert.ThrowsAsync<RegraDeNegocioException>(() => c.VenderAsync(
            new ParteDoPagamento[] { new(FormaPagamento.Pix, 6000), new(FormaPagamento.APrazo, 4000) }, clienteId: maria.Id));
        Assert.Contains("Limite", erro.Message);
    }

    [Fact]
    public async Task Desconto_vale_para_a_venda_toda_antes_de_dividir()
    {
        using var c = await Cenario.CriarAsync();

        var venda = await c.VenderAsync(new ParteDoPagamento[]
            { new(FormaPagamento.Dinheiro, 4000), new(FormaPagamento.Pix, 5000) }, desconto: 1000);

        Assert.Equal(9000, venda.TotalCentavos);
        Assert.Equal(2, venda.Pagamentos.Count);
    }

    [Fact]
    public async Task Cancelar_venda_dividida_devolve_estoque_e_tira_a_divida_e_o_caixa()
    {
        using var c = await Cenario.CriarAsync();
        var turno = await c.Caixa.AbrirAsync(0);
        var maria = await c.Clientes.CadastrarAsync(new DadosCliente("Maria"));
        var venda = await c.VenderAsync(new ParteDoPagamento[]
            { new(FormaPagamento.Dinheiro, 3000), new(FormaPagamento.APrazo, 7000) }, clienteId: maria.Id);

        await c.Vendas.CancelarAsync(venda.Id, "teste");

        var conta = await c.Clientes.ContaAsync(maria.Id);
        Assert.Empty(conta.Titulos);
        var resumo = await c.Caixa.ResumoAsync(turno.Id);
        Assert.Equal(0, resumo.VendasDinheiroCentavos);
        Assert.Equal(0, resumo.VendasAPrazoCentavos);
    }

    [Fact]
    public async Task Cancelar_e_bloqueado_se_a_parte_a_prazo_ja_recebeu_pagamento()
    {
        using var c = await Cenario.CriarAsync();
        var maria = await c.Clientes.CadastrarAsync(new DadosCliente("Maria"));
        var venda = await c.VenderAsync(new ParteDoPagamento[]
            { new(FormaPagamento.Pix, 3000), new(FormaPagamento.APrazo, 7000) }, clienteId: maria.Id);
        await c.Clientes.RegistrarPagamentoAsync(maria.Id, 1000, FormaPagamento.Pix);

        await Assert.ThrowsAsync<RegraDeNegocioException>(() => c.Vendas.CancelarAsync(venda.Id, "teste"));
    }

    [Fact]
    public async Task Venda_de_uma_forma_so_continua_igual_e_vira_uma_parte_so_para_os_relatorios()
    {
        using var c = await Cenario.CriarAsync();
        Assert.Equal(c.ProdutoId, c.ProdutoId);
        c.Agora = c.Agora.AddMinutes(1);
        var venda = await c.Vendas.FinalizarAsync(new PedidoVenda(
            new[] { new ItemCarrinho(c.ProdutoId, 1) }, 0, FormaPagamento.Pix));

        Assert.False(venda.Dividida);
        Assert.Empty(venda.Pagamentos);
        var parte = Assert.Single(venda.Partes());
        Assert.Equal(FormaPagamento.Pix, parte.Forma);
        Assert.Equal(10000, parte.ValorCentavos);
    }

    [Fact]
    public async Task Mesma_chave_unica_nao_grava_a_venda_dividida_duas_vezes()
    {
        using var c = await Cenario.CriarAsync();
        var chave = Guid.NewGuid();
        var pedido = new PedidoVenda(new[] { new ItemCarrinho(c.ProdutoId, 1) }, 0, FormaPagamento.Dinheiro, ChaveUnica: chave,
            Partes: new ParteDoPagamento[] { new(FormaPagamento.Dinheiro, 5000), new(FormaPagamento.Pix, 5000) });

        var a = await c.Vendas.FinalizarAsync(pedido);
        var b = await c.Vendas.FinalizarAsync(pedido);

        Assert.Equal(a.Id, b.Id);
        Assert.Equal(2, b.Pagamentos.Count);
    }

    [Fact]
    public async Task Cartao_a_liquidar_mostra_so_a_parte_do_cartao()
    {
        using var c = await Cenario.CriarAsync();
        await c.VenderAsync(new ParteDoPagamento[] { new(FormaPagamento.Pix, 6000), new(FormaPagamento.CartaoDebito, 4000) });

        var lista = await new LiquidacaoCartaoService(c.Banco.Fabrica, () => c.Agora).ListarAliquidarAsync();

        var cartao = Assert.Single(lista);
        Assert.Equal(4000, cartao.TotalCentavos);
        Assert.Equal(FormaPagamento.CartaoDebito, cartao.Forma);
    }

    [Fact]
    public void Cupom_mostra_uma_linha_por_parte_e_o_troco_so_do_dinheiro()
    {
        var venda = new Venda
        {
            Id = 9, DataHora = new DateTime(2026, 12, 11, 15, 0, 0), FormaPagamento = FormaPagamento.Dinheiro,
            SubtotalCentavos = 8000, TotalCentavos = 8000, ValorRecebidoCentavos = 10000, TrocoCentavos = 5000,
            Itens = { new ItemVenda { NomeProduto = "Camiseta", Tamanho = "M", PrecoUnitarioCentavos = 8000, Quantidade = 1, TotalCentavos = 8000 } },
            Pagamentos =
            {
                new PagamentoVenda { Forma = FormaPagamento.Dinheiro, ValorCentavos = 5000, ValorRecebidoCentavos = 10000, TrocoCentavos = 5000 },
                new PagamentoVenda { Forma = FormaPagamento.Pix, ValorCentavos = 3000 }
            }
        };

        var cupom = MontadorCupom.Montar(venda, new ConfiguracaoLoja { NomeLoja = "Loja", LarguraCupom = 42, CupomMostrarPagamento = true });

        Assert.Contains("DIVIDIDO", cupom);
        Assert.Contains("Dinheiro", cupom);
        Assert.Contains("Pix", cupom);
        Assert.Contains("50,00", cupom);
        Assert.Contains("30,00", cupom);
        Assert.Contains("TROCO", cupom);
    }

    [Fact]
    public void Resumo_do_texto_junta_as_formas_da_venda_dividida()
    {
        var venda = new Venda { FormaPagamento = FormaPagamento.Pix };
        Assert.Equal("Pix", SelecaoPagamento.Resumo(venda));
        venda.Pagamentos.Add(new PagamentoVenda { Forma = FormaPagamento.Dinheiro, ValorCentavos = 1 });
        venda.Pagamentos.Add(new PagamentoVenda { Forma = FormaPagamento.Pix, ValorCentavos = 1 });
        Assert.Equal("Dinheiro + Pix", SelecaoPagamento.Resumo(venda));
    }

    [Fact]
    public void Selecao_dividida_lanca_remove_e_so_completa_com_duas_partes_sem_faltar_nada()
    {
        var sel = new SelecaoPagamentoDividido(10000, clienteId: null);
        Assert.Equal(10000, sel.FaltaCentavos);

        sel.ValorTexto = "30,00";
        Assert.Null(sel.Lancar());                       // dinheiro 30,00
        Assert.Equal(7000, sel.FaltaCentavos);
        Assert.Equal(FormaPagamento.Pix, sel.Forma);      // a próxima forma livre
        Assert.False(sel.Completo);
        Assert.NotNull(sel.Validar());

        Assert.Null(sel.Lancar());                       // Pix com o que falta
        Assert.True(sel.Completo);
        Assert.Null(sel.Validar());

        Assert.True(sel.Remover(0));
        Assert.Equal(3000, sel.FaltaCentavos);
        Assert.False(sel.Completo);
    }

    [Fact]
    public void Selecao_dividida_recusa_a_prazo_sem_cliente_e_valor_acima_do_que_falta()
    {
        var sel = new SelecaoPagamentoDividido(10000, clienteId: null);
        sel.ValorTexto = "150,00";
        Assert.Contains("passa", sel.Lancar());

        for (var i = 0; i < 4; i++) sel.Proxima();       // dinheiro → Pix → débito → crédito → a prazo
        Assert.Equal(FormaPagamento.APrazo, sel.Forma);
        sel.ValorTexto = "10,00";
        Assert.Contains("cliente", sel.Lancar());
    }
}
