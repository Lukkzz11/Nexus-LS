namespace NexusLS.Android.Dados;

/// <summary>Preferências locais do Nexus Mobile (biometria, notificações, Pix e operador).</summary>
public static class AjustesApp
{
    private const string ChaveDigital = "ajustes.exigir_digital";
    private const string ChavePerguntouBloqueio = "ajustes.perguntou_bloqueio";

    public static bool PerguntouBloqueioInicial
    {
        get => Preferences.Default.Get(ChavePerguntouBloqueio, false);
        set => Preferences.Default.Set(ChavePerguntouBloqueio, value);
    }
    private const string ChaveNotif = "ajustes.notificar_vendas";
    private const string ChaveTemaEscuro = "ajustes.tema_escuro";
    private const string ChavePixPref = "ajustes.chave_pix";
    private const string ChaveCidadePref = "ajustes.cidade_loja";
    private const string ChaveOperadorPref = "ajustes.operador";
    private const string ChaveMetaMensal = "ajustes.meta_mensal";
    private const string ChaveOcultarValores = "ajustes.ocultar_valores";

    public static bool OcultarValores
    {
        get => Preferences.Default.Get(ChaveOcultarValores, false);
        set => Preferences.Default.Set(ChaveOcultarValores, value);
    }

    public static decimal MetaMensal
    {
        get => (decimal)Preferences.Default.Get(ChaveMetaMensal, 50000.0);
        set => Preferences.Default.Set(ChaveMetaMensal, (double)Math.Max(0m, value));
    }

    public static bool TemaEscuro
    {
        get => Preferences.Default.Get(ChaveTemaEscuro, false);
        set => Preferences.Default.Set(ChaveTemaEscuro, value);
    }

    public static bool ExigirDigital
    {
        get => Preferences.Default.Get(ChaveDigital, false);
        set => Preferences.Default.Set(ChaveDigital, value);
    }

    public static bool NotificarVendas
    {
        get => Preferences.Default.Get(ChaveNotif, true);
        set => Preferences.Default.Set(ChaveNotif, value);
    }

    /// <summary>Chave Pix da loja (CPF só números, e-mail, celular +55 ou aleatória). Guardada em Ajustes.</summary>
    public static string ChavePix
    {
        // Sem chave padrão no código: o APK é público e não pode levar o CPF do dono. Cadastra-se em Ajustes (fica só no celular).
        get => Preferences.Default.Get(ChavePixPref, "");
        set => Preferences.Default.Set(ChavePixPref, (value ?? "").Trim());
    }

    public static string CidadeLoja
    {
        get => Preferences.Default.Get(ChaveCidadePref, "Brasil");
        set => Preferences.Default.Set(ChaveCidadePref, string.IsNullOrWhiteSpace(value) ? "Brasil" : value.Trim());
    }

    public static string Operador
    {
        get => Preferences.Default.Get(ChaveOperadorPref, "Celular");
        set => Preferences.Default.Set(ChaveOperadorPref, string.IsNullOrWhiteSpace(value) ? "Celular" : value.Trim());
    }
}
