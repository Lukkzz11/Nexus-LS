using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.Tests;

public class CorrecaoDeTamanhosTests
{
    [Fact]
    public void Faixas_abrem_certo()
    {
        Assert.Equal(new[] { "P", "M", "G", "GG" }, CorrecaoDeTamanhos.Expandir("P ao GG"));
        Assert.Equal(new[] { "P", "M", "G", "GG", "G1" }, CorrecaoDeTamanhos.Expandir("P ao G1"));
        Assert.Equal(new[] { "G7", "G8", "G9", "G10" }, CorrecaoDeTamanhos.Expandir("G7 ao G10"));
        Assert.Equal(new[] { "40", "42", "44", "46", "48", "50" }, CorrecaoDeTamanhos.Expandir("40 ao 50"));
        Assert.Equal(new[] { "52", "54", "56" }, CorrecaoDeTamanhos.Expandir("52 ao 56"));
    }

    [Fact]
    public void Toda_faixa_da_tabela_e_valida()
    {
        foreach (var (_, faixa) in CorrecaoDeTamanhos.Tabela) Assert.NotEmpty(CorrecaoDeTamanhos.Expandir(faixa));
    }

    [Fact]
    public async Task Plano_mostra_o_que_muda_e_aplicar_nunca_tira_tamanho_com_estoque()
    {
        using var banco = new BancoDeTeste();
        var produtos = new ProdutoService(banco.Fabrica);
        var estoque = new EstoqueService(banco.Fabrica);
        // 1016 deve ser P ao GG; o produto tem P, M, G1 (G1 com 3 peças) e falta G e GG
        var camisa = await produtos.CadastrarAsync(new DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "1016"), 0);
        await produtos.AdicionarGradeAsync(camisa.Id, new[] { "P", "M", "G1", "G2" });
        await estoque.AjustarAsync(camisa.Id, NexusLS.Core.Models.TipoMovimentacao.Entrada, 3, "teste", "G1");
        // 1015 já está certo? (G1 ao G6) -> deixo errado de propósito só com G1
        var certa = await produtos.CadastrarAsync(new DadosProduto("Camisa extra", "222", 5000, 2000, 1, Referencia: "1015"), 0);
        await produtos.AdicionarGradeAsync(certa.Id, CorrecaoDeTamanhos.Expandir("G1 ao G6"));

        var plano = await CorrecaoDeTamanhos.PlanejarAsync(banco.Fabrica);
        var a = Assert.Single(plano.Ajustes);
        Assert.Equal("1016", a.Referencia);
        Assert.Equal(new[] { "G", "GG" }, a.Adicionar.OrderBy(x => x));
        Assert.Equal(new[] { "G2" }, a.Remover);                 // sem estoque: pode sair
        Assert.Equal(new[] { "G1 (3)" }, a.Presos);               // com estoque: fica
        Assert.Contains("1017", plano.SemProduto);                // referência da tabela sem produto cadastrado
        Assert.Equal(1, plano.JaCertos);

        var (add, rem) = await CorrecaoDeTamanhos.AplicarAsync(banco.Fabrica, produtos, plano);
        Assert.Equal((2, 1), (add, rem));
        var nomes = (await produtos.ListarTamanhosAsync(camisa.Id)).Select(t => t.Tamanho).ToHashSet();
        Assert.Contains("G", nomes); Assert.Contains("GG", nomes); Assert.Contains("G1", nomes); Assert.DoesNotContain("G2", nomes);

        var de_novo = await CorrecaoDeTamanhos.PlanejarAsync(banco.Fabrica);                   // segunda vez: só sobrou o preso
        Assert.Empty(de_novo.Ajustes.SelectMany(x => x.Adicionar).Concat(de_novo.Ajustes.SelectMany(x => x.Remover)));
    }
}
