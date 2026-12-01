using NexusLS.App.ViewModels;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>Início: o quadro "Falta configurar" avisa do custo, da senha do backup e da nuvem, e some quando está feito.</summary>
public sealed class InicioPendenciasTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task Mostra_o_que_falta_e_o_atalho_leva_a_tela_certa()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        await produtos.CadastrarAsync(new DadosProduto("Com custo", null, 5000, 2000, 0), 1);
        await produtos.CadastrarAsync(new DadosProduto("Sem custo", null, 5000, 0, 0), 1);

        var abertos = new List<ItemMenu>();
        var vm = new InicioViewModel(new InicioService(_banco.Fabrica), null, abertos.Add,
            protecao: () => new EstadoDaProtecao(false, false, false));
        await vm.Carregamento;

        Assert.True(vm.TemPendencias);
        Assert.Equal(["1 produto sem preço de custo", "Backup sem senha", "Backup não vai para o Google Drive", "Nuvem do Nexus não configurada"],
            vm.Pendencias.Select(p => p.Texto));
        foreach (var p in vm.Pendencias) p.Resolver.Execute(null);
        Assert.Equal([ItemMenu.EstoqueDaLoja, ItemMenu.Configuracoes, ItemMenu.Configuracoes, ItemMenu.CatalogoOnline], abertos);
    }

    [Fact]
    public async Task Tudo_feito_nao_mostra_nada()
    {
        await new ProdutoService(_banco.Fabrica).CadastrarAsync(new DadosProduto("Com custo", null, 5000, 2000, 0), 1);
        var vm = new InicioViewModel(new InicioService(_banco.Fabrica), null, _ => { },
            protecao: () => new EstadoDaProtecao(true, true, true));
        await vm.Carregamento;

        Assert.False(vm.TemPendencias);
        Assert.Empty(vm.Pendencias);
    }
}
