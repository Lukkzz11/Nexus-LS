using Microsoft.Maui.Controls.Shapes;

namespace NexusLS.Android.Dados;

/// <summary>
/// Motor central de animações leves do Nexus Mobile (Seções A–D do PEDIDO_ANTIGRAVITY_MOBILE.md).
/// - Respeita "Reduzir movimento" do Android automaticamente.
/// - Só anima transform e opacity (60 fps fluidos).
/// </summary>
public static class AnimacoesNexus
{
    public static bool ReduzirMovimento
    {
        get
        {
#if ANDROID
            try
            {
                var ctx = global::Android.App.Application.Context;
                var scale = global::Android.Provider.Settings.Global.GetFloat(
                    ctx.ContentResolver,
                    global::Android.Provider.Settings.Global.AnimatorDurationScale,
                    1f);
                return scale <= 0.01f;
            }
            catch { return false; }
#else
            return false;
#endif
        }
    }

    /// <summary>Conta suavemente de 0 até o valor final (850ms ease-out).</summary>
    public static async Task AnimarNumeroAsync(Label lbl, decimal valorFinal, Func<decimal, string>? formatar = null)
    {
        formatar ??= DadosLocais.FormatarMoeda;
        if (ReduzirMovimento || valorFinal <= 0)
        {
            lbl.Text = formatar(valorFinal);
            return;
        }

        const int passos = 18;
        for (int i = 1; i <= passos; i++)
        {
            var t = (double)i / passos;
            var ease = 1.0 - Math.Pow(1.0 - t, 3); // cubic ease-out
            lbl.Text = formatar(valorFinal * (decimal)ease);
            await Task.Delay(32);
        }
        lbl.Text = formatar(valorFinal);
    }

    /// <summary>Anima uma barra de progresso crescendo da esquerda (scaleX 0 -> 1).</summary>
    public static async Task AnimarBarraAsync(View barra)
    {
        if (ReduzirMovimento)
        {
            barra.ScaleX = 1;
            return;
        }
        barra.AnchorX = 0;
        barra.ScaleX = 0.02;
        await barra.ScaleXToAsync(1.0, 750, Easing.CubicOut);
    }

    /// <summary>Entrada suave em cascata para cartões de lista.</summary>
    public static async Task EntradaCascataAsync(View view, int indice = 0)
    {
        if (ReduzirMovimento)
        {
            view.Opacity = 1;
            view.TranslationY = 0;
            return;
        }
        view.Opacity = 0;
        view.TranslationY = 10;
        if (indice > 0) await Task.Delay(Math.Min(indice * 45, 240));
        await Task.WhenAll(
            view.FadeToAsync(1, 220, Easing.CubicOut),
            view.TranslateToAsync(0, 0, 220, Easing.CubicOut));
    }

    /// <summary>
    /// Estado carregando no botão: bloqueia segundo toque, mostra texto de espera e vira ✓ verde por 600ms.
    /// </summary>
    public static async Task<bool> ExecutarComSpinnerAsync(Button btn, string textoCarregando, Func<Task<bool>> acao)
    {
        if (!btn.IsEnabled) return false;
        var textoOriginal = btn.Text;
        var corOriginal = btn.BackgroundColor;

        btn.IsEnabled = false;
        btn.Text = textoCarregando;
        try
        {
            var ok = await acao();
            if (ok)
            {
                btn.BackgroundColor = TemaNexus.Ok;
                btn.Text = "✓ Concluído";
                if (!ReduzirMovimento)
                {
                    await btn.ScaleToAsync(1.03, 120, Easing.CubicOut);
                    await btn.ScaleToAsync(1.0, 120, Easing.CubicOut);
                }
                await Task.Delay(550);
            }
            return ok;
        }
        finally
        {
            btn.BackgroundColor = corOriginal;
            btn.Text = textoOriginal;
            btn.IsEnabled = true;
        }
    }

    /// <summary>Cria um esqueleto cinza com pulsação suave para telas carregando.</summary>
    public static View CriarEsqueletoLista(int quantidade = 4)
    {
        var stack = new VerticalStackLayout { Spacing = 10 };
        for (int i = 0; i < quantidade; i++)
        {
            var linha1 = new BoxView { HeightRequest = 14, WidthRequest = 170, HorizontalOptions = LayoutOptions.Start, CornerRadius = 6, Color = TemaNexus.Borda };
            var linha2 = new BoxView { HeightRequest = 11, WidthRequest = 110, HorizontalOptions = LayoutOptions.Start, CornerRadius = 5, Color = TemaNexus.Cab };
            var card = new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 14 },
                Padding = new Thickness(14, 14),
                Content = new VerticalStackLayout { Spacing = 8, Children = { linha1, linha2 } }
            };
            stack.Add(card);
        }

        if (!ReduzirMovimento)
        {
            _ = Task.Run(async () =>
            {
                for (int c = 0; c < 6; c++)
                {
                    await MainThread.InvokeOnMainThreadAsync(() => stack.FadeToAsync(0.55, 550, Easing.SinInOut));
                    await MainThread.InvokeOnMainThreadAsync(() => stack.FadeToAsync(1.0, 550, Easing.SinInOut));
                }
            });
        }

        return stack;
    }
}
