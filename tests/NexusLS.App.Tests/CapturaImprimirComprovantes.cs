using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>Capturas da caixa "Imprimir comprovantes" (Configurações › Impressora). Só desenham com NEXUSLS_PRINTS.</summary>
public sealed class CapturaImprimirComprovantes : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    public void Dispose() => _banco.Dispose();

    [Fact]
    public void Gera_impressora_imprimir_comprovantes()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);

        var config = new ConfiguracaoService(_banco.Fabrica);
        var cupons = new CupomService(_banco.Fabrica, config, new ImpressoraDeMentira());
        var vm = new ConfiguracoesViewModel(config, cupons);

        void Capturar(string nome)
        {
            Capturador.Desenhar(() =>
            {
                var v = new ConfiguracoesView { DataContext = vm };
                v.Ir("impressora");
                return v;
            }, Path.Combine(saida, nome), 1440, 860);
        }

        Capturar("impressora-marcada-claro.png");
        vm.ImprimirComprovantes = false;
        Capturar("impressora-desmarcada-claro.png");
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { Capturar("impressora-desmarcada-escuro.png"); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
    }
}
