using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Escaneamento;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>Comprovantes no ViewModel (pastas, busca, exclusão) e prints da tela e do QR (só com NEXUSLS_PRINTS).</summary>
public sealed class CapturaComprovantes : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task Pastas_busca_e_exclusao_funcionam_e_geram_prints()
    {
        var svc = new ComprovanteService(_banco.Fabrica);
        await svc.AdicionarAsync("Conta de luz dezembro", "Boletos", new DateTime(2026, 12, 5), 18990, "luz.pdf", new byte[] { 1, 2, 3 }, "Conta a pagar", "Luz");
        await svc.AdicionarAsync("NF Tecidos Silva", "Notas fiscais", new DateTime(2026, 12, 9), 245000, "nf.pdf", new byte[] { 1 }, "Fornecedor", "Tecidos Silva");
        await svc.AdicionarAsync("Contrato aluguel", "Contratos", new DateTime(2026, 1, 3), null, "contrato.pdf", new byte[] { 1 });

        ComprovantesViewModel? vm = null;
        var confirmou = true;
        Capturador.Rodar(() => vm = new ComprovantesViewModel(svc, _ => confirmou));
        await vm!.Carregamento;
        Assert.Equal(3, vm.Itens.Count);
        Assert.Equal(9, vm.Pastas.Count);   // Todos + as 8 pastas prontas
        Capturador.Rodar(() => vm.PastaAtual = vm.Pastas.First(p => p.Filtro == "Boletos"));
        await Task.Delay(400);
        Assert.Single(vm.Itens);
        Capturador.Rodar(() => { vm.PastaAtual = vm.Pastas[0]; vm.Busca = "tecidos"; });
        await Task.Delay(400);
        Assert.Single(vm.Itens);
        Capturador.Rodar(() => vm.Busca = "");
        await Task.Delay(400);

        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (!string.IsNullOrWhiteSpace(saida))
        {
            Directory.CreateDirectory(saida);
            Capturador.Desenhar(() => new ComprovantesView { DataContext = vm }, Path.Combine(saida, "comprovantes.png"), 1300, 700);
            Capturador.DesenharJanela(() => new EscanearCelularWindow("Comprovante · Boletos", new ServidorEscaneamento("x", token: "k7m2q9xa")), Path.Combine(saida, "escanear-qr.png"), 480, 640);
        }

        Capturador.Rodar(() => vm.ExcluirCommand.Execute(vm.Itens[0]));
        await Task.Delay(600);
        Assert.Equal(2, vm.Itens.Count);
    }
}
