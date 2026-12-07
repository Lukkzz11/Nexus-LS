using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class CapturaMeuDiaNovo : IDisposable
{
    private readonly BancoDeTeste _banco = new();

    public void Dispose() => _banco.Dispose();

    private static string? Saida()
    {
        var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(dir)) return null;
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static async Task AteAsync(Func<bool> condicao)
    {
        for (var i = 0; i < 60 && !condicao(); i++) await Task.Delay(50);
    }

    [Fact]
    public async Task Gera_meu_dia()
    {
        var saida = Saida();
        if (saida is null) return;

        var hoje = new DateTime(2026, 12, 7, 10, 0, 0);
        var agenda = new AgendaService(_banco.Fabrica);
        await agenda.CriarAsync(new DadosCompromisso("Conferir entrega Malhas Sul", hoje.Date.AddHours(10), null, false));
        var produtos = new ProdutoService(_banco.Fabrica);
        await produtos.CadastrarAsync(new DadosProduto("Camiseta Surf Azul", null, 8990, 3000, 10), 2);

        var sec = new SecretariaService(_banco.Fabrica, () => hoje);
        var fin = new FinanceiroService(_banco.Fabrica, () => hoje);
        await fin.CriarAsync(new DadosLancamento(TipoLancamento.Despesa, "Aluguel loja centro", 240000, hoje.Date, "Aluguel", "Imobiliária Central"));
        await fin.CriarAsync(new DadosLancamento(TipoLancamento.Despesa, "Boleto Malhas Sul", 125000, hoje.Date.AddDays(-2), "Fornecedores", "Malhas Sul"));
        await fin.CriarAsync(new DadosLancamento(TipoLancamento.Receita, "Repasse cartão", 185000, hoje.Date.AddDays(3), "Serviços", "Stone"));

        SecretariaViewModel? vm = null;
        Capturador.Rodar(() => vm = new SecretariaViewModel(
            sec, fin,
            () => Task.FromResult(485000L),
            () => Task.FromResult("Loja Centro"),
            verFinanceiro: true,
            verClientes: true,
            hoje: () => hoje));
        await vm!.Carregamento;
        await AteAsync(() => vm.Dias.Count > 0 && vm.Tarefas.Count > 0);

        SecretariaView Tela() => new() { DataContext = vm };
        Capturador.Desenhar(Tela, Path.Combine(saida, "meu-dia-claro.png"), 1500, 860);

        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try
        {
            Capturador.Desenhar(Tela, Path.Combine(saida, "meu-dia-escuro.png"), 1500, 860);
        }
        finally
        {
            Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false));
        }
    }
}
