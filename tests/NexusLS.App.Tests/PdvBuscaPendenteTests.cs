using System.IO;
using NexusLS.App.Aparencia;
using NexusLS.App.ViewModels;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>A busca do PDV espera o operador parar de digitar: nesse intervalo a lista na tela é a velha e não pode ser usada.</summary>
public sealed class PdvBuscaPendenteTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "nexusls-busca-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        Capturador.Rodar(() => GerenciadorDeDesempenho.Aplicar(ModoDesempenho.Completo));
        _banco.Dispose();
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, true);
    }

    private static async Task AteAsync(Func<bool> condicao)
    {
        for (var i = 0; i < 300 && !condicao(); i++) await Task.Delay(10);
        Assert.True(condicao(), "a condição não aconteceu a tempo");
    }

    [Fact]
    public async Task Seta_para_baixo_com_a_busca_ainda_pendente_nao_mexe_na_lista_velha()
    {
        Capturador.Rodar(() => GerenciadorDeDesempenho.Aplicar(ModoDesempenho.MuitoLeve));   // espera 600 ms: dá tempo de apertar a tecla
        var produtos = new ProdutoService(_banco.Fabrica);
        await produtos.CadastrarAsync(new DadosProduto("Camiseta Azul", "555", 3000, 1000, 1), 10);
        await produtos.CadastrarAsync(new DadosProduto("Camiseta Preta", "556", 3000, 1000, 1), 10);
        var configuracao = new ConfiguracaoService(_banco.Fabrica);
        var vm = new PdvViewModel(produtos, new VendaService(_banco.Fabrica),
            new RascunhoService(new RascunhoStore(Path.Combine(_pasta, "r.json")), _banco.Fabrica),
            new ClienteService(_banco.Fabrica), new CupomService(_banco.Fabrica, configuracao, new ImpressoraDeMentira()), TimeSpan.Zero, configuracao);

        Capturador.Rodar(() => vm.Busca = "camiseta");
        await AteAsync(() => vm.Resultados.Count == 2);
        var antes = vm.ResultadoSelecionado;

        Capturador.Rodar(() => vm.Busca = "camiseta p");               // digitou mais: a lista na tela ainda é a de "camiseta"
        Capturador.Rodar(() => Assert.True(vm.ProcessarTecla(ComandoTecla.Baixo)));
        Assert.Same(antes, vm.ResultadoSelecionado);                    // a seta não andou na lista velha

        await AteAsync(() => vm.Resultados.Count == 1);                 // a busca nova chegou
        Assert.Equal("Camiseta Preta", vm.Resultados[0].Nome);

        Capturador.Rodar(() => vm.ProcessarTecla(ComandoTecla.Baixo)); // agora a lista é a certa: a seta volta a valer
        Assert.Same(vm.Resultados[0], vm.ResultadoSelecionado);
    }
}
