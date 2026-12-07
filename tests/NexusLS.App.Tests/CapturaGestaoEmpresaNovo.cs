using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Seguranca;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class CapturaGestaoEmpresaNovo : IDisposable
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

    [Fact]
    public async Task Gera_gestao_empresa()
    {
        var saida = Saida();
        if (saida is null) return;

        var hoje = new DateTime(2026, 12, 7, 10, 0, 0);
        var rel = new RelatorioFinanceiroService(_banco.Fabrica);
        var cfg = new ConfiguracaoSeguranca { LojaNome = "Life Surf · Loja 1", LojaId = "loja-01-santos" };

        LojasViewModel? lojasVm = null;
        GestaoEmpresaViewModel? vm = null;
        Capturador.Rodar(() =>
        {
            lojasVm = new LojasViewModel(rel, () => cfg, () => hoje, () => true);
            vm = new GestaoEmpresaViewModel(lojasVm, null);
        });
        await lojasVm!.Carregamento;

        GestaoEmpresaView Tela() => new() { DataContext = vm };
        Capturador.Desenhar(Tela, Path.Combine(saida, "empresa-claro.png"), 1500, 820);

        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try
        {
            Capturador.Desenhar(Tela, Path.Combine(saida, "empresa-escuro.png"), 1500, 820);
        }
        finally
        {
            Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false));
        }
    }
}
