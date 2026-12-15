using NexusLS.Core.Diagnostico;
using System.IO;
using System.Windows;
using NexusLS.Core.Atualizacao;

namespace NexusLS.BarTender;

public partial class App : Application
{
    /// <summary>Pasta de log do usuário; nunca dentro da pasta do código-fonte.</summary>
    public static string PastaLogs => Path.Combine(
        NexusLS.Core.Data.PastasDoUsuario.LocalAppData,
        "NexusLS",
        "logs");

    public static string LogFile => Path.Combine(PastaLogs, $"bartender-{DateTime.Now:yyyyMMdd}.log");

    public App() => CulturaBr.Aplicar();

    public static void Log(string msg)
    {
        try
        {
            Directory.CreateDirectory(PastaLogs);

            var arquivo = LogFile;
            var info = new FileInfo(arquivo);
            if (info.Exists && info.Length > 2_000_000)
            {
                var rotacionado = Path.Combine(PastaLogs, $"bartender-{DateTime.Now:yyyyMMdd-HHmmss}.log");
                File.Move(arquivo, rotacionado, overwrite: true);
            }

            File.AppendAllText(arquivo, $"[{DateTime.Now:HH:mm:ss.fff}] {msg}{Environment.NewLine}");
        }
        catch
        {
            // Log nunca pode derrubar o programa.
        }
    }

    public static void Log(Exception ex, string contexto)
    {
        Log($"[ERRO] {contexto}: {ex.GetType().Name} - {ex.Message}");
    }

    private static InstanciaUnica? _instancia;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Um BarTender só: abrir de novo traz o que já está aberto (e não cria outra janela).
        _instancia = InstanciaUnica.Assumir("NexusBarTender", TimeSpan.FromSeconds(10));
        if (_instancia is null) { Environment.Exit(0); return; } // ainda não abriu nada: só sai
        _instancia.AoSerChamado(() => Dispatcher.BeginInvoke(() =>
        {
            if (Windows.OfType<Window>().LastOrDefault(w => w.IsVisible) is not { } janela) return;
            janela.Activate();
            InstanciaUnica.TrazerParaFrente(new System.Windows.Interop.WindowInteropHelper(janela).Handle);
        }));

        global::NexusLS.Aparencia.AjusteDeTela.Ligar(); // tela se ajusta ao monitor (8.32)
        base.OnStartup(e);
        // Tema Claro / Escuro / Automático: o mesmo que o Nexus LS guardou neste computador.
        try
        {
            var preferencias = new NexusLS.Core.Services.PreferenciasStore(NexusLS.Core.Services.PreferenciasStore.CaminhoPadrao()).Carregar();
            // Tema e cores da empresa: os mesmos que o Nexus LS guardou neste computador.
            Aparencia.GerenciadorDeTema.Iniciar(NexusLS.Core.Services.RegrasDeTema.Ler(preferencias.Tema), preferencias.Cores);
        }
        catch (Exception erro) { RegistroDeLog.Falha("aplicar o tema", erro); }
        try { Aparencia.DesempenhoEtiquetas.Iniciar(); }   // mesma escolha de desempenho do Nexus LS e do Hub
        catch (Exception erro) { RegistroDeLog.Falha("aplicar o desempenho", erro); }
        Log($"OnStartup {VersaoPrograma.Atual()}");

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Log($"UnhandledException: {args.ExceptionObject}");
        };

        DispatcherUnhandledException += (_, args) =>
        {
            Log($"DispatcherUnhandledException: {args.Exception}");

            var continuar = false;
            try
            {
                continuar = Services.DialogoService.Instancia.Confirmar(
                    "O Nexus Etiquetas encontrou um erro inesperado.\n\n" +
                    $"Detalhe: {args.Exception.Message}\n\n" +
                    "Deseja continuar? Os dados que não foram salvos podem ser perdidos.\n" +
                    $"Se preferir, feche o programa e envie o log:\n{LogFile}",
                    "Nexus Etiquetas",
                    "Continuar",
                    "Fechar Programa");
            }
            catch (Exception erro)
            {
                // Se nem a mensagem abrir, cai no encerramento abaixo.
                RegistroDeLog.Falha("mostrar o erro inesperado", erro);
            }

            args.Handled = continuar;
            if (!args.Handled)
            {
                Shutdown(1);
            }
        };
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log($"OnExit com código {e.ApplicationExitCode}");
        base.OnExit(e);
    }
}
