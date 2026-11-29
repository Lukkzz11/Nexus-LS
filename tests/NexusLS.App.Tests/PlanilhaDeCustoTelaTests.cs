using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class PlanilhaDeCustoTelaTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly string _arquivo = Path.GetTempFileName();

    public void Dispose()
    {
        _banco.Dispose();
        File.Delete(_arquivo);
    }

    [Fact]
    public async Task Gerar_preencher_e_importar_pela_tela_grava_o_custo()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        var meia = await produtos.CadastrarAsync(new DadosProduto("Meia", null, 5000, 0, 0), 0);
        var vm = new EstoqueLojaViewModel(produtos, new EstoqueService(_banco.Fabrica))
        {
            EscolherArquivoParaSalvar = _ => _arquivo,
            EscolherArquivoParaAbrir = () => _arquivo
        };

        await vm.ExportarPlanilhaDeCustoCommand.ExecuteAsync(null);
        File.WriteAllText(_arquivo, File.ReadAllText(_arquivo).Replace(";50,00;", ";50,00;12,50"));
        await vm.ImportarCsvCommand.ExecuteAsync(null);

        Assert.Equal(1250, (await produtos.ObterAsync(meia.Id))!.PrecoCustoCentavos);
        Assert.StartsWith("Custo gravado em 1", vm.Mensagem);
    }
}
