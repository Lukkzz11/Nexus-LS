using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>Troca pelo mesmo modelo: só a peça muda. Sem vale, sem valor, e dá para trocar de novo depois.</summary>
[Collection("OperadorAtual")]
public class TrocaMesmoModeloTests : IDisposable
{
    private static readonly DateTime Agora = new(2026, 11, 15, 15, 0, 0);

    private readonly BancoDeTeste _banco = new();
    private readonly TrocaService _trocas;

    public TrocaMesmoModeloTests()
    {
        _trocas = new TrocaService(_banco.Fabrica, () => Agora);
        OperadorAtual.Nome = null;
    }

    public void Dispose() => _banco.Dispose();

    /// <summary>Camisa com 5 P e 5 M; vende uma P.</summary>
    private async Task<(Produto camisa, Venda venda)> VenderUmaPAsync()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        var camisa = await produtos.CadastrarAsync(new DadosProduto("Camisa", "CAM", 5000, 2000, 0));
        await produtos.AdicionarGradeAsync(camisa.Id, new[] { "P", "M" });
        var estoque = new EstoqueService(_banco.Fabrica);
        await estoque.AjustarAsync(camisa.Id, TipoMovimentacao.Entrada, 5, "Inicial", "P");
        await estoque.AjustarAsync(camisa.Id, TipoMovimentacao.Entrada, 5, "Inicial", "M");
        var venda = await new VendaService(_banco.Fabrica, () => Agora)
            .FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(camisa.Id, 1, "P") }, 0, FormaPagamento.Pix));
        return (camisa, venda);
    }

    private int Estoque(int produtoId, string tamanho)
    {
        using var db = _banco.CriarContexto();
        return db.TamanhosProduto.Single(t => t.ProdutoId == produtoId && t.Tamanho == tamanho).Estoque;
    }

    [Fact]
    public async Task Troca_de_tamanho_move_o_estoque_sem_vale_e_cancelar_desfaz()
    {
        var (camisa, venda) = await VenderUmaPAsync();
        var item = venda.Itens.Single().Id;

        var r = await _trocas.DevolverAsync(venda.Id, new[] { new ItemADevolver(item, 1, TamanhoNovo: "M") }, "Tamanho", mesmoModelo: true);

        Assert.Null(r.Vale);
        Assert.Equal(0, r.Devolucao.ValorCentavos);
        Assert.Equal(5, Estoque(camisa.Id, "P"));
        Assert.Equal(4, Estoque(camisa.Id, "M"));
        // A peça continua com o cliente, agora no tamanho novo.
        var depois = (await _trocas.VendaParaTrocaAsync(venda.Id)).Itens.Single();
        Assert.Equal("M", depois.Tamanho);
        Assert.Equal(1, depois.Disponiveis);
        Assert.Equal(5000, depois.ValorPara(1));

        var papel = MontadorCupom.MontarComprovanteTroca(r.Devolucao, null, null, new ConfiguracaoLoja { NomeLoja = "Loja" });
        Assert.Contains("LEVOU NO LUGAR:", papel);
        Assert.Contains("Camisa (M)", papel);
        Assert.DoesNotContain("R$", papel);

        await _trocas.CancelarDevolucaoAsync(r.Devolucao.Id, "Engano");
        Assert.Equal(4, Estoque(camisa.Id, "P"));
        Assert.Equal(5, Estoque(camisa.Id, "M"));
    }

    [Fact]
    public async Task Defeito_pelo_mesmo_modelo_tira_uma_peca_nova_do_estoque()
    {
        var (camisa, venda) = await VenderUmaPAsync();

        var r = await _trocas.DevolverAsync(venda.Id,
            new[] { new ItemADevolver(venda.Itens.Single().Id, 1, Defeito: "Falha na costura") }, "Defeito", mesmoModelo: true);

        Assert.Null(r.Vale);
        Assert.Single(r.Defeitos!);
        Assert.Equal(3, Estoque(camisa.Id, "P")); // 4 depois da venda, menos a nova; a ruim vai para os defeitos
    }

    [Fact]
    public async Task Sem_estoque_do_tamanho_pedido_nada_e_gravado()
    {
        var (camisa, venda) = await VenderUmaPAsync();

        await Assert.ThrowsAsync<RegraDeNegocioException>(() => _trocas.DevolverAsync(venda.Id,
            new[] { new ItemADevolver(venda.Itens.Single().Id, 1, TamanhoNovo: "GG") }, "Tamanho", mesmoModelo: true));

        Assert.Equal(4, Estoque(camisa.Id, "P"));
        await using var db = _banco.CriarContexto();
        Assert.Empty(db.Devolucoes);
    }
}
