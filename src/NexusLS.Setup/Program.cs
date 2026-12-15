using System.Diagnostics;
using System.IO;
using System.Windows;

namespace NexusLS.Setup;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var op = OpcoesSetup.Ler(args);
        if (op.Desinstalar)
        {
            var script = Path.Combine(op.Pasta, "Desinstalar-Nexus.ps1");
            if (File.Exists(script))
            {
                Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"") { UseShellExecute = true });
            }
            return 0;
        }

        if (op.Silencioso)
        {
            try
            {
                new Instalador(op).InstalarAsync(new Progress<(double, string)>()).GetAwaiter().GetResult();
                return 0;
            }
            catch (Exception e)
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "nexus-setup-erro.txt"), e.ToString());
                return 1;
            }
        }

        var idxConclusao = Array.FindIndex(args, a => a.Equals("--capturar-conclusao", StringComparison.OrdinalIgnoreCase));
        if (idxConclusao >= 0)
        {
            try
            {
                _ = new Application();
                global::NexusLS.Aparencia.AjusteDeTela.Ligar();
                var pasta = idxConclusao < args.Length - 1 ? args[idxConclusao + 1] : Path.Combine(Path.GetTempPath(), "NexusSetupConclusao");
                new JanelaSetup(op).CapturarConclusao(pasta);
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "nexus-setup-fatal.txt"), ex.ToString());
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--capturar-prints", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var appQuick = new Application();
                global::NexusLS.Aparencia.AjusteDeTela.Ligar();
                var idx = Array.FindIndex(args, a => a.Equals("--capturar-prints", StringComparison.OrdinalIgnoreCase));
                var pastaDestino = (idx >= 0 && idx < args.Length - 1 && !args[idx + 1].StartsWith("-"))
                    ? args[idx + 1]
                    : @"C:\Users\Lucas Emanuel\Desktop\Prints_Nexus";

                var win = new JanelaSetup(op);
                win.CapturarPrintsPassos(pastaDestino);
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "nexus-setup-fatal.txt"), ex.ToString());
                return 1;
            }
        }

        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            var msg = e.ExceptionObject?.ToString() ?? "Erro fatal desconhecido";
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Erro fatal no instalador: " + msg);
            try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "nexus-setup-fatal.txt"), msg); } catch { /* último recurso: não impedir o aviso */ }
            MessageBox.Show(msg, "Erro Fatal do Instalador", MessageBoxButton.OK, MessageBoxImage.Error);
        };

        var app = new Application();

        global::NexusLS.Aparencia.AjusteDeTela.Ligar();
        app.DispatcherUnhandledException += (s, e) =>
        {
            e.Handled = true;
            var msg = e.Exception.ToString();
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Erro na interface do instalador", e.Exception);
            try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "nexus-setup-fatal.txt"), msg); } catch { /* último recurso: não impedir o aviso */ }
            MessageBox.Show(msg, "Erro na Interface do Instalador", MessageBoxButton.OK, MessageBoxImage.Error);
        };

        return app.Run(new JanelaSetup(op));
    }
}
