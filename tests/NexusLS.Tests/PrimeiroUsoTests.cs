using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.Tests;

public sealed class PrimeiroUsoTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();

    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task So_aparece_em_loja_nova()
    {
        var configuracao = new ConfiguracaoService(_banco.Fabrica);
        Assert.True(await PrimeiroUso.PrecisaAsync(_banco.Fabrica));
        await configuracao.ObterAsync();
        Assert.True(await PrimeiroUso.PrecisaAsync(_banco.Fabrica));

        await configuracao.SalvarAsync(new DadosLoja("Minha Loja"));

        Assert.False(await PrimeiroUso.PrecisaAsync(_banco.Fabrica));
    }

    [Fact]
    public async Task Loja_com_produto_nunca_e_primeiro_uso()
    {
        await new ProdutoService(_banco.Fabrica).CadastrarAsync(new DadosProduto("Meia", null, 100, 0, 0), 0);
        Assert.False(await PrimeiroUso.PrecisaAsync(_banco.Fabrica));
    }
}
