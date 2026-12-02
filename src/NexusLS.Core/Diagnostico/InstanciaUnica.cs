using System.Runtime.InteropServices;

namespace NexusLS.Core.Diagnostico;

/// <summary>
/// Um app Nexus aberto uma vez só por usuário do Windows. Quem abre de novo não cria outra janela:
/// chama a que já existe para a frente e fecha.
/// </summary>
public sealed class InstanciaUnica : IDisposable
{
    private readonly Mutex _trava;
    private readonly EventWaitHandle _chamado;
    private RegisteredWaitHandle? _espera;

    private InstanciaUnica(Mutex trava, EventWaitHandle chamado)
    {
        _trava = trava;
        _chamado = chamado;
    }

    /// <summary>
    /// Tenta ficar com a vez de <paramref name="nome"/>. Se outro já está aberto, chama a janela dele e
    /// espera até <paramref name="espera"/> (numa atualização o programa novo abre enquanto o antigo ainda fecha).
    /// Devolve nulo quando o outro continua aberto: aí este processo deve só sair.
    /// </summary>
    /// <param name="nomeDaTrava">Nome completo da trava (ex.: Local\NexusLS.InstanciaUnica), para manter o de versões antigas.</param>
    public static InstanciaUnica? Assumir(string nome, TimeSpan espera, string? nomeDaTrava = null)
    {
        var trava = new Mutex(false, nomeDaTrava ?? $@"Local\{nome}.InstanciaUnica");
        var chamado = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{nome}.Chamar");
        try
        {
            if (trava.WaitOne(0)) return new InstanciaUnica(trava, chamado);

            // Já está aberto: entrega a vez de ficar na frente e chama a janela existente.
            AllowSetForegroundWindow(-1);
            chamado.Set();
            if (trava.WaitOne(espera)) return new InstanciaUnica(trava, chamado);
        }
        catch (AbandonedMutexException)
        {
            return new InstanciaUnica(trava, chamado); // o anterior caiu sem soltar a trava
        }

        trava.Dispose();
        chamado.Dispose();
        return null;
    }

    /// <summary>Quando alguém tentar abrir o app de novo, <paramref name="aoSerChamado"/> roda (fora da thread da tela).</summary>
    public void AoSerChamado(Action aoSerChamado)
    {
        _espera?.Unregister(null);
        _espera = ThreadPool.RegisterWaitForSingleObject(_chamado, (_, _) => aoSerChamado(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <summary>Traz a janela para a frente, restaurando se estiver minimizada.</summary>
    public static void TrazerParaFrente(IntPtr janela)
    {
        if (janela == IntPtr.Zero) return;
        if (IsIconic(janela)) ShowWindow(janela, 9); // SW_RESTORE
        SetForegroundWindow(janela);
    }

    public void Dispose()
    {
        _espera?.Unregister(null);
        try { _trava.ReleaseMutex(); } catch (ApplicationException) { /* já solta ou de outra thread */ }
        _trava.Dispose();
        _chamado.Dispose();
    }

    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processo);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr janela);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr janela);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr janela, int comando);
}
