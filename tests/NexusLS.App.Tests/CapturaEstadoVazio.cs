using System.IO;
using NexusLS.App.Aparencia;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>
/// Desenha as telas vazias com ilustração (Estoque sem produto e Caixa sem fechamento) no tema claro e no escuro.
/// Só roda com NEXUSLS_PRINTS apontando para uma pasta.
/// </summary>
public sealed class CapturaEstadoVazio : IDisposable
{
    private readonly BancoDeTeste _banco = new();

    public void Dispose()
    {
        Capturador.Rodar(() => GerenciadorDeTema.Aplicar(false));
        _banco.Dispose();
    }

    [Fact]
    public async Task Gera_as_telas_vazias()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);

        var estoque = new EstoqueLojaViewModel(new ProdutoService(_banco.Fabrica), new EstoqueService(_banco.Fabrica));
        var cupons = new CupomService(_banco.Fabrica, new ConfiguracaoService(_banco.Fabrica), new ImpressoraDeMentira());
        var servicoCaixa = new CaixaService(_banco.Fabrica);
        VendasViewModel? caixa = null;
        Capturador.Rodar(() => caixa = new VendasViewModel(new VendaService(_banco.Fabrica), cupons, servicoCaixa,
            new FechamentoViewModel(servicoCaixa, new ConfiguracaoService(_banco.Fabrica))));
        for (var i = 0; i < 400 && caixa!.Fechamento!.Cabecalho.Length == 0; i++) await Task.Delay(10);

        foreach (var escuro in new[] { false, true })
        {
            Capturador.Rodar(() => GerenciadorDeTema.Aplicar(escuro));
            var s = escuro ? "escuro" : "claro";
            Capturador.SalvarEstoque(estoque, Path.Combine(saida, $"vazio-estoque-{s}.png"), 0);
            Capturador.Desenhar(() => new VendasView { DataContext = caixa }, Path.Combine(saida, $"vazio-caixa-{s}.png"), 1400, 820,
                tela => ((System.Windows.Controls.TabControl)((VendasView)tela).FindName("Abas")).SelectedIndex = 1);
        }
    }
}
