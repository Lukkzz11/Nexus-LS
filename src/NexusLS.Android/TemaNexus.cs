using Microsoft.Maui.Controls.Shapes;

namespace NexusLS.Android;

/// <summary>
/// Tokens de cor da família Nexus Hub (claro padrão, sem neon, sem degradê)
/// e helpers de micro-animação (até 350 ms, Limite de Doherty).
/// </summary>
public static class TemaNexus
{
    public static readonly Color Fundo = Color.FromArgb("#F4F6F9");
    public static readonly Color Painel = Color.FromArgb("#FFFFFF");
    public static readonly Color Cab = Color.FromArgb("#F8FAFC");
    public static readonly Color Hover = Color.FromArgb("#F1F5F9");
    public static readonly Color Borda = Color.FromArgb("#E3E7ED");
    public static readonly Color BordaCampo = Color.FromArgb("#C9D1DB");
    public static readonly Color Texto = Color.FromArgb("#0F172A");
    public static readonly Color Suave = Color.FromArgb("#475569");
    public static readonly Color Leve = Color.FromArgb("#64748B");

    public static readonly Color Prim = Color.FromArgb("#0067B8");
    public static readonly Color Sel = Color.FromArgb("#E0EDF8");
    public static readonly Color SelSuave = Color.FromArgb("#F0F6FC");
    public static readonly Color Navy = Color.FromArgb("#0D1526");

    public static readonly Color Ok = Color.FromArgb("#15803D");
    public static readonly Color OkSuave = Color.FromArgb("#ECFDF3");
    public static readonly Color Aviso = Color.FromArgb("#B45309");
    public static readonly Color AvisoSuave = Color.FromArgb("#FEF3C7");
    public static readonly Color Perigo = Color.FromArgb("#DC2626");
    public static readonly Color PerigoSuave = Color.FromArgb("#FEE2E2");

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
