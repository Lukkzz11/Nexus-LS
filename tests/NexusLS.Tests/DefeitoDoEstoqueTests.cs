using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>Peça com defeito separada direto do estoque (sem troca): sai do estoque, entra na lista e pode voltar se for consertada.</summary>
[Collection("OperadorAtual")]
public class DefeitoDoEstoqueTests : IDisposable
{
    private static readonly DateTime Agora = new(2026, 12, 1, 10, 0, 0);

    private readonly BancoDeTeste _banco = new();
    private readonly TrocaService _trocas;

    public DefeitoDoEstoqueTests()
    {
        _trocas = new TrocaService(_banco.Fabrica, () => Agora);
        OperadorAtual.Nome = null;
    }

    public void Dispose() => _banco.Dispose();

    private async Task<Produto> BermudaComP5Async()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        var p = await produtos.CadastrarAsync(new DadosProduto("Bermuda", "BER", 8000, 4000, 0));
        await produtos.AdicionarGradeAsync(p.Id, new[] { "P" });
        await new EstoqueService(_banco.Fabrica).AjustarAsync(p.Id, TipoMovimentacao.Entrada, 5, "Inicial", "P");
        return p;
    }

    private int Estoque(int produtoId)
    {
        using var db = _banco.CriarContexto();
        return db.TamanhosProduto.Single(t => t.ProdutoId == produtoId && t.Tamanho == "P").Estoque;
    }

    [Fact]
    public async Task Separar_tira_do_estoque_e_consertar_devolve()
    {
        var p = await BermudaComP5Async();

        var peca = await _trocas.RegistrarDefeitoDoEstoqueAsync(p.Id, "P", 2, "Costura aberta");

        Assert.Equal(3, Estoque(p.Id));
        Assert.Equal(2, await _trocas.ContarPecasComDefeitoAguardandoAsync());
        Assert.Equal("Costura aberta", (await _trocas.ListarDefeitosAsync(soAguardando: true)).Single().Defeito);

        await _trocas.ResolverDefeitoAsync(peca.Id, SituacaoDefeito.Consertada);
        Assert.Equal(5, Estoque(p.Id));
        Assert.Equal(0, await _trocas.ContarPecasComDefeitoAguardandoAsync());
    }

    [Fact]
    public async Task Nao_separa_mais_do_que_existe_nem_sem_descricao()
    {
        var p = await BermudaComP5Async();

        await Assert.ThrowsAsync<RegraDeNegocioException>(() => _trocas.RegistrarDefeitoDoEstoqueAsync(p.Id, "P", 6, "Mancha"));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => _trocas.RegistrarDefeitoDoEstoqueAsync(p.Id, "P", 1, "  "));
        Assert.Equal(5, Estoque(p.Id));
    }
}
