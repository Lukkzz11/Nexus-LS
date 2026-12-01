using Android.Content;
using Android.OS;

namespace NexusLS.Android;

/// <summary>Entrega o APK baixado ao instalador do Android (que mostra a tela de confirmação).</summary>
public static class InstaladorDeApk
{
    public static string PastaDoDownload => Path.Combine(Platform.AppContext.CacheDir!.AbsolutePath, "atualizacao");

    /// <summary>Devolve false se o Android ainda não deixou este app instalar outros apps (abre a tela para o usuário liberar).</summary>
    public static bool Instalar(string caminho)
    {
        var contexto = Platform.AppContext;
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O && !contexto.PackageManager!.CanRequestPackageInstalls())
        {
            var liberar = new Intent(global::Android.Provider.Settings.ActionManageUnknownAppSources,
                global::Android.Net.Uri.Parse("package:" + contexto.PackageName)).AddFlags(ActivityFlags.NewTask);
            contexto.StartActivity(liberar);
            return false;
        }
        var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(contexto, contexto.PackageName + ".arquivos", new Java.IO.File(caminho))!;
        var intent = new Intent(Intent.ActionView).SetDataAndType(uri, "application/vnd.android.package-archive")!
            .AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.NewTask);
        contexto.StartActivity(intent);
        return true;
    }
}
