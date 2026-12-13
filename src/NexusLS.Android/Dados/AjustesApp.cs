namespace NexusLS.Android.Dados;

/// <summary>Preferências locais do Nexus Mobile (biometria e notificações).</summary>
public static class AjustesApp
{
    private const string ChaveDigital = "ajustes.exigir_digital";
    private const string ChaveNotif = "ajustes.notificar_vendas";

    public static bool ExigirDigital
    {
        get => Preferences.Default.Get(ChaveDigital, true);
        set => Preferences.Default.Set(ChaveDigital, value);
    }

    public static bool NotificarVendas
    {
        get => Preferences.Default.Get(ChaveNotif, true);
        set => Preferences.Default.Set(ChaveNotif, value);
    }
}
