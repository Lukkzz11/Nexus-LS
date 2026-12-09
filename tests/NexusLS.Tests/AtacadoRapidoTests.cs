using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>Venda atacadista rápida: o pedido em montagem, a leitura do código, a gravação e o relatório do atacado (banco em memória, sem rede).</summary>
public class AtacadoRapidoTests : IDisposable
{
    private static readonly DateTime Hoje = new(2026, 12, 9, 10, 0, 0);
    private readonly BancoDeTeste _banco = new();
    private readonly ProdutoService _produtos;
    private readonly EstoqueService _estoque;
    private readonly VendaService _vendas;
    private readonly AtacadoRapidoService _atacado;
    private readonly RelatorioAtacado _relatorio;

    public AtacadoRapidoTests()
    {
        _produtos = new ProdutoService(_banco.Fabrica);
        _estoque = new EstoqueService(_banco.Fabrica);
        _vendas = new VendaService(_banco.Fabrica, () => Hoje);
        _atacado = new AtacadoRapidoService(_produtos);
        _relatorio = new RelatorioAtacado(_banco.Fabrica);
    }

    public void Dispose() => _banco.Dispose();

    /// <summary>Produto com grade P, M, G, GG; varejo R$ 80, atacado R$ 50.</summary>
    private async Task<Produto> NovoAsync(string nome, string referencia, int p = 50, int m = 50, int g = 50, int gg = 50, long atacado = 5000)
    {
        var prod = await _produtos.CadastrarAsync(new DadosProduto(nome, null, 8000, 3000, 0, referencia, atacado));
        await _produtos.AdicionarGradeAsync(prod.Id, new[] { "P", "M", "G", "GG" });
        foreach (var (t, q) in new[] { ("P", p), ("M", m), ("G", g), ("GG", gg) })
            if (q > 0) await _estoque.AjustarAsync(prod.Id, TipoMovimentacao.Entrada, q, null, t);
        return prod;
    }

    private async Task<int> EstoqueAsync(int produtoId, string tamanho)
    {
        var grade = await _produtos.ListarTamanhosAsync(produtoId);
        return grade.Single(t => t.Tamanho == tamanho).Estoque;
    }

    private static Dictionary<string, int> Q(int p, int m, int g, int gg) =>
        new() { ["P"] = p, ["M"] = m, ["G"] = g, ["GG"] = gg };

    private async Task<LeituraAtacado> LerAsync(string texto) =>
        await _atacado.LerAsync(texto) ?? throw new Xunit.Sdk.XunitException($"Não achou \"{texto}\".");

    // 1 e 11
    [Fact]
    public async Task Um_modelo_com_varios_tamanhos_grava_a_venda_e_baixa_o_estoque_de_cada_tamanho()
    {
        var bermuda = await NovoAsync("Bermuda Tactel preta", "1025", p: 20, m: 35, g: 40, gg: 15);
        var leitura = await LerAsync("1025");
        var pedido = new PedidoAtacado();
        pedido.AdicionarGrade(leitura.Produto, leitura.Grade, Q(5, 10, 15, 5));

        Assert.Equal(35, pedido.TotalPecas);
        var venda = await pedido.FinalizarAsync(_vendas, FormaPagamento.Pix);

        Assert.Equal(TabelaPreco.Atacado, venda.TabelaPreco);
        Assert.Equal(35 * 5000, venda.TotalCentavos);
        Assert.Equal(4, venda.Itens.Count);
        Assert.Equal(15, await EstoqueAsync(bermuda.Id, "P"));
        Assert.Equal(25, await EstoqueAsync(bermuda.Id, "M"));
        Assert.Equal(25, await EstoqueAsync(bermuda.Id, "G"));
        Assert.Equal(10, await EstoqueAsync(bermuda.Id, "GG"));
        Assert.Equal(75, (await _produtos.ObterAsync(bermuda.Id))!.EstoqueAtual); // o total do produto acompanha os tamanhos
    }

    // 2
    [Fact]
    public async Task Varios_modelos_e_cores_entram_no_mesmo_pedido_e_somam_o_total()
    {
        var preta = await NovoAsync("Bermuda Tactel preta", "1025");
        var azul = await NovoAsync("Bermuda Tactel azul", "1026");
        var camisa = await NovoAsync("Camisa básica branca", "2001", atacado: 3000);
        var pedido = new PedidoAtacado();
        foreach (var (r, q) in new[] { ("1025", Q(5, 10, 15, 5)), ("1026", Q(2, 8, 10, 5)), ("2001", Q(5, 10, 15, 10)) })
        {
            var l = await LerAsync(r);
            pedido.AdicionarGrade(l.Produto, l.Grade, q);
        }

        Assert.Equal(100, pedido.TotalPecas);
        Assert.Equal(3, pedido.Grupos().Count);
        Assert.Equal(35 * 5000 + 25 * 5000 + 40 * 3000, pedido.SubtotalCentavos);

        var venda = await pedido.FinalizarAsync(_vendas, FormaPagamento.Dinheiro, valorRecebidoCentavos: 1_000_000);
        Assert.Equal(12 * 0 + 35 * 5000 + 25 * 5000 + 40 * 3000, venda.TotalCentavos);
        Assert.Equal(45, await EstoqueAsync(preta.Id, "P"));
        Assert.Equal(48, await EstoqueAsync(azul.Id, "P"));
        Assert.Equal(40, await EstoqueAsync(camisa.Id, "GG"));
    }

    // 3 e 4
    [Theory]
    [InlineData(100)]
    [InlineData(500)]
    public async Task Vende_cem_e_quinhentas_pecas_de_uma_vez(int pecas)
    {
        var por = pecas / 4;
        var prod = await NovoAsync("Regata", "3003", p: por + 10, m: por + 10, g: por + 10, gg: por + 10);
        var l = await LerAsync("3003");
        var pedido = new PedidoAtacado();
        pedido.AdicionarGrade(l.Produto, l.Grade, Q(por, por, por, por));

        var venda = await pedido.FinalizarAsync(_vendas, FormaPagamento.Pix);

        Assert.Equal(pecas, venda.Itens.Sum(i => i.Quantidade));
        Assert.Equal((long)pecas * 5000, venda.TotalCentavos);
        Assert.Equal(10, await EstoqueAsync(prod.Id, "M"));
    }

    // 5
    [Fact]
    public async Task Produto_sem_estoque_suficiente_nao_entra_no_pedido_e_nao_baixa_nada()
    {
        var prod = await NovoAsync("Camisa", "4004", p: 3, m: 50, g: 50, gg: 50);
        var l = await LerAsync("4004");
        var pedido = new PedidoAtacado();

        var erro = Assert.Throws<RegraDeNegocioException>(() => pedido.AdicionarGrade(l.Produto, l.Grade, Q(5, 10, 0, 0)));

        Assert.Contains("tamanho P", erro.Message);
        Assert.True(pedido.Vazio); // ou entra tudo ou nada: o M também não entrou
        Assert.Equal(3, await EstoqueAsync(prod.Id, "P"));
        Assert.Equal(50, await EstoqueAsync(prod.Id, "M"));
    }

    [Fact]
    public async Task O_estoque_e_conferido_de_novo_na_finalizacao_se_outra_venda_levou_as_pecas()
    {
        var prod = await NovoAsync("Camisa", "4005", p: 10, m: 10, g: 10, gg: 10);
        var l = await LerAsync("4005");
        var pedido = new PedidoAtacado();
        pedido.AdicionarGrade(l.Produto, l.Grade, Q(8, 0, 0, 0));
        await _vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(prod.Id, 5, "P") }, 0, FormaPagamento.Pix)); // PDV vende 5 antes

        await Assert.ThrowsAsync<RegraDeNegocioException>(() => pedido.FinalizarAsync(_vendas, FormaPagamento.Pix));

        Assert.False(pedido.Finalizado);
        Assert.Equal(5, await EstoqueAsync(prod.Id, "P")); // nada baixou na tentativa que falhou
        pedido.DefinirQuantidade(prod.Id, "P", 5); // corrige e tenta de novo, com a mesma chave
        var venda = await pedido.FinalizarAsync(_vendas, FormaPagamento.Pix);
        Assert.Equal(0, await EstoqueAsync(prod.Id, "P"));
        Assert.Equal(5, venda.Itens.Sum(i => i.Quantidade));
    }

    // 6
    [Fact]
    public async Task Quantidades_podem_ser_editadas_e_o_produto_removido_antes_de_finalizar()
    {
        var a = await NovoAsync("Bermuda", "5001");
        var b = await NovoAsync("Camisa", "5002");
        var pedido = new PedidoAtacado();
        foreach (var r in new[] { "5001", "5002" })
        {
            var l = await LerAsync(r);
            pedido.AdicionarGrade(l.Produto, l.Grade, Q(5, 5, 5, 5));
        }

        pedido.DefinirQuantidade(a.Id, "M", 12);
        pedido.DefinirQuantidade(a.Id, "GG", 0); // zero tira o tamanho
        pedido.RemoverProduto(b.Id);

        Assert.Equal(5 + 12 + 5, pedido.TotalPecas);
        Assert.Single(pedido.Grupos());
        Assert.Equal(50, await EstoqueAsync(a.Id, "M")); // nada baixa antes de finalizar
        Assert.Throws<RegraDeNegocioException>(() => pedido.DefinirQuantidade(a.Id, "M", 51)); // não passa do estoque
    }

    // 7
    [Fact]
    public async Task Cancelar_a_venda_devolve_as_pecas_ao_estoque()
    {
        var prod = await NovoAsync("Bermuda", "6001", p: 20, m: 20, g: 20, gg: 20);
        var l = await LerAsync("6001");
        var pedido = new PedidoAtacado();
        pedido.AdicionarGrade(l.Produto, l.Grade, Q(5, 10, 15, 5));
        var venda = await pedido.FinalizarAsync(_vendas, FormaPagamento.Pix);

        await _vendas.CancelarAsync(venda.Id, "cliente desistiu");

        foreach (var t in new[] { "P", "M", "G", "GG" }) Assert.Equal(20, await EstoqueAsync(prod.Id, t));
        var resumo = await _relatorio.ResumoAsync(Hoje, Hoje);
        Assert.Equal(0, resumo.Vendas); // cancelada não conta no atacado
    }

    // 8
    [Fact]
    public async Task Finalizar_duas_vezes_devolve_a_mesma_venda_e_baixa_o_estoque_uma_vez()
    {
        var prod = await NovoAsync("Bermuda", "7001", p: 20, m: 20, g: 20, gg: 20);
        var l = await LerAsync("7001");
        var pedido = new PedidoAtacado();
        pedido.AdicionarGrade(l.Produto, l.Grade, Q(5, 5, 5, 5));

        var v1 = await pedido.FinalizarAsync(_vendas, FormaPagamento.Pix);
        var v2 = await pedido.FinalizarAsync(_vendas, FormaPagamento.Pix);

        Assert.Equal(v1.Id, v2.Id);
        Assert.Equal(15, await EstoqueAsync(prod.Id, "P"));
        using var db = _banco.CriarContexto();
        Assert.Equal(1, await db.Vendas.CountAsync());
        Assert.Throws<RegraDeNegocioException>(() => pedido.RemoverProduto(prod.Id)); // depois de gravado não muda mais
    }

    [Fact]
    public async Task A_mesma_chave_em_outro_pedido_tambem_nao_grava_duas_vezes()
    {
        var prod = await NovoAsync("Bermuda", "7002", p: 20, m: 20, g: 20, gg: 20);
        var item = new[] { new ItemCarrinho(prod.Id, 3, "P") };
        var chave = Guid.NewGuid();
        var pedido = new PedidoVenda(item, 0, FormaPagamento.Pix, TabelaPreco: TabelaPreco.Atacado, ChaveUnica: chave);

        var a = await _vendas.FinalizarAsync(pedido);
        var b = await _vendas.FinalizarAsync(pedido);

        Assert.Equal(a.Id, b.Id);
        Assert.Equal(17, await EstoqueAsync(prod.Id, "P"));
    }

    // 9
    [Fact]
    public async Task Codigo_da_referencia_abre_a_grade_do_modelo_sem_escolher_tamanho()
    {
        await NovoAsync("Bermuda", "8001");

        var leitura = await LerAsync("8001");

        Assert.Null(leitura.Tamanho);
        Assert.Equal("Bermuda", leitura.Produto.Nome);
        Assert.Contains(leitura.Grade, t => t.Tamanho == "GG");
    }

    // 10
    [Fact]
    public async Task Codigo_de_uma_variacao_ja_escolhe_o_tamanho_e_soma_uma_peca()
    {
        var prod = await NovoAsync("Bermuda", "8002", p: 5, m: 5, g: 5, gg: 5);
        var grade = await _produtos.ListarTamanhosAsync(prod.Id);
        var g = grade.Single(t => t.Tamanho == "G");
        Assert.False(string.IsNullOrEmpty(g.CodigoBarras)); // o código do tamanho já existe no cadastro (referência + número)

        var leitura = await LerAsync(g.CodigoBarras!);

        Assert.NotNull(leitura.Tamanho);
        Assert.Equal("G", leitura.Tamanho!.Tamanho);
        var pedido = new PedidoAtacado();
        pedido.AdicionarPeca(leitura.Produto, leitura.Tamanho);
        pedido.AdicionarPeca(leitura.Produto, leitura.Tamanho); // ler de novo soma mais uma
        Assert.Equal(2, pedido.TotalPecas);
        Assert.Equal(2, pedido.Linhas.Single().Quantidade);
        Assert.Equal("G", pedido.Linhas.Single().Tamanho);
    }

    [Fact]
    public async Task Leitura_de_codigo_que_nao_existe_devolve_nulo()
    {
        await NovoAsync("Bermuda", "8003");
        Assert.Null(await _atacado.LerAsync("999999999"));
        Assert.Null(await _atacado.LerAsync("   "));
    }

    [Fact]
    public async Task Pesquisa_pelo_nome_tambem_encontra_o_modelo()
    {
        await NovoAsync("Bermuda Tactel preta", "8004");
        var leitura = await LerAsync("tactel");
        Assert.Equal("8004", leitura.Produto.Referencia);
    }

    // preço e condições
    [Fact]
    public async Task O_preco_e_o_do_atacado_e_cai_no_varejo_quando_o_produto_nao_tem_preco_de_atacado()
    {
        await NovoAsync("Com atacado", "9001", atacado: 5000);
        await NovoAsync("Sem atacado", "9002", atacado: 0);
        var pedido = new PedidoAtacado();
        foreach (var r in new[] { "9001", "9002" })
        {
            var l = await LerAsync(r);
            pedido.AdicionarGrade(l.Produto, l.Grade, Q(1, 0, 0, 0));
        }
        Assert.Equal(5000 + 8000, pedido.SubtotalCentavos);
    }

    [Fact]
    public async Task Desconto_e_cliente_seguem_as_regras_da_venda_normal()
    {
        var prod = await NovoAsync("Bermuda", "9003");
        var l = await LerAsync("9003");
        var pedido = new PedidoAtacado();
        pedido.AdicionarGrade(l.Produto, l.Grade, Q(10, 0, 0, 0));
        var venda = await pedido.FinalizarAsync(_vendas, FormaPagamento.Pix, descontoPercentual: 10m);
        Assert.Equal(50_000, venda.SubtotalCentavos);
        Assert.Equal(5_000, venda.DescontoCentavos);
        Assert.Equal(45_000, venda.TotalCentavos);

        var outro = new PedidoAtacado();
        outro.AdicionarGrade(l.Produto, l.Grade, Q(1, 0, 0, 0));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => outro.FinalizarAsync(_vendas, FormaPagamento.APrazo)); // a prazo exige cliente
        Assert.False(outro.Finalizado);
    }

    // 12 (offline) e 13 (PDV tradicional)
    [Fact]
    public async Task Funciona_sem_internet_porque_so_usa_o_banco_local()
    {
        // Nenhuma classe do módulo recebe cliente de rede: tudo é o SQLite local (aqui, em memória).
        await NovoAsync("Bermuda", "9101");
        var l = await LerAsync("9101");
        var pedido = new PedidoAtacado();
        pedido.AdicionarGrade(l.Produto, l.Grade, Q(2, 2, 0, 0));
        var venda = await pedido.FinalizarAsync(_vendas, FormaPagamento.Dinheiro, valorRecebidoCentavos: 20_000);
        Assert.Equal(20_000, venda.TotalCentavos);
        Assert.Equal(0, venda.TrocoCentavos);
    }

    [Fact]
    public async Task O_pdv_tradicional_continua_vendendo_no_varejo_e_nao_aparece_no_relatorio_do_atacado()
    {
        var prod = await NovoAsync("Bermuda", "9201");
        var varejo = await _vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(prod.Id, 2, "M") }, 0, FormaPagamento.Pix));
        Assert.Equal(TabelaPreco.Varejo, varejo.TabelaPreco);
        Assert.Equal(16_000, varejo.TotalCentavos);

        var l = await LerAsync("9201");
        var pedido = new PedidoAtacado();
        pedido.AdicionarGrade(l.Produto, l.Grade, Q(0, 4, 0, 0));
        await pedido.FinalizarAsync(_vendas, FormaPagamento.Pix);

        var resumo = await _relatorio.ResumoAsync(Hoje, Hoje);
        Assert.Equal(1, resumo.Vendas);
        Assert.Equal(4, resumo.Pecas);
        Assert.Equal(20_000, resumo.TotalCentavos);
        Assert.Equal(44, await EstoqueAsync(prod.Id, "M")); // 50 - 2 do varejo - 4 do atacado
    }

    // relatórios
    [Fact]
    public async Task Relatorio_do_atacado_mostra_produtos_tamanhos_e_clientes_com_dados_reais()
    {
        var a = await NovoAsync("Bermuda", "9301");
        var b = await NovoAsync("Camisa", "9302", atacado: 3000);
        var clientes = new ClienteService(_banco.Fabrica);
        var maria = await clientes.CadastrarAsync(new DadosCliente("Maria Atacado"));
        foreach (var (r, q, cliente) in new[] { ("9301", Q(10, 5, 0, 0), maria.Id), ("9302", Q(0, 20, 0, 0), (int?)null) })
        {
            var l = await LerAsync(r);
            var pedido = new PedidoAtacado { ClienteId = cliente };
            pedido.AdicionarGrade(l.Produto, l.Grade, q);
            await pedido.FinalizarAsync(_vendas, FormaPagamento.Pix);
        }

        var resumo = await _relatorio.ResumoAsync(Hoje.AddDays(-1), Hoje);

        Assert.Equal(2, resumo.Vendas);
        Assert.Equal(35, resumo.Pecas);
        Assert.Equal(15 * 5000 + 20 * 3000, resumo.TotalCentavos);
        Assert.Equal("Camisa", resumo.Produtos[0].Nome);          // 20 peças contra 15
        Assert.Equal("M", resumo.Tamanhos[0].Tamanho);            // 25 peças de M
        Assert.Equal(25, resumo.Tamanhos[0].Pecas);
        Assert.Contains(resumo.Clientes, c => c.Nome == "Maria Atacado" && c.Pecas == 15);
        var historico = await _relatorio.HistoricoAsync(Hoje, Hoje);
        Assert.Equal(2, historico.Count);
    }

    [Fact]
    public async Task Produto_sem_nenhum_preco_nao_entra_no_pedido()
    {
        var prod = await _produtos.CadastrarAsync(new DadosProduto("Brinde", null, 0, 0, 0, "0001", 0));
        await _produtos.AdicionarGradeAsync(prod.Id, new[] { "P" });
        await _estoque.AjustarAsync(prod.Id, TipoMovimentacao.Entrada, 10, null, "P");
        var l = await LerAsync("0001");
        var pedido = new PedidoAtacado();
        var erro = Assert.Throws<RegraDeNegocioException>(() => pedido.AdicionarGrade(l.Produto, l.Grade, Q(1, 0, 0, 0)));
        Assert.Contains("sem preço", erro.Message);
        Assert.True(pedido.Vazio);
    }
}
