using System.IO;
using System.Net.Http;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Google;
using NexusLS.Core.Seguranca;
using NexusLS.Core.Services;
using NexusLS.Core.Sincronizacao.Firebase;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class CapturaConfigA9Novo : IDisposable
{
    private sealed class ProtetorFalso : IProtetorSegredo
    {
        public string Proteger(string t) => t;
        public string? Desproteger(string t) => t;
    }

    private readonly BancoDeTeste _banco = new();
    private readonly string _pastaTmp = Path.Combine(Path.GetTempPath(), "cfg-a9-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _banco.Dispose();
        if (Directory.Exists(_pastaTmp)) Directory.Delete(_pastaTmp, true);
    }

    private static string? Saida()
    {
        var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(dir)) return null;
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void Gera_configuracoes_a9()
    {
        var saida = Saida();
        if (saida is null) return;

        Directory.CreateDirectory(_pastaTmp);
        var config = new ConfiguracaoService(_banco.Fabrica);
        var cupons = new CupomService(_banco.Fabrica, config, new ImpressoraDeMentira());
        var limpar = new LimparDadosViewModel(new LimpezaService(_banco.Fabrica, () => Task.FromResult("backup-teste.zip")), () => true, _ => false, () => { });
        var vm = new ConfiguracoesViewModel(config, cupons, limparDados: limpar);

        var prefStore = new PreferenciasStore(Path.Combine(_pastaTmp, "pref.json"));
        vm.UsarPreferencias(prefStore, _ => { }, () => "Licença válida · Life Surf (até 06/11/2027)", _pastaTmp);

        var segStore = new ConfiguracaoSegurancaStore(Path.Combine(_pastaTmp, "seg.json"));
        vm.UsarSeguranca(segStore);
        vm.UsarNotificacoes();
        vm.UsarComunicacao();

        var contador = new PacoteContador(_banco.Fabrica);
        vm.UsarIntegracoes(contador, () => new[]
        {
            ("Google Drive (backup e agenda)", "Ainda não configurado."),
            ("Nuvem Firebase (catálogo e sincronização)", "Configurada."),
            ("Mercado Pago (Pix)", "Ativo.")
        });

        var gs = new GoogleStore(Path.Combine(_pastaTmp, "google.json"), new ProtetorFalso());
        var ga = new GoogleOAuth(new HttpClient(), gs);
        vm.UsarGoogle(new GoogleDriveBackup(gs, ga, new DriveRest(new HttpClient(), ga)), _ => { });

        var paginas = new[] { "lojas", "caixa", "crediario", "seguranca", "backup", "integracoes", "comunicacao", "dados", "sistema", "atalhos", "avisos" };

        void CapturarTudo(string sufixo)
        {
            foreach (var p in paginas)
            {
                Capturador.Desenhar(() =>
                {
                    var v = new ConfiguracoesView { DataContext = vm };
                    v.Ir(p);
                    return v;
                }, Path.Combine(saida, $"cfg-a9-{p}-{sufixo}.png"), 1440, p == "backup" ? 1900 : 860);
            }
        }

        CapturarTudo("claro");

        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try
        {
            CapturarTudo("escuro");
        }
        finally
        {
            Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false));
        }
    }
}
