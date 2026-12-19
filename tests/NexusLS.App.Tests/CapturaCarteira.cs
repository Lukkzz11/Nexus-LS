using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class CapturaCarteira : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task Carteira_mostra_contas_cartoes_e_esconde_valores_e_gera_prints()
    {
        var cart = new CarteiraService(_banco.Fabrica, null, (_, _) => Task.FromResult(new Dictionary<string, long> { ["Carla Mendes"] = 482590, ["Rafael Costa"] = 215040 }), new ProtetorDeTeste());
        await cart.NovaContaAsync("Nubank PJ", 1250000, "#8A05BE", "4821");
        var cartao2 = await cart.NovoCartaoAsync("Mastercard Inter", "Mastercard", "7733", "#FF7A00", 500000, 8, 15);
        await cart.AdicionarCompraNoCartaoAsync(cartao2.Id, "Embalagens", 32000);
        var cartao = await cart.NovoCartaoAsync("Itaú Black", null, null, "#0B5CAD", 800000, 5, 20, new CarteiraService.DadosDoCartao("4111 1111 1111 9012".Replace("9012", "1111"), "08/29", "LUCAS E SILVA"));
        await cart.AdicionarCompraNoCartaoAsync(cartao.Id, "Tecidos", 184500);
        await cart.EntradaAsync("Venda de balcão", 86000);
        await cart.SaidaAsync("Material de limpeza", 12400, "Limpeza");
        await cart.SalvarMetaAsync("Loja", 2000000);
        await cart.SalvarMetaAsync("Carla Mendes", 800000);
        await cart.SalvarFixaAsync(null, "Aluguel", 250000, 5, null, true);
        await cart.SalvarFixaAsync(null, "Internet", 12000, 10, null, true);

        CarteiraViewModel? vm = null;
        Capturador.Rodar(() => vm = new CarteiraViewModel(cart, new FuncionarioService(_banco.Fabrica)));
        await vm!.Carregamento;
        Assert.Equal(4, vm.Cartoes.Count);               // Gaveta + Nubank + 2 cartões de crédito
        Assert.Contains(vm.Cartoes, c => c.EhCredito && c.Valor.Contains("1.845") && c.Bandeira == "Visa" && c.Final.EndsWith("1111"));
        Assert.Equal(2, vm.Fixas.Count);
        Assert.Equal(6, vm.Barras.Count);
        Assert.DoesNotContain("••••", vm.SaldoTotal);

        Capturador.Rodar(() => vm.OcultarValores = true);
        await Task.Delay(1200);
        Assert.Contains("••••", vm.SaldoTotal);
        Capturador.Rodar(() => vm.OcultarValores = false);
        await Task.Delay(1200);

        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);
        Capturador.Rodar(() => vm.Selecionar(vm.Cartoes.First(c => c.Nome == "Itaú Black").Chave));
        await Task.Delay(800);
        Capturador.Desenhar(() => new CarteiraView { DataContext = vm }, Path.Combine(saida, "carteira-itau.png"), 1300, 1050);
        Capturador.Rodar(() => vm.Selecionar(vm.Cartoes.First(c => c.Nome == "Nubank PJ").Chave));
        await Task.Delay(800);
        Capturador.Desenhar(() => new CarteiraView { DataContext = vm }, Path.Combine(saida, "carteira-nubank.png"), 1300, 1050);
        foreach (var aba in new[] { 0, 2, 3 })
        {
            var i = aba;
            Capturador.Rodar(() => vm.Aba = i);
            Capturador.Desenhar(() => new CarteiraView { DataContext = vm }, Path.Combine(saida, $"carteira-{i}.png"), 1300, i == 0 ? 1050 : 720);
        }
    }

    private sealed class ProtetorDeTeste : NexusLS.Core.Sincronizacao.Firebase.IProtetorSegredo
    {
        public string Proteger(string t) => "PROT:" + new string(t.Reverse().ToArray());
        public string? Desproteger(string p) => p.StartsWith("PROT:") ? new string(p[5..].Reverse().ToArray()) : null;
    }
}
