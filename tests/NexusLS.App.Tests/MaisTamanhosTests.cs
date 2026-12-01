using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>PDV: "+ Tamanhos" no produto do carrinho soma vários tamanhos de uma vez, sem buscar de novo.</summary>
public sealed class MaisTamanhosTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "nexusls-somar-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _banco.Dispose();
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, recursive: true);
    }

    private static async Task AteAsync(Func<bool> condicao)
    {
        for (var i = 0; i < 400 && !condicao(); i++) await Task.Delay(10);
        Assert.True(condicao());
    }

    private async Task<PdvViewModel> ComUmaCamisetaNoCarrinhoAsync()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        var estoque = new EstoqueService(_banco.Fabrica);
        var camiseta = await produtos.CadastrarAsync(new DadosProduto("Camiseta Básica", null, 5990, 2000, 2, "1435"), 0);
        await produtos.AdicionarGradeAsync(camiseta.Id, new[] { "P", "M", "G" });
        foreach (var t in new[] { "P", "M" }) await estoque.AjustarAsync(camiseta.Id, TipoMovimentacao.Entrada, 6, null, t);

        var configuracao = new ConfiguracaoService(_banco.Fabrica);
        var vm = new PdvViewModel(produtos, new VendaService(_banco.Fabrica),
            new RascunhoService(new RascunhoStore(Path.Combine(_pasta, "r.json")), _banco.Fabrica),
            new ClienteService(_banco.Fabrica), new CupomService(_banco.Fabrica, configuracao, new ImpressoraDeMentira()),
            TimeSpan.Zero, configuracao);

        vm.Busca = "14351"; // P
        vm.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => vm.Etapa == EtapaPdv.Quantidade);
        vm.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => vm.Etapa == EtapaPdv.Busca);
        return vm;
    }

    private static async Task AbrirAsync(PdvViewModel vm)
    {
        await vm.AbrirMaisTamanhosCommand.ExecuteAsync(vm.Itens[0]);
        Assert.Equal(EtapaPdv.MaisTamanhos, vm.Etapa);
    }

    private static TamanhoParaSomarViewModel Do(PdvViewModel vm, string tamanho) => vm.TamanhosParaSomar.First(t => t.Tamanho == tamanho);

    [Fact]
    public async Task Soma_varios_tamanhos_de_uma_vez()
    {
        var vm = await ComUmaCamisetaNoCarrinhoAsync();
        await AbrirAsync(vm);

        Assert.Equal(["P", "M", "G"], vm.TamanhosParaSomar.Select(t => t.Tamanho));
        Assert.Equal(5, Do(vm, "P").Disponivel); // um já está no carrinho
        Assert.False(Do(vm, "G").Pode);

        Do(vm, "P").Quantidade = "2";
        Do(vm, "M").Quantidade = "3";
        vm.ProcessarTecla(ComandoTecla.Enter);

        Assert.Equal(EtapaPdv.Busca, vm.Etapa);
        Assert.Equal(["P 3", "M 3"], vm.Itens.Select(i => $"{i.Linha.Tamanho} {i.Quantidade}"));
    }

    [Fact]
    public async Task Quantidade_acima_do_estoque_nao_lanca_nada()
    {
        var vm = await ComUmaCamisetaNoCarrinhoAsync();
        await AbrirAsync(vm);

        Do(vm, "M").Quantidade = "2";
        Do(vm, "P").Quantidade = "6"; // só restam 5
        vm.ProcessarTecla(ComandoTecla.Enter);

        Assert.Equal(EtapaPdv.MaisTamanhos, vm.Etapa);
        Assert.Contains("5", vm.Mensagem);
        Assert.Equal(1, Assert.Single(vm.Itens).Quantidade);
    }

    [Fact]
    public async Task Sem_quantidade_avisa_e_esc_volta_sem_mexer()
    {
        var vm = await ComUmaCamisetaNoCarrinhoAsync();
        await AbrirAsync(vm);

        vm.ProcessarTecla(ComandoTecla.Enter);
        Assert.Equal(EtapaPdv.MaisTamanhos, vm.Etapa);

        vm.ProcessarTecla(ComandoTecla.Esc);
        Assert.Equal(EtapaPdv.Busca, vm.Etapa);
        Assert.Single(vm.Itens);
    }
}
