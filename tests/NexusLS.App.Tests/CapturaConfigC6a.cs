using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class CapturaConfigC6a : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "cfg-c6a-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _banco.Dispose();
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, true);
    }

    [Fact]
    public void Gera_configuracoes_loja_vendas()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);
        Directory.CreateDirectory(_pasta);

        var config = new ConfiguracaoService(_banco.Fabrica);
        var cupons = new CupomService(_banco.Fabrica, config, new ImpressoraDeMentira());
        var vm = new ConfiguracoesViewModel(config, cupons);
        vm.UsarPreferencias(new PreferenciasStore(Path.Combine(_pasta, "pref.json")), _ => { }, () => "Licença válida", _pasta);
        vm.TituloComputador = "Este computador: 8 núcleos · 8 GB ou mais de memória";
        vm.DescricaoComputador = "Computador: 8 núcleos, 16 GB, vídeo com aceleração → completo";

        var paginas = new[] { "loja", "impressora", "documentos", "aparencia", "vendas", "parametros", "caixa", "crediario", "comissoes", "estoque", "fiscal" };
        void Tudo(string suf)
        {
            foreach (var p in paginas)
                Capturador.Desenhar(() => { var v = new ConfiguracoesView { DataContext = vm }; v.Ir(p); return v; }, Path.Combine(saida, $"cfg-c6a-{p}-{suf}.png"), 1440, 860);
        }
        Tudo("claro");
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { Tudo("escuro"); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
    }
}
