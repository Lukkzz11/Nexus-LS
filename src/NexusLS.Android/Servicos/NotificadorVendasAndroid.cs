using NexusLS.Android.Dados;

namespace NexusLS.Android.Servicos;

/// <summary>
/// Dispara notificações nativas do Android quando uma nova venda chega do Nexus PC via Firebase.
/// Funciona em APK instalado por fora da Play Store (sem servidor FCM).
/// </summary>
public static class NotificadorVendasAndroid
{
    private const string CanalId = "nexus_vendas";
    private const string CanalNome = "Vendas do Nexus";
    private static bool _canalCriado;

    public static void GarantirPermissaoECanal()
    {
#if ANDROID
        CriarCanalSeNecessario();
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            var activity = Platform.CurrentActivity;
            if (activity is not null &&
                AndroidX.Core.Content.ContextCompat.CheckSelfPermission(activity, global::Android.Manifest.Permission.PostNotifications) != global::Android.Content.PM.Permission.Granted)
            {
                AndroidX.Core.App.ActivityCompat.RequestPermissions(activity, [global::Android.Manifest.Permission.PostNotifications], 9001);
            }
        }
#endif
    }

    public static void NotificarNovaVenda(VendaMobile venda)
    {
#if ANDROID
        try
        {
            CriarCanalSeNecessario();
            var ctx = global::Android.App.Application.Context;
            var launchIntent = ctx.PackageManager?.GetLaunchIntentForPackage(ctx.PackageName!);
            global::Android.App.PendingIntent? pendingIntent = null;
            if (launchIntent is not null)
            {
                launchIntent.AddFlags(global::Android.Content.ActivityFlags.ClearTop | global::Android.Content.ActivityFlags.SingleTop);
                var flags = OperatingSystem.IsAndroidVersionAtLeast(23)
                    ? global::Android.App.PendingIntentFlags.UpdateCurrent | global::Android.App.PendingIntentFlags.Immutable
                    : global::Android.App.PendingIntentFlags.UpdateCurrent;
                pendingIntent = global::Android.App.PendingIntent.GetActivity(ctx, venda.Id, launchIntent, flags);
            }

            var texto = $"#{venda.Id} · {DadosLocais.FormatarMoeda(venda.Total)} ({venda.FormaPagamento} · {venda.Cliente})";
            var builder = new AndroidX.Core.App.NotificationCompat.Builder(ctx, CanalId)
                .SetSmallIcon(global::Android.Resource.Drawable.IcDialogInfo)
                .SetContentTitle("Nova venda no Nexus!")
                .SetContentText(texto)
                .SetAutoCancel(true)
                .SetPriority((int)AndroidX.Core.App.NotificationCompat.PriorityHigh);

            if (pendingIntent is not null)
                builder.SetContentIntent(pendingIntent);

            var manager = AndroidX.Core.App.NotificationManagerCompat.From(ctx);
            manager?.Notify(venda.Id, builder.Build());
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Notificação: " + ex.Message);
        }
#endif
    }

    public static void NotificarEvento(string titulo, string mensagem, int id = 9100)
    {
        if (!AjustesApp.NotificarVendas) return;
#if ANDROID
        try
        {
            CriarCanalSeNecessario();
            var ctx = global::Android.App.Application.Context;
            var launchIntent = ctx.PackageManager?.GetLaunchIntentForPackage(ctx.PackageName!);
            global::Android.App.PendingIntent? pendingIntent = null;
            if (launchIntent is not null)
            {
                launchIntent.AddFlags(global::Android.Content.ActivityFlags.ClearTop | global::Android.Content.ActivityFlags.SingleTop);
                var flags = OperatingSystem.IsAndroidVersionAtLeast(23)
                    ? global::Android.App.PendingIntentFlags.UpdateCurrent | global::Android.App.PendingIntentFlags.Immutable
                    : global::Android.App.PendingIntentFlags.UpdateCurrent;
                pendingIntent = global::Android.App.PendingIntent.GetActivity(ctx, id, launchIntent, flags);
            }

            var builder = new AndroidX.Core.App.NotificationCompat.Builder(ctx, CanalId)
                .SetSmallIcon(global::Android.Resource.Drawable.IcDialogInfo)
                .SetContentTitle(titulo)
                .SetContentText(mensagem)
                .SetAutoCancel(true)
                .SetPriority((int)AndroidX.Core.App.NotificationCompat.PriorityHigh);

            if (pendingIntent is not null)
                builder.SetContentIntent(pendingIntent);

            var manager = AndroidX.Core.App.NotificationManagerCompat.From(ctx);
            manager?.Notify(id, builder.Build());
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Notificação evento: " + ex.Message);
        }
#endif
    }

#if ANDROID
    private static void CriarCanalSeNecessario()
    {
        if (_canalCriado) return;
        _canalCriado = true;
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;

        var ctx = global::Android.App.Application.Context;
        var mgr = ctx.GetSystemService(global::Android.Content.Context.NotificationService) as global::Android.App.NotificationManager;
        if (mgr is null) return;

        var canal = new global::Android.App.NotificationChannel(CanalId, CanalNome, global::Android.App.NotificationImportance.High)
        {
            Description = "Avisos de novas vendas registradas no Nexus PC"
        };
        mgr.CreateNotificationChannel(canal);
    }
#endif
}
