using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

public class VendaEdicaoTests
{
    private static async Task<(BancoDeTeste Banco, VendaService Vendas, int Cafe, int Pao)> MontarAsync()
    {
        var banco = new BancoDeTeste();
        var produtos = new ProdutoService(banco.Fabrica);
        var cafe = (await produtos.CadastrarAsync(new DadosProduto("Café", "111", 1000, 600, 2), 5)).Id;
        var pao = (await produtos.CadastrarAsync(new DadosProduto("Pão", "222", 250, 100, 5), 20)).Id;
        return (banco, new VendaService(banco.Fabrica, () => new DateTime(2026, 12, 21, 10, 0, 0)), cafe, pao);
    }

    private static int Estoque(BancoDeTeste b, int id) { using var db = b.CriarContexto(); return db.Produtos.Single(p => p.Id == id).EstoqueAtual; }

    [Fact]
    public async Task Editar_quantidade_refaz_total_e_acerta_estoque()
    {
        var (banco, vendas, cafe, pao) = await MontarAsync();
        using var _ = banco;
        var venda = await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(cafe, 2) }, 0, FormaPagamento.Pix));
        Assert.Equal(3, Estoque(banco, cafe));

        var editada = await vendas.EditarItensAsync(venda.Id, new[]
        {
            new ItemEditado(cafe, Tamanhos.SemTamanho, 1, 1000),
            new ItemEditado(pao, Tamanhos.SemTamanho, 4, 250)
        });

        Assert.Equal(2000, editada.TotalCentavos);
        Assert.Equal(4, Estoque(banco, cafe));   // uma peça de café voltou
        Assert.Equal(16, Estoque(banco, pao));   // quatro pães saíram
        using var db = banco.CriarContexto();
        Assert.Equal(2, db.Movimentacoes.Count(m => m.Tipo == TipoMovimentacao.Correcao && m.VendaId == venda.Id));
        Assert.Contains(db.Atividades, a => a.Tipo == TipoAtividade.VendaEditada);
    }

    [Fact]
    public async Task Editar_sem_estoque_suficiente_recusa_e_nao_muda_nada()
    {
        var (banco, vendas, cafe, _) = await MontarAsync();
        using var _b = banco;
        var venda = await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(cafe, 2) }, 0, FormaPagamento.Pix));

        await Assert.ThrowsAsync<RegraDeNegocioException>(() =>
            vendas.EditarItensAsync(venda.Id, new[] { new ItemEditado(cafe, Tamanhos.SemTamanho, 9, 1000) }));

        Assert.Equal(3, Estoque(banco, cafe));
        using var db = banco.CriarContexto();
        Assert.Equal(2000, db.Vendas.Single(v => v.Id == venda.Id).TotalCentavos);
    }

    [Fact]
    public async Task Editar_venda_cancelada_ou_de_cartao_e_recusado()
    {
        var (banco, vendas, cafe, _) = await MontarAsync();
        using var _b = banco;
        var cartao = await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(cafe, 1) }, 0, FormaPagamento.CartaoDebito));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() =>
            vendas.EditarItensAsync(cartao.Id, new[] { new ItemEditado(cafe, Tamanhos.SemTamanho, 1, 1000) }));

        var pix = await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(cafe, 1) }, 0, FormaPagamento.Pix));
        await vendas.CancelarAsync(pix.Id, "teste");
        await Assert.ThrowsAsync<RegraDeNegocioException>(() =>
            vendas.EditarItensAsync(pix.Id, new[] { new ItemEditado(cafe, Tamanhos.SemTamanho, 1, 1000) }));
    }

    [Fact]
    public async Task Editar_so_o_valor_total_vira_acrescimo_ou_desconto()
    {
        var (banco, vendas, cafe, _) = await MontarAsync();
        using var _b = banco;
        var venda = await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(cafe, 2) }, 0, FormaPagamento.Pix));
        var itens = new[] { new ItemEditado(cafe, Tamanhos.SemTamanho, 2, 1000) };

        var maior = await vendas.EditarItensAsync(venda.Id, itens, 4650);
        Assert.Equal((4650L, 2650L, 0L), (maior.TotalCentavos, maior.AcrescimoCentavos, maior.DescontoCentavos));

        var menor = await vendas.EditarItensAsync(venda.Id, itens, 1400);
        Assert.Equal((1400L, 0L, 600L), (menor.TotalCentavos, menor.AcrescimoCentavos, menor.DescontoCentavos));
        Assert.Equal(3, Estoque(banco, cafe));
    }
}
