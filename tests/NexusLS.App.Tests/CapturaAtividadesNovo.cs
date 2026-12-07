using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class CapturaAtividadesNovo : IDisposable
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
    public async Task Gera_atividades()
    {
        var saida = Saida();
        if (saida is null) return;

        var hoje = new DateTime(2026, 12, 7, 14, 30, 0);
        await using (var db = _banco.CriarContexto())
        {
            AtividadeService.Registrar(db, TipoAtividade.VendaCancelada, "Cancelou a venda 1042: cliente trocou forma de pagamento", null, "Lucas Silva", hoje.AddHours(-1));
            AtividadeService.Registrar(db, TipoAtividade.PedidoCancelado, "Cancelou o pedido 18: cliente desistiu", null, "Carla Mendes", hoje.AddHours(-3));
            AtividadeService.Registrar(db, TipoAtividade.CompraCancelada, "Cancelou a compra nº 8: nota emitida errada", null, "Rafael Costa", hoje.AddDays(-1));
            await db.SaveChangesAsync();
        }

        AtividadesViewModel? vm = null;
        Capturador.Rodar(() => vm = new AtividadesViewModel(new AtividadeService(_banco.Fabrica), hoje));
        await vm!.Carregamento;

        AtividadesView Tela() => new() { DataContext = vm };

        Capturador.Desenhar(Tela, Path.Combine(saida, "atividades-claro.png"), 1500, 820);

        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try
        {
            Capturador.Desenhar(Tela, Path.Combine(saida, "atividades-escuro.png"), 1500, 820);
        }
        finally
        {
            Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false));
        }
    }
}
