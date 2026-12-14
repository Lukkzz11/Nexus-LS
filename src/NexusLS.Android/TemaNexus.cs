using Microsoft.Maui.Controls.Shapes;

namespace NexusLS.Android;

/// <summary>
/// Tokens de cor da família Nexus Hub (claro padrão, sem neon, sem degradê)
/// e helpers de micro-animação (até 350 ms, Limite de Doherty).
/// </summary>
public static class TemaNexus
{
    private static bool Escuro => Dados.AjustesApp.TemaEscuro;

    public static Color Fundo => Escuro ? Color.FromArgb("#10151D") : Color.FromArgb("#F4F6F9");
    public static Color Painel => Escuro ? Color.FromArgb("#161C25") : Color.FromArgb("#FFFFFF");
    public static Color Cab => Escuro ? Color.FromArgb("#1A2029") : Color.FromArgb("#F8FAFC");
    public static Color Hover => Escuro ? Color.FromArgb("#1E2530") : Color.FromArgb("#F1F5F9");
    public static Color Borda => Escuro ? Color.FromArgb("#262E3A") : Color.FromArgb("#E3E7ED");
    public static Color BordaCampo => Escuro ? Color.FromArgb("#353F4D") : Color.FromArgb("#C9D1DB");
    public static Color Texto => Escuro ? Color.FromArgb("#DDE3EA") : Color.FromArgb("#0F172A");
    public static Color Suave => Escuro ? Color.FromArgb("#A9B2BF") : Color.FromArgb("#475569");
    public static Color Leve => Escuro ? Color.FromArgb("#8791A0") : Color.FromArgb("#64748B");

    public static Color Prim => Escuro ? Color.FromArgb("#2F7FC8") : Color.FromArgb("#0067B8");
    public static Color Sel => Escuro ? Color.FromArgb("#1D3349") : Color.FromArgb("#E0EDF8");
    public static Color SelSuave => Escuro ? Color.FromArgb("#18232F") : Color.FromArgb("#F0F6FC");
    public static Color Navy => Color.FromArgb("#0D1526");

    public static Color Ok => Escuro ? Color.FromArgb("#6DBE8A") : Color.FromArgb("#15803D");
    public static Color OkSuave => Escuro ? Color.FromArgb("#16281F") : Color.FromArgb("#ECFDF3");
    public static Color Aviso => Escuro ? Color.FromArgb("#D9A55A") : Color.FromArgb("#B45309");
    public static Color AvisoSuave => Escuro ? Color.FromArgb("#2B2317") : Color.FromArgb("#FEF3C7");
    public static Color Perigo => Escuro ? Color.FromArgb("#E07A74") : Color.FromArgb("#DC2626");
    public static Color PerigoSuave => Escuro ? Color.FromArgb("#2D1A1B") : Color.FromArgb("#FEE2E2");

    public static Border CriarSelo(string texto, string tipoCor)
    {
        var (fg, bg) = tipoCor switch
        {
            "ok" => (Ok, OkSuave),
            "aviso" => (Aviso, AvisoSuave),
            "perigo" => (Perigo, PerigoSuave),
            _ => (Leve, Hover)
        };

        return new Border
        {
            BackgroundColor = bg,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 6 },
            Padding = new Thickness(8, 3),
            HorizontalOptions = LayoutOptions.End,
            Content = new HorizontalStackLayout
            {
                Spacing = 5,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new BoxView
                    {
                        WidthRequest = 6,
                        HeightRequest = 6,
                        CornerRadius = 3,
                        Color = fg,
                        VerticalOptions = LayoutOptions.Center
                    },
                    new Label
                    {
                        Text = texto,
                        FontSize = 11.5,
                        FontAttributes = FontAttributes.Bold,
                        TextColor = fg,
                        VerticalOptions = LayoutOptions.Center
                    }
                }
            }
        };
    }

    /// <summary>Esmagar e esticar + Pulsar pra confirmar (até 260 ms).</summary>
    public static async Task AnimarToqueAsync(VisualElement el)
    {
        await el.ScaleToAsync(0.95, 90, Easing.CubicOut);
        await el.ScaleToAsync(1.0, 170, Easing.SpringOut);
    }

    /// <summary>Entrada em sequência suave (até 340 ms).</summary>
    public static async Task AnimarEntradaAsync(VisualElement el, int ordem = 0)
    {
        el.Opacity = 0;
        el.TranslationY = 12;
        if (ordem > 0) await Task.Delay(Math.Min(ordem * 28, 140));
        await Task.WhenAll(
            el.FadeToAsync(1, 240, Easing.CubicOut),
            el.TranslateToAsync(0, 0, 280, Easing.CubicOut));
    }
}
