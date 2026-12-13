using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace NexusLS.Android;

/// <summary>
/// Entrega o APK baixado ao Android. Usa o instalador de sessão (PackageInstaller), que é o caminho oficial para um app
/// se atualizar: no Android 12 ou mais novo, depois da primeira vez, a troca de versão é feita sem pedir confirmação
/// de novo. Se o aparelho recusar, cai no instalador comum do sistema.
/// </summary>
public static class InstaladorDeApk
{
    public static string PastaDoDownload => Path.Combine(Platform.AppContext.CacheDir!.AbsolutePath, "atualizacao");

    /// <summary>Enquanto passar desta hora, o app não pede a digital de novo (o usuário está na tela do instalador do Android).</summary>
    public static DateTime IgnorarBloqueioAte { get; private set; } = DateTime.MinValue;

    /// <summary>Avisa quando o Android recusou a instalação (assinatura diferente, pouco espaço, etc.).</summary>
    public static event Action<string>? Falhou;

    internal static void AvisarFalha(string mensagem) => MainThread.BeginInvokeOnMainThread(() => Falhou?.Invoke(mensagem));

    /// <summary>Confere se o arquivo é mesmo uma versão mais nova deste app. Devolve a mensagem de erro, ou nulo se está certo.</summary>
    public static string? Validar(string caminho)
    {
        try
        {
            var contexto = Platform.AppContext;
            var pm = contexto.PackageManager!;
#pragma warning disable CA1422
            var novo = pm.GetPackageArchiveInfo(caminho, 0);
            var atual = pm.GetPackageInfo(contexto.PackageName!, 0);
#pragma warning restore CA1422
            if (novo is null) return "O arquivo baixado não é um aplicativo válido.";
            if (novo.PackageName != contexto.PackageName) return "O arquivo baixado é de outro aplicativo.";
            var codigoNovo = OperatingSystem.IsAndroidVersionAtLeast(28) ? novo.LongVersionCode : novo.VersionCode;
            var codigoAtual = OperatingSystem.IsAndroidVersionAtLeast(28) ? atual!.LongVersionCode : atual!.VersionCode;
            if (codigoNovo <= codigoAtual) return "Você já está com esta versão.";
            return null;
        }
        catch (Exception erro)
        {
            // Não conseguir conferir não pode impedir a atualização: o Android confere de novo na hora de instalar.
            System.Diagnostics.Debug.WriteLine("validar apk: " + erro.Message);
            return null;
        }
    }

    /// <summary>Devolve false se o Android ainda não deixou este app instalar outros apps (abre a tela para o usuário liberar).</summary>
    public static bool Instalar(string caminho)
    {
        var contexto = Platform.AppContext;
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O && !contexto.PackageManager!.CanRequestPackageInstalls())
        {
            IgnorarBloqueioAte = DateTime.UtcNow.AddMinutes(3);
            var liberar = new Intent(global::Android.Provider.Settings.ActionManageUnknownAppSources,
                global::Android.Net.Uri.Parse("package:" + contexto.PackageName)).AddFlags(ActivityFlags.NewTask);
            contexto.StartActivity(liberar);
            return false;
        }

        IgnorarBloqueioAte = DateTime.UtcNow.AddMinutes(3);
        try
        {
            InstalarPorSessao(contexto, caminho);
        }
        catch (Exception erro)
        {
            System.Diagnostics.Debug.WriteLine("instalador de sessão: " + erro.Message);
            InstalarPeloSistema(contexto, caminho);
        }
        return true;
    }

    private static void InstalarPorSessao(Context contexto, string caminho)
    {
        var instalador = contexto.PackageManager!.PackageInstaller;
        var parametros = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
        parametros.SetAppPackageName(contexto.PackageName);
        if (Build.VERSION.SdkInt >= BuildVersionCodes.S)
            parametros.SetRequireUserAction(2 /* USER_ACTION_NOT_REQUIRED */);

        var id = instalador.CreateSession(parametros);
        using (var sessao = instalador.OpenSession(id)!)
        {
            var tamanho = new FileInfo(caminho).Length;
            using (var entrada = File.OpenRead(caminho))
            using (var saida = sessao.OpenWrite("nexusmobile", 0, tamanho)!)
            {
                var bloco = new byte[64 * 1024];
                int lidos;
                while ((lidos = entrada.Read(bloco, 0, bloco.Length)) > 0) saida.Write(bloco, 0, lidos);
                saida.Flush();
                sessao.Fsync(saida);
            }

            var retorno = new Intent(contexto, typeof(ResultadoDaInstalacao));
            var flags = PendingIntentFlags.UpdateCurrent;
            if (Build.VERSION.SdkInt >= BuildVersionCodes.S) flags |= PendingIntentFlags.Mutable;
            var pendente = PendingIntent.GetBroadcast(contexto, id, retorno, flags)!;
            sessao.Commit(pendente.IntentSender!);
        }
    }

    private static void InstalarPeloSistema(Context contexto, string caminho)
    {
        var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(contexto, contexto.PackageName + ".arquivos", new Java.IO.File(caminho))!;
        var intent = new Intent(Intent.ActionView).SetDataAndType(uri, "application/vnd.android.package-archive")!
            .AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.NewTask);
        contexto.StartActivity(intent);
    }
}

/// <summary>Recebe a resposta do instalador do Android: pede a confirmação quando ela é necessária e avisa se falhou.</summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class ResultadoDaInstalacao : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null) return;
        var status = (PackageInstallStatus)intent.GetIntExtra(PackageInstaller.ExtraStatus, (int)PackageInstallStatus.Failure);
        switch (status)
        {
            case PackageInstallStatus.PendingUserAction:
#pragma warning disable CA1422
                if (intent.GetParcelableExtra(Intent.ExtraIntent) is Intent confirmar)
                    context.StartActivity(confirmar.AddFlags(ActivityFlags.NewTask));
#pragma warning restore CA1422
                break;
            case PackageInstallStatus.Success:
                break;
            default:
                InstaladorDeApk.AvisarFalha(Traduzir(status, intent.GetStringExtra(PackageInstaller.ExtraStatusMessage)));
                break;
        }
    }

    private static string Traduzir(PackageInstallStatus status, string? detalhe) => status switch
    {
        PackageInstallStatus.FailureStorage => "O celular está sem espaço para atualizar. Libere espaço e tente de novo.",
        PackageInstallStatus.FailureConflict => "A atualização não bateu com o app instalado (assinatura diferente). Desinstale o Nexus Mobile uma vez e instale de novo.",
        PackageInstallStatus.FailureIncompatible => "Esta versão não é compatível com o seu celular.",
        PackageInstallStatus.FailureAborted => "A atualização foi cancelada.",
        PackageInstallStatus.FailureBlocked => "O celular bloqueou a atualização" + (string.IsNullOrWhiteSpace(detalhe) ? "." : ": " + detalhe),
        _ => "Não consegui atualizar" + (string.IsNullOrWhiteSpace(detalhe) ? "." : ": " + detalhe),
    };
}
