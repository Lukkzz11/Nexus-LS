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
        base.OnStartup(e);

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

        new MainWindow().Show();
    }
}
