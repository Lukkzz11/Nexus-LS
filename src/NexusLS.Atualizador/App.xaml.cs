using System.IO;
using System.Windows;
using NexusLS.Core.Diagnostico;

namespace NexusLS.Atualizador;

public partial class App : Application
{
    public App()
    {
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            RegistroDeLog.Erro("Hub: falha não tratada.", e.ExceptionObject as Exception);
        };

        DispatcherUnhandledException += (s, e) =>
        {
            RegistroDeLog.Erro("Hub: falha na interface.", e.Exception);
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        // Guarda a última resposta do GitHub em disco: pergunta "mudou?" (não gasta o limite por hora) e usa a cópia se o limite estourar.
        NexusLS.Core.Atualizacao.FonteGitHub.PastaPadraoDoCache = Path.Combine(NexusLS.Core.Data.PastasDoUsuario.LocalAppData, "NexusLS", "cache-releases");
        global::NexusLS.Aparencia.AjusteDeTela.Ligar(); // tela se ajusta ao monitor (8.32)
        base.OnStartup(e);
        GerenciadorDeTema.IniciarDasPreferencias();

        var idxAnimacoes = Array.FindIndex(e.Args, a => a.Equals("--capturar-animacoes", StringComparison.OrdinalIgnoreCase));
        if (idxAnimacoes >= 0)
        {
            var pasta = idxAnimacoes < e.Args.Length - 1 ? e.Args[idxAnimacoes + 1] : Path.Combine(Path.GetTempPath(), "NexusHubAnimacoes");
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Dispatcher.InvokeAsync(async () =>
            {
                try { await EfeitosHub.SalvarQuadrosAsync(pasta); }
                catch (Exception ex) { RegistroDeLog.Erro("Hub: falha ao gerar os quadros das animações.", ex); }
                Shutdown(0);
            });
            return;
        }

        var idxAbertura = Array.FindIndex(e.Args, a => a.Equals("--capturar-abertura", StringComparison.OrdinalIgnoreCase));
        if (idxAbertura >= 0)
        {
            try
            {
                var pasta = idxAbertura < e.Args.Length - 1 ? e.Args[idxAbertura + 1] : Path.Combine(Path.GetTempPath(), "NexusHubAbertura");
                AberturaHub.SalvarQuadros(pasta);
            }
            catch (Exception ex)
            {
                RegistroDeLog.Erro("Hub: falha ao gerar os quadros da abertura.", ex);
            }
            Shutdown(0);
            return;
        }

        if (e.Args.Any(a => a.Equals("--capturar-prints", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var idx = Array.FindIndex(e.Args, a => a.Equals("--capturar-prints", StringComparison.OrdinalIgnoreCase));
                var pastaDestino = (idx >= 0 && idx < e.Args.Length - 1 && !e.Args[idx + 1].StartsWith("-"))
                    ? e.Args[idx + 1]
                    : @"C:\Users\Lucas Emanuel\Desktop\Prints_Nexus";

                var win = new MainWindow();
                win.CapturarPrintsHub(pastaDestino);
            }
            catch (Exception ex)
            {
                RegistroDeLog.Erro("Hub: falha ao gerar os prints.", ex);
            }
            Shutdown(0);
            return;
        }

        // Um Hub só: abrir de novo traz o que já está aberto. Espera um pouco porque, ao se atualizar,
        // o Hub novo abre enquanto o antigo ainda fecha.
        _instancia = InstanciaUnica.Assumir("NexusHub", TimeSpan.FromSeconds(10));
        if (_instancia is null) { Shutdown(0); return; }
        // Abriu de novo (atalho, menu Iniciar): mostra o Hub, mesmo que esteja escondido na bandeja.
        _instancia.AoSerChamado(() => Dispatcher.BeginInvoke(() => (MainWindow as MainWindow)?.MostrarDaBandeja()));

        new MainWindow().Show();
    }

    private static InstanciaUnica? _instancia;

    /// <summary>Solta a vez de "um Hub só" (usado ao reiniciar para atualizar o próprio Hub).</summary>
    public static void LiberarInstancia()
    {
        try { _instancia?.Dispose(); _instancia = null; } catch (Exception) { }
    }
}
