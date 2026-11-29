using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.Tests;

public sealed class PlanilhaDeCustoTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly ProdutoService _produtos;

    public PlanilhaDeCustoTests() => _produtos = new ProdutoService(_banco.Fabrica);

    public void Dispose() => _banco.Dispose();

    private Task<Produto> Novo(string nome, long custo = 0) =>
        _produtos.CadastrarAsync(new DadosProduto(nome, null, 5000, custo, 0), 0);

    [Fact]
    public async Task Planilha_vai_e_volta_mudando_so_o_custo()
    {
        var meia = await Novo("Meia; cano \"alto\"");
        var boné = await Novo("Boné", 900);

        var csv = ExportadorCsv.Custos(await _produtos.ListarComTamanhosAsync());
        Assert.Equal(1, PlanilhaDeCusto.Analisar(csv)!.EmBranco); // a meia sem custo; o boné já vem preenchido

        var preenchida = csv.Replace(";50,00;\r\n", ";50,00;R$ 12,50\r\n");
        var analise = PlanilhaDeCusto.Analisar(preenchida)!;
        var r = await _produtos.DefinirCustosAsync(analise.Custos);

        Assert.Equal((1, 1, 0), (r.Alterados, r.SemMudanca, r.Ignorados.Count));
        var depois = (await _produtos.ObterAsync(meia.Id))!;
        Assert.Equal((1250L, 5000L, meia.Nome), (depois.PrecoCustoCentavos, depois.PrecoVendaCentavos, depois.Nome));
        Assert.Equal(900, (await _produtos.ObterAsync(boné.Id))!.PrecoCustoCentavos);
    }

    [Fact]
    public async Task Linha_que_nao_confere_ou_invalida_nao_grava()
    {
        var meia = await Novo("Meia");
        var csv = "Código Nexus;Produto;Preço de custo\r\n" +
                  $"{meia.Id};Cinto;10\r\n999;Meia;10\r\n{meia.Id + 50};Luva;abc\r\n;Gorro;5";

        var analise = PlanilhaDeCusto.Analisar(csv)!;
        var r = await _produtos.DefinirCustosAsync(analise.Custos);

        Assert.Equal(2, analise.Problemas.Count);
        Assert.Equal((0, 2), (r.Alterados, r.Ignorados.Count));
        Assert.Equal(0, (await _produtos.ObterAsync(meia.Id))!.PrecoCustoCentavos);
    }

    [Fact]
    public void Planilha_comum_de_produtos_nao_e_tratada_como_de_custo()
    {
        Assert.Null(PlanilhaDeCusto.Analisar("Nome;Preço;Preço de custo\r\nMeia;10;5"));
        Assert.Null(PlanilhaDeCusto.Analisar(ExportadorCsv.Estoque(Array.Empty<Produto>())));
    }
}
