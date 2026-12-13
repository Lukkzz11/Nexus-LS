using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Importacao.Erp;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>
/// Venda dividida LIDA DO BANCO (não montada na memória): cupom, relatórios, filtros e o envio ao ERP precisam ver as partes.
/// Antes, uma consulta sem o Include tratava a venda como uma forma só.
/// </summary>
public class VendaDivididaLidaDoBancoTests
{
    private sealed class Impressora : IImpressoraCupom
    {
        public List<string> Textos { get; } = new();
        public Task ImprimirAsync(string texto, ConfiguracaoLoja loja) { Textos.Add(texto); return Task.CompletedTask; }
    }

    private sealed class DestinoFalso : IDestinoErp
    {
        public List<IReadOnlyList<DocumentoGravacaoErp>> Chamadas { get; } = new();
        public Task GravarAsync(IReadOnlyList<DocumentoGravacaoErp> documentos, CancellationToken ct = default) { Chamadas.Add(documentos); return Task.CompletedTask; }
        public IEnumerable<DocumentoGravacaoErp> Todos => Chamadas.SelectMany(c => c);
    }

    private static async Task<(BancoDeTeste banco, Venda venda, int clienteId)> VenderAsync(params ParteDoPagamento[] partes)
    {
        var banco = new BancoDeTeste();
        var produto = await new ProdutoService(banco.Fabrica).CadastrarAsync(new DadosProduto("Boné", "111", 10000, 6000, 2), 50);
        var cliente = await new ClienteService(banco.Fabrica).CadastrarAsync(new DadosCliente("Maria"));
        var venda = await new VendaService(banco.Fabrica).FinalizarAsync(new PedidoVenda(
            new[] { new ItemCarrinho(produto.Id, 1) }, 0, FormaPagamento.Dinheiro, ClienteId: cliente.Id, Partes: partes));
        return (banco, venda, cliente.Id);
    }

    [Fact]
    public async Task Qualquer_consulta_de_venda_ja_traz_as_partes()
    {
        var (banco, venda, _) = await VenderAsync(new ParteDoPagamento(FormaPagamento.Pix, 7000), new ParteDoPagamento(FormaPagamento.Dinheiro, 3000));
        using var _b = banco;

        await using var db = banco.CriarContexto();
        var lida = await db.Vendas.AsNoTracking().FirstAsync(v => v.Id == venda.Id);   // sem nenhum Include
        Assert.Equal(2, lida.Pagamentos.Count);
        Assert.True(lida.Dividida);
    }

    [Fact]
    public async Task Cupom_impresso_de_venda_gravada_mostra_cada_parte()
    {
        var (banco, venda, _) = await VenderAsync(new ParteDoPagamento(FormaPagamento.Pix, 7000), new ParteDoPagamento(FormaPagamento.Dinheiro, 3000));
        using var _b = banco;
        var config = new ConfiguracaoService(banco.Fabrica);
        await config.SalvarAsync(new DadosLoja("Loja Teste"));
        var impressora = new Impressora();

        await new CupomService(banco.Fabrica, config, impressora).ImprimirAsync(venda.Id);

        var texto = Assert.Single(impressora.Textos);
        Assert.Contains("DIVIDIDO", texto);
        Assert.Contains("70,00", texto);
        Assert.Contains("30,00", texto);
    }

    [Fact]
    public async Task Relatorio_por_periodo_separa_as_formas_da_venda_dividida()
    {
        var (banco, _, _) = await VenderAsync(new ParteDoPagamento(FormaPagamento.Pix, 7000), new ParteDoPagamento(FormaPagamento.Dinheiro, 3000));
        using var _b = banco;

        var r = await new RelatorioService(banco.Fabrica).VendasPorPeriodoAsync(DateTime.Today.AddDays(-1), DateTime.Today.AddDays(1));

        Assert.Equal(7000, r.PorForma.Single(f => f.Forma == FormaPagamento.Pix).TotalCentavos);
        Assert.Equal(3000, r.PorForma.Single(f => f.Forma == FormaPagamento.Dinheiro).TotalCentavos);
    }

    [Fact]
    public async Task Filtro_de_forma_na_lista_de_vendas_acha_a_venda_por_qualquer_parte()
    {
        var (banco, venda, _) = await VenderAsync(new ParteDoPagamento(FormaPagamento.Pix, 7000), new ParteDoPagamento(FormaPagamento.Dinheiro, 3000));
        using var _b = banco;
        var trocas = new TrocaService(banco.Fabrica);

        foreach (var forma in new[] { FormaPagamento.Pix, FormaPagamento.Dinheiro })
            Assert.Contains(venda.Id, (await trocas.ListarVendasAsync(new FiltroVendasTroca(Forma: forma))).Vendas.Select(v => v.VendaId));
        Assert.DoesNotContain(venda.Id, (await trocas.ListarVendasAsync(new FiltroVendasTroca(Forma: FormaPagamento.CartaoDebito))).Vendas.Select(v => v.VendaId));
    }

    [Fact]
    public async Task ERP_recebe_so_a_parte_a_prazo_como_divida_do_cliente()
    {
        // 70 no Pix (forma principal) + 30 a prazo: o título e a dívida são de 30, não de 100 nem de 0
        var (banco, _, _) = await VenderAsync(new ParteDoPagamento(FormaPagamento.Pix, 7000), new ParteDoPagamento(FormaPagamento.APrazo, 3000));
        using var _b = banco;
        var destino = new DestinoFalso();
        await new EnviadorErp(banco.Fabrica, new ConfiguracaoErp { ProjectId = "projeto-teste", ApiKey = "x", EmpresaId = "e", GravacaoAtivada = true }, destino).EnviarAsync();

        var titulo = destino.Todos.Single(d => d.Caminho.Contains("/contas_receber/"));
        Assert.Equal(30.0, titulo.Campos["valorOriginal"]);
        Assert.Equal(30.0, titulo.Campos["saldoRestante"]);
        var cliente = destino.Todos.Single(d => d.Caminho.Contains("/clientes/") && d.Incrementos is not null);
        Assert.Equal(30.0, cliente.Incrementos!["saldoDevedor"]);
        var vendaErp = destino.Todos.Single(d => d.Caminho.Contains("/vendas/"));
        Assert.Equal("pix", vendaErp.Campos["formaPagamento"]);
        Assert.Equal(100.0, vendaErp.Campos["total"]);
        var partes = (List<object?>)((Dictionary<string, object?>)vendaErp.Campos["infoPagamento"]!)["partes"]!;
        Assert.Equal(2, partes.Count);
    }

    [Fact]
    public async Task ERP_nao_cria_divida_em_venda_dividida_sem_parte_a_prazo()
    {
        var (banco, _, _) = await VenderAsync(new ParteDoPagamento(FormaPagamento.Pix, 7000), new ParteDoPagamento(FormaPagamento.Dinheiro, 3000));
        using var _b = banco;
        var destino = new DestinoFalso();
        await new EnviadorErp(banco.Fabrica, new ConfiguracaoErp { ProjectId = "projeto-teste", ApiKey = "x", EmpresaId = "e", GravacaoAtivada = true }, destino).EnviarAsync();

        Assert.DoesNotContain(destino.Todos, d => d.Caminho.Contains("/contas_receber/"));
    }
}
