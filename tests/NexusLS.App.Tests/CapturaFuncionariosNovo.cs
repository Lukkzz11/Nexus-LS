using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class CapturaFuncionariosNovo : IDisposable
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
    public async Task Gera_funcionarios()
    {
        var saida = Saida();
        if (saida is null) return;

        var serv = new FuncionarioService(_banco.Fabrica);
        await serv.CriarPrimeiroAdministradorAsync("Lucas Silva", "1234");
        await serv.CadastrarAsync(new DadosFuncionario("Carla Mendes", PerfilFuncionario.Gerente, default, "Gerente", "(13) 99999-1111"), "2222");
        await serv.CadastrarAsync(new DadosFuncionario("Rafael Costa", PerfilFuncionario.Vendedor, default, "Vendedor", "(13) 98888-2222"), "3333");

        FuncionariosViewModel? vm = null;
        Capturador.Rodar(() => vm = new FuncionariosViewModel(serv, () => Task.FromResult(new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) { ["Carla Mendes"] = 482_590, ["Rafael Costa"] = 1_215_040 })));
        await vm!.Carregamento;

        FuncionariosView Tela() => new() { DataContext = vm };
        Capturador.Desenhar(Tela, Path.Combine(saida, "funcionarios-claro.png"), 1500, 860);

        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try
        {
            Capturador.Desenhar(Tela, Path.Combine(saida, "funcionarios-escuro.png"), 1500, 860);
        }
        finally
        {
            Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false));
        }
    }
}
