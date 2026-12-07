using System.Windows;
using System.Windows.Media;
using Wpf.Ui.Appearance;

namespace NexusLS.Catalogo.Aparencia;

/// <summary>Alterna entre Tema Claro e Tema Escuro do Nexus em tempo real, atualizando os pincéis do Tokens.xaml.</summary>
public static class GerenciadorDeTema
{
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
        ["CorTexto"] = "#DDE3EA",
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
        var res = Application.Current?.Resources;
        if (res is null) return;

        var paleta = escuro ? PaletaEscura : PaletaClara;
        foreach (var (chave, hex) in paleta)
        {
            var cor = (Color)ColorConverter.ConvertFromString(hex);
            res[chave] = new SolidColorBrush(cor);
        }

        try
        {
            ApplicationThemeManager.Apply(escuro ? ApplicationTheme.Dark : ApplicationTheme.Light);
        }
        catch
        {
            // Mantém a troca de pincéis mesmo se WPF-UI ainda não estiver pronto.
        }
    }
}
