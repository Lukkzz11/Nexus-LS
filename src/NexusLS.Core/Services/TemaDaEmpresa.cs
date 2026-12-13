using System.Globalization;

namespace NexusLS.Core.Services;

/// <summary>As cores que a empresa escolhe (3 no total). Vazio = o padrão do Nexus. De três cores saem todas as outras.</summary>
public sealed record CoresDaEmpresa(string Principal, string Menu, string Fundo)
{
    public static readonly CoresDaEmpresa Padrao = new("", "", "");
    public bool EhPadrao => string.IsNullOrEmpty(Principal) && string.IsNullOrEmpty(Menu) && string.IsNullOrEmpty(Fundo);
}

public sealed record TemaPronto(string Id, string Nome, string Principal, string Menu);

/// <summary>
/// Editor de tema (cores da empresa): a partir da cor principal, da cor do menu lateral e do fundo opcional, calcula cada
/// pincel do Tokens.xaml (hover, seleção, textos do menu...) para o tema claro e para o escuro, e confere se dá para ler.
/// Sem janela, sem WPF: só números e texto "#RRGGBB", para poder testar.
/// </summary>
public static class TemaDaEmpresa
{
    public const string PrincipalPadrao = "#0067B8";
    public const string MenuPadrao = "#0D1526";

    public static readonly IReadOnlyList<TemaPronto> Prontos = new[]
    {
        new TemaPronto("nexus", "Nexus (azul)", PrincipalPadrao, MenuPadrao),
        new TemaPronto("rosa", "Rosa e azul-marinho", "#DB2777", "#0B1F3F"),
        new TemaPronto("verde", "Verde folha", "#15803D", "#0F2A1E"),
        new TemaPronto("laranja", "Laranja e grafite", "#EA580C", "#1F2328"),
        new TemaPronto("roxo", "Roxo", "#7C3AED", "#1E1236"),
        new TemaPronto("vinho", "Vinho e dourado", "#A21D3C", "#2A0F18"),
    };

    // ---------- cores em texto ----------

    /// <summary>"#RGB" ou "#RRGGBB" (com ou sem #) → "#RRGGBB" maiúsculo; nulo se não for cor.</summary>
    public static string? Normalizar(string? texto)
    {
        var h = (texto ?? "").Trim().TrimStart('#');
        if (h.Length == 3) h = string.Concat(h.Select(c => new string(c, 2)));
        return h.Length == 6 && h.All(Uri.IsHexDigit) ? "#" + h.ToUpperInvariant() : null;
    }

    private static (double R, double G, double B) Rgb(string hex) => (
        int.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber), int.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber), int.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber));

    private static string Hex(double r, double g, double b) =>
        "#" + string.Concat(new[] { r, g, b }.Select(v => ((int)Math.Round(Math.Clamp(v, 0, 255))).ToString("X2", CultureInfo.InvariantCulture)));

    public static string Misturar(string a, string b, double t)
    {
        var (ar, ag, ab) = Rgb(a); var (br, bg, bb) = Rgb(b);
        return Hex(ar + (br - ar) * t, ag + (bg - ag) * t, ab + (bb - ab) * t);
    }

    public static string Clarear(string h, double t) => Misturar(h, "#FFFFFF", t);
    public static string Escurecer(string h, double t) => Misturar(h, "#000000", t);

    private static double Luz(string hex)
    {
        static double Canal(double v) { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
        var (r, g, b) = Rgb(hex);
        return 0.2126 * Canal(r) + 0.7152 * Canal(g) + 0.0722 * Canal(b);
    }

    /// <summary>Contraste (1 a 21) entre duas cores, como nas regras de acessibilidade.</summary>
    public static double Contraste(string a, string b)
    {
        double x = Luz(a), y = Luz(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>Branco ou quase preto, o que ler melhor em cima de <paramref name="fundo"/>.</summary>
    public static string TextoSobre(string fundo) => Contraste(fundo, "#FFFFFF") >= Contraste(fundo, "#0F172A") ? "#FFFFFF" : "#0F172A";

    // ---------- as cores de cada pincel ----------

    /// <summary>
    /// Pincéis do Tokens.xaml que o tema da empresa troca (chave → "#RRGGBB"). Vazio quando a empresa ficou no padrão.
    /// O mesmo menu vale no claro e no escuro; a cor principal sobe um pouco no escuro para ler bem.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Derivar(CoresDaEmpresa cores, bool escuro)
    {
        var principal = Normalizar(cores.Principal);
        var menu = Normalizar(cores.Menu);
        var fundo = Normalizar(cores.Fundo);
        var r = new Dictionary<string, string>();

        if (principal is not null)
        {
            var b = escuro ? Clarear(principal, 0.18) : principal;
            var painel = escuro ? "#161C25" : "#FFFFFF";
            r["CorPrimaria"] = b;
            r["CorPrimariaHover"] = escuro ? Clarear(b, 0.10) : Escurecer(b, 0.12);
            r["CorPrimariaPressionada"] = escuro ? Escurecer(b, 0.10) : Escurecer(b, 0.25);
            r["CorFoco"] = escuro ? Clarear(b, 0.10) : b;
            r["CorSelecao"] = Misturar(painel, b, escuro ? 0.28 : 0.15);
            r["CorSelecaoSuave"] = Misturar(painel, b, escuro ? 0.14 : 0.07);
            r["CorSobrePrimaria"] = TextoSobre(b);
            r["CorSobrePrimariaSuave"] = TextoSobre(b) == "#FFFFFF" ? Misturar(b, "#FFFFFF", 0.85) : Misturar(b, "#0F172A", 0.7);
            r["CorMenuAtivo"] = r["CorSelecaoSuave"];
            r["CorMenuAtivoTexto"] = escuro ? Clarear(b, 0.35) : Escurecer(b, 0.15);
            r["CorMenuPilar"] = Clarear(b, escuro ? 0.1 : 0.25);
            r["CorSerie1"] = b;
            r["CorEtapaNovo"] = b;
        }
        if (menu is not null)
        {
            r["CorMenu"] = menu;
            r["CorMenuBorda"] = Clarear(menu, 0.08);
            r["CorMenuTexto"] = Misturar(menu, "#FFFFFF", 0.78);
            r["CorMenuSuave"] = Misturar(menu, "#FFFFFF", 0.45);
            if (principal is not null) r["CorMenuItemAtivo"] = Misturar(menu, r["CorPrimaria"], 0.40);
        }
        if (fundo is not null && !escuro) r["CorFundo"] = fundo; // no escuro o fundo escuro do Nexus continua
        return r;
    }

    // ---------- escolher a cor (matiz, saturação, brilho) ----------

    /// <summary>"#RRGGBB" → matiz (0 a 360), saturação e brilho (0 a 1).</summary>
    public static (double H, double S, double V) ParaHsv(string hex)
    {
        var (r, g, b) = Rgb(Normalizar(hex) ?? "#000000");
        r /= 255; g /= 255; b /= 255;
        var max = Math.Max(r, Math.Max(g, b)); var min = Math.Min(r, Math.Min(g, b)); var d = max - min;
        double h = d == 0 ? 0 : max == r ? 60 * (((g - b) / d) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        if (h < 0) h += 360;
        return (h, max == 0 ? 0 : d / max, max);
    }

    public static string DeHsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360; s = Math.Clamp(s, 0, 1); v = Math.Clamp(v, 0, 1);
        var c = v * s; var x = c * (1 - Math.Abs(h / 60 % 2 - 1)); var m = v - c;
        var (r, g, b) = h < 60 ? (c, x, 0d) : h < 120 ? (x, c, 0d) : h < 180 ? (0d, c, x) : h < 240 ? (0d, x, c) : h < 300 ? (x, 0d, c) : (c, 0d, x);
        return Hex((r + m) * 255, (g + m) * 255, (b + m) * 255);
    }

    // ---------- conferência de leitura ----------

    public sealed record Aviso(bool Ok, string Texto);

    public static IReadOnlyList<Aviso> Conferir(CoresDaEmpresa cores)
    {
        var principal = Normalizar(cores.Principal) ?? PrincipalPadrao;
        var menu = Normalizar(cores.Menu) ?? MenuPadrao;
        var avisos = new List<Aviso>();
        var cp = Contraste(principal, TextoSobre(principal));
        if (cp < 3.2) avisos.Add(new(false, $"A cor principal é média demais: o texto dos botões fica difícil de ler (contraste {cp:0.0}). Escureça ou clareie um pouco."));
        if (Contraste(principal, "#FFFFFF") < 1.6 && Contraste(principal, "#F4F6F9") < 1.6)
            avisos.Add(new(false, "A cor principal é quase branca: botões e destaques somem no fundo claro."));
        if (Luz(menu) > 0.35) avisos.Add(new(false, "O menu lateral está claro: o texto dele pode sumir. Prefira uma cor escura."));
        if (Contraste(principal, menu) < 1.5) avisos.Add(new(false, "A cor principal é parecida com a do menu: o item selecionado quase não se destaca."));
        if (avisos.Count == 0) avisos.Add(new(true, "Cores boas: os textos ficam legíveis no claro e no escuro."));
        return avisos;
    }

    // ---------- levar o tema para outro computador ----------

    public static string Codigo(CoresDaEmpresa c) =>
        $"NEXUS-TEMA:{Normalizar(c.Principal) ?? PrincipalPadrao}:{Normalizar(c.Menu) ?? MenuPadrao}:{Normalizar(c.Fundo) ?? "-"}";

    public static bool TentarLerCodigo(string? texto, out CoresDaEmpresa cores)
    {
        cores = CoresDaEmpresa.Padrao;
        var partes = (texto ?? "").Trim().Split(':');
        if (partes.Length != 4 || !partes[0].Equals("NEXUS-TEMA", StringComparison.OrdinalIgnoreCase)) return false;
        var p = Normalizar(partes[1]); var m = Normalizar(partes[2]);
        var f = partes[3] == "-" ? "" : Normalizar(partes[3]);
        if (p is null || m is null || f is null) return false;
        cores = new CoresDaEmpresa(p, m, f);
        return true;
    }
}
