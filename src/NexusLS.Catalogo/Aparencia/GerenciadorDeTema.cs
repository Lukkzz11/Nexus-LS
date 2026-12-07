using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Wpf.Ui.Appearance;

namespace NexusLS.Catalogo.Aparencia;

/// <summary>
/// Alterna entre Tema Claro e Tema Escuro no padrão exato do NexusLS.App:
/// substitui os pincéis recursivamente em todos os MergedDictionaries, atualiza WPF-UI sem sobrescrever
/// o fundo e aplica a barra de título escura/clara do Windows via DWM.
/// </summary>
public static class GerenciadorDeTema
{
    private static readonly Color Destaque = Color.FromRgb(0x00, 0x67, 0xB8);

    private static readonly Dictionary<string, string> PaletaClara = new()
    {
        ["CorFundo"] = "#F4F6F9",
        ["CorPainel"] = "#FFFFFF",
        ["CorMenu"] = "#0D1526",
        ["CorTexto"] = "#0F172A",
        ["CorTextoSuave"] = "#475569",
        ["CorTextoLeve"] = "#64748B",
        ["CorBorda"] = "#E3E7ED",
        ["CorBordaCampo"] = "#C9D1DB",
        ["CorBordaForte"] = "#94A3B8",
        ["CorHover"] = "#F1F5F9",
        ["CorCabecalho"] = "#F8FAFC",
        ["CorPrimaria"] = "#0067B8",
        ["CorPrimariaHover"] = "#005A9E",
        ["CorPrimariaPressionada"] = "#004C87",
        ["CorPrimariaTexto"] = "#005A9E",
        ["CorSelecao"] = "#E0EDF8",
        ["CorSelecaoSuave"] = "#F0F6FC",
        ["CorSucesso"] = "#15803D",
        ["CorAviso"] = "#B45309",
        ["CorPerigo"] = "#DC2626",
        ["CorRoxo"] = "#6D28D9"
    };

    private static readonly Dictionary<string, string> PaletaEscura = new()
    {
        ["CorFundo"] = "#10151D",
        ["CorPainel"] = "#161C25",
        ["CorMenu"] = "#0B1017",
        ["CorTexto"] = "#E2E8F0",
        ["CorTextoSuave"] = "#A9B2BF",
        ["CorTextoLeve"] = "#8791A0",
        ["CorBorda"] = "#262E3A",
        ["CorBordaCampo"] = "#353F4D",
        ["CorBordaForte"] = "#4B5563",
        ["CorHover"] = "#1E2530",
        ["CorCabecalho"] = "#1A2029",
        ["CorPrimaria"] = "#2F7FC8",
        ["CorPrimariaHover"] = "#3A8BD4",
        ["CorPrimariaPressionada"] = "#2570B5",
        ["CorPrimariaTexto"] = "#7DB6EA",
        ["CorSelecao"] = "#1D3349",
        ["CorSelecaoSuave"] = "#18232F",
        ["CorSucesso"] = "#6DBE8A",
        ["CorAviso"] = "#D9A55A",
        ["CorPerigo"] = "#E07A74",
        ["CorRoxo"] = "#A898DA"
    };

    public static bool EscuroAtivo { get; private set; }

    public static void Aplicar(bool escuro)
    {
        EscuroAtivo = escuro;
        var app = Application.Current;
        if (app is null) return;

        var paleta = escuro ? PaletaEscura : PaletaClara;
        foreach (var (chave, hex) in paleta)
        {
            var cor = (Color)ColorConverter.ConvertFromString(hex);
            var novo = new SolidColorBrush(cor);
            novo.Freeze();
            Substituir(app.Resources, chave, novo, new HashSet<ResourceDictionary>());
        }

        try
        {
            var tema = escuro ? ApplicationTheme.Dark : ApplicationTheme.Light;
            ApplicationThemeManager.Apply(tema, Wpf.Ui.Controls.WindowBackdropType.None, updateAccent: false);
            ApplicationAccentColorManager.Apply(Destaque, tema);
        }
        catch
        {
            // Segue mesmo se WPF-UI ainda não estiver pronto.
        }

        foreach (Window janela in app.Windows)
            AplicarBarraDeTitulo(janela, escuro);
    }

    private static void Substituir(ResourceDictionary recursos, string chave, Brush novo, HashSet<ResourceDictionary> vistos)
    {
        if (!vistos.Add(recursos)) return;
        if (recursos.Contains(chave) && recursos[chave] is SolidColorBrush)
            recursos[chave] = novo;
        foreach (var filho in recursos.MergedDictionaries)
            Substituir(filho, chave, novo, vistos);
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int atributo, ref int valor, int tamanho);

    public static void AplicarBarraDeTitulo(Window janela, bool escuro)
    {
        try
        {
            var hwnd = new WindowInteropHelper(janela).Handle;
            if (hwnd == IntPtr.Zero) return;
            var valor = escuro ? 1 : 0;
            _ = DwmSetWindowAttribute(hwnd, 20, ref valor, sizeof(int));
        }
        catch { /* Windows antigo */ }
    }
}
