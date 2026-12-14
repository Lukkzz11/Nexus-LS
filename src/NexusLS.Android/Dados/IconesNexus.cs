using Microsoft.Maui.Controls.Shapes;

namespace NexusLS.Android.Dados;

/// <summary>
/// Ícones vetoriais limpos no padrão sóbrio do Nexus Hub (traço 1.9px, sem neon).
/// Renderizados nativamente em qualquer DPI sem depender de fontes externas.
/// </summary>
public static class IconesNexus
{
    private static readonly PathGeometryConverter Conversor = new();

    public static Microsoft.Maui.Controls.Shapes.Path Criar(string dadosSvg, Color cor, double tamanho = 18, double espessura = 1.9)
    {
        var path = new Microsoft.Maui.Controls.Shapes.Path
        {
            Stroke = new SolidColorBrush(cor),
            StrokeThickness = espessura,
            StrokeLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Aspect = Stretch.Uniform,
            WidthRequest = tamanho,
            HeightRequest = tamanho,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        };

        if (Conversor.ConvertFromInvariantString(dadosSvg) is Geometry geom)
            path.Data = geom;

        return path;
    }

    public static Border CriarEmblema(string dadosSvg, Color corIcone, Color corFundo, Color? corBorda = null, double caixa = 34, double icone = 17, double raio = 9) =>
        new()
        {
            WidthRequest = caixa,
            HeightRequest = caixa,
            BackgroundColor = corFundo,
            Stroke = corBorda ?? Colors.Transparent,
            StrokeThickness = corBorda is null ? 0 : 1,
            StrokeShape = new RoundRectangle { CornerRadius = raio },
            VerticalOptions = LayoutOptions.Center,
            Content = Criar(dadosSvg, corIcone, icone)
        };

    // Navegação / Interface
    public const string Inicio = "M3 10.5L12 3L21 10.5V20A1 1 0 0 1 20 21H15V15H9V21H4A1 1 0 0 1 3 20Z";
    public const string Sacola = "M6 2L3 6V20A2 2 0 0 0 5 22H19A2 2 0 0 0 21 20V6L18 2ZM3 6H21M16 10A4 4 0 0 1 8 10";
    public const string Caixa = "M21 16V8A2 2 0 0 0 20 6.27L13 2.27A2 2 0 0 0 11 2.27L4 6.27A2 2 0 0 0 3 8V16A2 2 0 0 0 4 17.73L11 21.73A2 2 0 0 0 13 21.73L20 17.73A2 2 0 0 0 21 16ZM3.27 6.96L12 12.01L20.73 6.96M12 22.08V12";
    public const string Documento = "M14 2H6A2 2 0 0 0 4 4V20A2 2 0 0 0 6 22H18A2 2 0 0 0 20 20V8ZM14 2V8H20M16 13H8M16 17H8";
    public const string Engrenagem = "M12 15A3 3 0 1 0 12 9A3 3 0 0 0 12 15ZM19.4 15A1.65 1.65 0 0 0 19.73 16.82L19.79 16.88A2 2 0 1 1 16.96 19.71L16.9 19.65A1.65 1.65 0 0 0 15.08 19.32A1.65 1.65 0 0 0 14.08 20.83V21A2 2 0 1 1 10.08 21V20.91A1.65 1.65 0 0 0 9 19.4A1.65 1.65 0 0 0 7.18 19.73L7.12 19.79A2 2 0 1 1 4.29 16.96L4.35 16.9A1.65 1.65 0 0 0 4.68 15.08A1.65 1.65 0 0 0 3.17 14.08H3A2 2 0 1 1 3 10.08H3.09A1.65 1.65 0 0 0 4.6 9A1.65 1.65 0 0 0 4.27 7.18L4.21 7.12A2 2 0 1 1 7.04 4.29L7.1 4.35A1.65 1.65 0 0 0 8.92 4.68H9A1.65 1.65 0 0 0 10 3.17V3A2 2 0 1 1 14 3V3.09A1.65 1.65 0 0 0 15 4.6A1.65 1.65 0 0 0 16.82 4.27L16.88 4.21A2 2 0 1 1 19.71 7.04L19.65 7.1A1.65 1.65 0 0 0 19.32 8.92V9A1.65 1.65 0 0 0 20.83 10H21A2 2 0 1 1 21 14H20.91A1.65 1.65 0 0 0 19.4 15Z";

    // Ações e Ajustes
    public const string Lupa = "M11 18.5A7.5 7.5 0 1 0 11 3.5A7.5 7.5 0 0 0 11 18.5ZM21 21L16.65 16.65";
    public const string CodigoBarras = "M3 7V5A2 2 0 0 1 5 3H7M17 3H19A2 2 0 0 1 21 5V7M21 17V19A2 2 0 0 1 19 21H17M7 21H5A2 2 0 0 1 3 19V17M7 8V16M11 8V16M14 8V16M17 8V16";
    public const string Baixar = "M12 3V15M7 10L12 15L17 10M5 20H19";
    public const string Sincronizar = "M21 12A9 9 0 1 1 18.36 5.64L21 8M21 3V8H16";
    public const string Nuvem = "M18 10H16.74A8 8 0 1 0 9 20H18A5 5 0 0 0 18 10Z";
    public const string Digital = "M12 10A2 2 0 0 0 10 12C10 13.02 9.9 14.51 9.74 16M14 13.12C14 15.5 14 19.5 13 22M2 12A10 10 0 0 1 20 6M5 19.5C5.5 18 6 15 6 12A6 6 0 0 1 6.34 10M9 6.8A6 6 0 0 1 18 12V14";
    public const string Cadeado = "M5 11H19A2 2 0 0 1 21 13V20A2 2 0 0 1 19 22H5A2 2 0 0 1 3 20V13A2 2 0 0 1 5 11ZM7 11V7A5 5 0 0 1 17 7V11";
    public const string Sino = "M18 8A6 6 0 0 0 6 8C6 15 3 17 3 17H21S18 15 18 8ZM13.73 21A2 2 0 0 1 10.27 21";
    public const string Lua = "M21 12.79A9 9 0 1 1 11.21 3A7 7 0 0 0 21 12.79Z";
    public const string Carrinho = "M1 1H5L7.68 14.39A2 2 0 0 0 9.68 16H19.4A2 2 0 0 0 21.4 14.39L23 6H6";

    // Formas de pagamento
    public const string Pix = "M12 3L21 12L12 21L3 12Z";
    public const string Cartao = "M4 5H20A2 2 0 0 1 22 7V17A2 2 0 0 1 20 19H4A2 2 0 0 1 2 17V7A2 2 0 0 1 4 5ZM2 10H22";
    public const string Dinheiro = "M4 6H20A2 2 0 0 1 22 8V16A2 2 0 0 1 20 18H4A2 2 0 0 1 2 16V8A2 2 0 0 1 4 6ZM12 14.5A2.5 2.5 0 1 0 12 9.5A2.5 2.5 0 0 0 12 14.5Z";
    public const string Calendario = "M5 4H19A2 2 0 0 1 21 6V20A2 2 0 0 1 19 22H5A2 2 0 0 1 3 20V6A2 2 0 0 1 5 4ZM16 2V6M8 2V6M3 10H21";

    // Categorias de produto
    public const string Camiseta = "M20.38 3.46L16 2A4 4 0 0 1 8 2L3.62 3.46A2 2 0 0 0 2.28 5.69L2.86 9.16A1 1 0 0 0 3.85 10H6V20A2 2 0 0 0 8 22H16A2 2 0 0 0 18 20V10H20.15A1 1 0 0 0 21.14 9.16L21.72 5.69A2 2 0 0 0 20.38 3.46Z";
    public const string Bermuda = "M5 4H19L20 19H14L12 13L10 19H4ZM5 8H19";
    public const string Casaco = "M8 3H16L20 8L18 20H6L4 8ZM12 3V20M9 14H15";
    public const string Bone = "M4 14A8 8 0 0 1 20 14M3 14H22C22 16.2 20.2 18 18 18H6C4.3 18 3 16.7 3 15Z";
    public const string Tenis = "M3 16L5 9H10L13 13H18A3 3 0 0 1 21 16V18H3ZM3 18H21";
    public const string Etiqueta = "M20.59 13.41L13.42 20.58A2 2 0 0 1 10.59 20.58L2 12V2H12L20.59 10.59A2 2 0 0 1 20.59 13.41Z";

    public static string ParaCategoria(string? categoria)
    {
        var c = (categoria ?? "").ToLowerInvariant();
        if (c.Contains("camis") || c.Contains("blusa") || c.Contains("regata") || c.Contains("polo")) return Camiseta;
        if (c.Contains("bermuda") || c.Contains("short") || c.Contains("calça") || c.Contains("calca")) return Bermuda;
        if (c.Contains("moletom") || c.Contains("casaco") || c.Contains("jaqueta")) return Casaco;
        if (c.Contains("boné") || c.Contains("bone") || c.Contains("chapéu") || c.Contains("touca")) return Bone;
        if (c.Contains("tênis") || c.Contains("tenis") || c.Contains("chinelo") || c.Contains("sand") || c.Contains("calçad")) return Tenis;
        return Etiqueta;
    }

    public static string ParaPagamento(string? forma)
    {
        var f = (forma ?? "").ToLowerInvariant();
        if (f.Contains("pix")) return Pix;
        if (f.Contains("cart") || f.Contains("créd") || f.Contains("déb")) return Cartao;
        if (f.Contains("dinheiro")) return Dinheiro;
        return Calendario;
    }
}
