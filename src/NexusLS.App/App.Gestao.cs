using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using NexusLS.App.ViewModels;

namespace NexusLS.App;

/// <summary>
/// A Gestão como app à parte: é o mesmo arquivo e o mesmo banco, aberto com --gestao em outro processo, com janela e
/// ícone próprios na barra de tarefas. Pode ficar aberta junto com o balcão; fechou a janela, o processo termina.
/// </summary>
public partial class App
{
    private const string NomeDoBalcao = @"Local\NexusLS.InstanciaUnica";
    // Existe enquanto a Gestão está aberta; sinalizar traz a janela dela para a frente.
    private const string NomeDaGestao = @"Local\NexusLS.AbrirGestao";
    private static EventWaitHandle? _gestaoAberta;

    /// <summary>Este processo é o app de Gestão.</summary>
    public static bool EhGestao { get; private set; }

    /// <summary>Modo Simulação (8.11): o programa está rodando numa cópia temporária dos dados; nada é salvo de verdade.</summary>
    public static bool EmSimulacao { get; private set; }
    private static string? _raizSimulacao;

    public static bool PediuSimulacao(IEnumerable<string> args) =>
        args.Any(a => (a ?? "").Trim().Trim('"').Equals("--simulacao", StringComparison.OrdinalIgnoreCase));

    /// <summary>Abre o Nexus em modo Simulação, num processo à parte (o Nexus de verdade continua como está).</summary>
    public static void IniciarSimulacao()
    {
        try
        {
            if (Environment.ProcessPath is not { } exe) return;
            AllowSetForegroundWindow(-1);
            Process.Start(new ProcessStartInfo(exe, "--simulacao")
            {
                UseShellExecute = false,
                WorkingDirectory = System.IO.Path.GetDirectoryName(exe)!
            });
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Falha ao abrir a simulação.", ex);
            CaixaDeMensagem.Mostrar("Não foi possível abrir a simulação: " + ex.Message, "Nexus", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>Reconhece --gestao (com ou sem acento, maiúsculas ou /gestao) nos argumentos recebidos.</summary>
    public static bool PediuGestao(IEnumerable<string> args)
    {
        foreach (var bruto in args)
        {
            var limpo = (bruto ?? "").Trim().Trim('"');
            if (limpo.Equals("--gestao", StringComparison.OrdinalIgnoreCase) ||
                limpo.Equals("--gestão", StringComparison.OrdinalIgnoreCase) ||
                limpo.Equals("/gestao", StringComparison.OrdinalIgnoreCase) ||
                limpo.Equals("/gestão", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processo);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string id);

    private static void TrazerParaFrente(Window janela)
    {
        if (janela.WindowState == WindowState.Minimized) janela.WindowState = WindowState.Maximized;
        // Pulso de Topmost + SetForegroundWindow garante que a janela venha para a frente mesmo atrás do Hub ou do balcão.
        var eraTopo = janela.Topmost;
        janela.Topmost = true;
        janela.Topmost = eraTopo;
        var hwnd = new System.Windows.Interop.WindowInteropHelper(janela).Handle;
        if (hwnd != IntPtr.Zero) SetForegroundWindow(hwnd);
        janela.Activate();
        janela.Focus();
    }

    /// <summary>Fica com a vez de ser a Gestão. Se já há uma aberta, só a chama para a frente e devolve falso.</summary>
    private static bool ReservarGestao()
    {
        _gestaoAberta = new EventWaitHandle(false, EventResetMode.AutoReset, NomeDaGestao, out var nova);
        if (!nova)
        {
            AllowSetForegroundWindow(-1); // quem acabou de ser clicado entrega a vez para a outra janela
            _gestaoAberta.Set();
            return false;
        }
        SetCurrentProcessExplicitAppUserModelID("NexusLS.Gestao"); // não se junta ao Nexus na barra de tarefas
        return true;
    }

    /// <summary>Atalho de dentro do Nexus: abre o app de Gestão (ou traz o que já está aberto).</summary>
    public static void IniciarAppDaGestao()
    {
        try
        {
            if (Environment.ProcessPath is not { } exe) return;
            AllowSetForegroundWindow(-1);
            Process.Start(new ProcessStartInfo(exe, "--gestao")
            {
                UseShellExecute = false,
                WorkingDirectory = System.IO.Path.GetDirectoryName(exe)!
            });
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Falha ao abrir a Gestão.", ex);
            CaixaDeMensagem.Mostrar("Não foi possível abrir a Gestão: " + ex.Message, "Nexus", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static bool BalcaoAberto()
    {
        if (!Mutex.TryOpenExisting(NomeDoBalcao, out var balcao)) return false;
        balcao.Dispose();
        return true;
    }

    private static bool GestaoAberta()
    {
        if (!EventWaitHandle.TryOpenExisting(NomeDaGestao, out var gestao)) return false;
        gestao.Dispose();
        return true;
    }

    /// <summary>Nome da outra parte do Nexus que está aberta (para o aviso de restaurar backup), ou nulo.</summary>
    private static string? OutraParte() =>
        EhGestao ? (BalcaoAberto() ? "o Nexus (balcão)" : null) : (GestaoAberta() ? "a Gestão" : null);

    /// <summary>Antes de reiniciar (restaurar backup), solta a vez para o processo novo poder assumi-la.</summary>
    public static void LiberarGestao()
    {
        _gestaoAberta?.Dispose();
        _gestaoAberta = null;
    }

    private void AbrirBalcao()
    {
        var janela = new MainWindow();
        MainWindow = janela;
        janela.Show();
    }

    private async void AbrirAGestao()
    {
        var relogio = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        RegisteredWaitHandle? espera = null;
        try
        {
            if (_gestaoAberta is not null)
                espera = ThreadPool.RegisterWaitForSingleObject(_gestaoAberta, (_, _) => Dispatcher.BeginInvoke(() =>
                {
                    if (Windows.OfType<Window>().LastOrDefault(w => w.IsVisible) is not { } janela) return;
                    TrazerParaFrente(janela);
                }), null, Timeout.Infinite, executeOnlyOnce: false);

            Seguranca.Sessao.DefinirLoginAtivo(await Task.Run(() => Servicos.Funcionarios.ExigeLoginAsync()));

            var vm = new MainViewModel(Servicos);
            vm.AtualizarLicenca();
            vm.AoDetectarLicencaInvalidaNaNuvem = mensagem => Dispatcher.Invoke(() =>
            {
                CaixaDeMensagem.Mostrar($"Atenção: {mensagem}\n\nAbra o Nexus Hub para regularizar a licença.", "Licença Nexus LS",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                FecharGestao();
            });

            // Parada além do tempo configurado: a Gestão fecha sozinha.
            var ultimaAtividade = DateTime.Now;
            System.Windows.Input.InputManager.Current.PreProcessInput += (_, e) =>
            {
                if (e.StagingItem.Input is System.Windows.Input.MouseEventArgs or System.Windows.Input.KeyboardEventArgs)
                    ultimaAtividade = DateTime.Now;
            };
            relogio.Tick += (_, _) =>
            {
                if (Seguranca.Sessao.LoginAtivo &&
                    NexusLS.Core.Seguranca.RegrasSeguranca.Ocioso(ultimaAtividade, DateTime.Now, Servicos.Seguranca.Carregar().MinutosInatividade))
                    FecharGestao();
            };
            relogio.Start();

            _ = Dispatcher.BeginInvoke(async () => await vm.VerificarLicencaNuvemAsync(), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Views.GestaoWindow.Abrir(Servicos, null, ItemMenu.Secretaria, vm.Zoom, z => vm.Zoom = z, () => vm.LicencaTexto);
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Erro("Falha ao abrir a Gestão.", ex);
            CaixaDeMensagem.Mostrar("Não foi possível abrir a Gestão: " + ex.Message, "Nexus", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            relogio.Stop();
            espera?.Unregister(null);
        }

        Shutdown();
    }

    private void FecharGestao()
    {
        foreach (var janela in Windows.OfType<Views.GestaoWindow>().ToList()) janela.Close();
    }
}
