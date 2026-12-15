namespace NexusLS.Android.Servicos;

/// <summary>
/// Desbloqueio nativo por digital (ou PIN/padrão do aparelho) usando Android BiometricPrompt (API 28+).
/// Zero pacotes externos, resposta instantânea.
/// </summary>
public static class BiometriaAndroid
{
    public static Task<(bool Sucesso, string? Mensagem)> AutenticarAsync(string motivo = "Use a segurança do celular (digital, rosto, padrão ou senha)")
    {
#if ANDROID
        if (!OperatingSystem.IsAndroidVersionAtLeast(28))
            return Task.FromResult<(bool, string?)>((true, null));

        var activity = Platform.CurrentActivity;
        if (activity is null)
            return Task.FromResult<(bool, string?)>((false, "Tela indisponível no momento."));

        var tcs = new TaskCompletionSource<(bool, string?)>();

        MainThread.BeginInvokeOnMainThread(() =>
        {
            try
            {
                var builder = new global::Android.Hardware.Biometrics.BiometricPrompt.Builder(activity)
                    .SetTitle("Desbloquear Nexus Mobile")
                    .SetSubtitle(motivo);

                if (OperatingSystem.IsAndroidVersionAtLeast(30))
                {
                    // BIOMETRIC_WEAK (0x00FF: aceita digital E reconhecimento facial) | DEVICE_CREDENTIAL (0x8000: PIN, padrão/desenho ou senha)
                    const int biometricWeak = 0x00FF;
                    const int deviceCredential = 0x8000;
                    builder.SetAllowedAuthenticators(biometricWeak | deviceCredential);
                }
                else if (OperatingSystem.IsAndroidVersionAtLeast(29))
                {
#pragma warning disable CA1422
                    builder.SetDeviceCredentialAllowed(true);
#pragma warning restore CA1422
                }
                else
                {
                    builder.SetNegativeButton("Cancelar", activity.MainExecutor!, new CancelListener(tcs));
                }

                var prompt = builder.Build();
                var cancelSignal = new global::Android.OS.CancellationSignal();
                prompt.Authenticate(cancelSignal, activity.MainExecutor!, new AuthCallback(tcs));
            }
            catch (Exception ex)
            {
                // Se o aparelho não tiver biometria nem senha cadastrada, libera com aviso
                System.Diagnostics.Debug.WriteLine("Biometria: " + ex.Message);
                tcs.TrySetResult((true, null));
            }
        });

        return tcs.Task;
#else
        return Task.FromResult<(bool, string?)>((true, null));
#endif
    }

#if ANDROID
    private sealed class AuthCallback(TaskCompletionSource<(bool, string?)> tcs)
        : global::Android.Hardware.Biometrics.BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(global::Android.Hardware.Biometrics.BiometricPrompt.AuthenticationResult? result)
        {
            base.OnAuthenticationSucceeded(result);
            tcs.TrySetResult((true, null));
        }

        public override void OnAuthenticationError(global::Android.Hardware.Biometrics.BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString)
        {
            base.OnAuthenticationError(errorCode, errString);
            // Se não há biometria nem senha configurada no celular, não trava o usuário
            if (errorCode == global::Android.Hardware.Biometrics.BiometricErrorCode.NoBiometrics ||
                errorCode == global::Android.Hardware.Biometrics.BiometricErrorCode.NoDeviceCredential ||
                errorCode == global::Android.Hardware.Biometrics.BiometricErrorCode.HwNotPresent)
            {
                tcs.TrySetResult((true, null));
                return;
            }
            tcs.TrySetResult((false, errString?.ToString() ?? "Autenticação cancelada."));
        }
    }

    private sealed class CancelListener(TaskCompletionSource<(bool, string?)> tcs)
        : Java.Lang.Object, global::Android.Content.IDialogInterfaceOnClickListener
    {
        public void OnClick(global::Android.Content.IDialogInterface? dialog, int which) =>
            tcs.TrySetResult((false, "Cancelado."));
    }
#endif
}
