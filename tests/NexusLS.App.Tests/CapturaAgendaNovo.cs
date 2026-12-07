using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class CapturaAgendaNovo : IDisposable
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
    public async Task Gera_agenda()
    {
        var saida = Saida();
        if (saida is null) return;

        var hoje = new DateTime(2026, 12, 7, 9, 0, 0);
        var agenda = new AgendaService(_banco.Fabrica);
        await agenda.CriarAsync(new DadosCompromisso("Receber malhas da Malhas Sul", hoje.Date.AddHours(10), hoje.Date.AddHours(11), false, "NF 4412 · conferir cores"));
        await agenda.CriarAsync(new DadosCompromisso("Reunião vitrine de verão", hoje.Date.AddHours(15), null, false, "Separar coleção surf"));
        await agenda.CriarAsync(new DadosCompromisso("Inventário do estoque", hoje.Date.AddDays(2), null, true, "Contagem mensal"));

        AgendaViewModel? vm = null;
        Capturador.Rodar(() => vm = new AgendaViewModel(agenda, () => hoje));
        await AteAsync(() => vm!.Compromissos.Count == 2);

        AgendaView Tela() => new() { DataContext = vm };
        Capturador.Desenhar(Tela, Path.Combine(saida, "agenda-claro.png"), 1500, 820);

        Capturador.Rodar(() => vm!.AbrirNovoCommand.Execute(null));
        Capturador.Desenhar(Tela, Path.Combine(saida, "agenda-modal.png"), 1500, 820);

        Capturador.Rodar(() =>
        {
            vm!.FecharModalCommand.Execute(null);
            NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true);
        });
        try
        {
            Capturador.Desenhar(Tela, Path.Combine(saida, "agenda-escuro.png"), 1500, 820);
        }
        finally
        {
            Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false));
        }
    }
}
