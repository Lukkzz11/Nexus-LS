using NexusLS.Android.Dados;

namespace NexusLS.Android.Servicos;

/// <summary>
/// Mantém o app sempre conectado ao Firebase do ERP PDV Life:
/// - Ouve mudanças de rede (ConnectivityChanged) e reconecta na hora quando a internet volta;
/// - Reenvia vendas da fila offline automaticamente;
/// - Verifica novas vendas em ciclo leve (20s) para disparar notificações nativas no celular.
/// </summary>
public static class MonitorFirebaseContinuo
{
    private static CancellationTokenSource? _cts;
    private static bool _iniciado;
    private static bool _emExecucao;

    public static bool EstaOnline => Connectivity.Current.NetworkAccess == NetworkAccess.Internet;

    public static event Action<bool>? ConectividadeAlterada;
    public static event Action<string>? NovaNotificacao;

    public static void Iniciar()
    {
        if (_iniciado) return;
        _iniciado = true;

        NotificadorVendasAndroid.GarantirPermissaoECanal();
        Connectivity.Current.ConnectivityChanged += AoMudarRede;

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _ = Task.Run(() => LoopMonitoramentoAsync(ct), ct);
    }

    private static void AoMudarRede(object? sender, ConnectivityChangedEventArgs e)
    {
        var online = e.NetworkAccess == NetworkAccess.Internet;
        ConectividadeAlterada?.Invoke(online);
        if (online && NuvemDaLoja.Entrou)
            _ = SincronizarAgoraSilenciosoAsync();
    }

    private static async Task LoopMonitoramentoAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(20), ct);
                if (!NuvemDaLoja.Entrou || !EstaOnline) continue;
                await SincronizarAgoraSilenciosoAsync(ct);
            }
            catch (TaskCanceledException) { break; }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("MonitorFirebase: " + ex.Message);
            }
        }
    }

    public static async Task SincronizarAgoraSilenciosoAsync(CancellationToken ct = default)
    {
        if (_emExecucao || !NuvemDaLoja.Entrou || !EstaOnline) return;
        _emExecucao = true;
        try
        {
            var (reenviadas, _) = await FilaVendasOffline.ReenviarPendentesAsync();
            if (reenviadas > 0)
                NovaNotificacao?.Invoke($"{reenviadas} venda(s) offline enviada(s) automaticamente!");

            var res = await LeitorErpFirebase.SincronizarAgoraAsync(notificarNovas: AjustesApp.NotificarVendas, ct: ct);
            if (res.Sucesso && res.NovasVendas.Count > 0)
            {
                var ultima = res.NovasVendas[0];
                NovaNotificacao?.Invoke($"Nova venda: {DadosLocais.FormatarMoeda(ultima.Total)} ({ultima.FormaPagamento})");
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("MonitorFirebase sync: " + ex.Message);
        }
        finally
        {
            _emExecucao = false;
        }
    }
}
