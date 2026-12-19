using NexusLS.App.ViewModels;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>Abertura rápida do Estoque: a tela aparece na hora com a lista escondida e só carrega ao pedir.</summary>
public sealed class EstoqueAberturaRapidaTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    public void Dispose() => _banco.Dispose();

    private EstoqueLojaViewModel Criar(bool carregarAoAbrir) =>
        new(new ProdutoService(_banco.Fabrica), new EstoqueService(_banco.Fabrica), carregarAoAbrir: carregarAoAbrir);

    [Fact]
    public void Abertura_rapida_comeca_com_a_lista_escondida_e_sem_carregar()
    {
        var vm = Criar(false);
        Assert.True(vm.EstoqueEscondido);
        Assert.False(vm.CarregandoTela);
    }

    [Fact]
    public async Task Mostrar_estoque_carrega_e_esconde_o_painel_de_entrada()
    {
        var vm = Criar(false);
        await vm.MostrarEstoqueCommand.ExecuteAsync(null);
        Assert.False(vm.EstoqueEscondido);
    }

    [Fact]
    public async Task Filtrar_ou_buscar_ja_mostra_a_lista()
    {
        var vm = Criar(false);
        vm.SomenteAbaixoDoMinimo = true;
        await Task.Delay(300);
        Assert.False(vm.EstoqueEscondido);
    }

    [Fact]
    public void Abertura_normal_continua_carregando_na_hora()
    {
        Assert.False(Criar(true).EstoqueEscondido);
    }
}
