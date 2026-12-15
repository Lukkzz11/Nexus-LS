using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;
using NexusLS.Core.Pdf;
using ZXing.Net.Maui;
using ZXing.Net.Maui.Controls;

namespace NexusLS.Android.Pages;

/// <summary>
/// Tela cheia do QR Code Pix para o cliente pagar na hora da venda (seção 14.7 do NEXUS_MOBILE.md).
/// Usa PixCopiaECola.cs (BR Code estático do Banco Central) + BarcodeGeneratorView do ZXing.
/// A venda só é gravada no Firebase depois que o operador confirma "Recebi o Pix — registrar a venda".
/// </summary>
public sealed class PixQrPage : ContentPage
{
    private readonly TaskCompletionSource<bool> _tcs = new();
    public Task<bool> Confirmado => _tcs.Task;

    public PixQrPage(decimal valorPix, string chavePix, string nomeLoja, string cidadeLoja)
    {
        Title = "Receber por Pix";
        BackgroundColor = Colors.White;

        var valorCentavos = (long)Math.Round(valorPix * 100m, 0, MidpointRounding.AwayFromZero);
        var copiaECola = PixCopiaECola.Montar(chavePix, nomeLoja, cidadeLoja, valorCentavos);

        var qrView = new BarcodeGeneratorView
        {
            Format = BarcodeFormat.QrCode,
            Value = copiaECola,
            ForegroundColor = Colors.Black,
            BackgroundColor = Colors.White,
            WidthRequest = 250,
            HeightRequest = 250,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        };

        var btnCopiar = new Button
        {
            Text = "Copiar código Pix",
            BackgroundColor = TemaNexus.SelSuave,
            TextColor = TemaNexus.Prim,
            BorderColor = TemaNexus.Prim,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 13.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 44
        };
        btnCopiar.Clicked += async (_, _) =>
        {
            await Clipboard.Default.SetTextAsync(copiaECola);
            btnCopiar.Text = "✓ Código copiado!";
            await Task.Delay(1500);
            btnCopiar.Text = "Copiar código Pix";
        };

        var btnRecebi = new Button
        {
            Text = "Recebi o Pix — registrar a venda",
            BackgroundColor = TemaNexus.Ok,
            TextColor = Colors.White,
            CornerRadius = 10,
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 52
        };
        btnRecebi.Clicked += (_, _) => _tcs.TrySetResult(true);

        var btnCancelar = new Button
        {
            Text = "Cancelar",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Suave,
            BorderColor = TemaNexus.BordaCampo,
            BorderWidth = 1,
            CornerRadius = 8,
            HeightRequest = 44
        };
        btnCancelar.Clicked += (_, _) => _tcs.TrySetResult(false);

        var seloAguardando = TemaNexus.CriarSelo("● Aguardando pagamento...", "info");
        seloAguardando.HorizontalOptions = LayoutOptions.Center;

        var molduraQr = new Border
        {
            BackgroundColor = Colors.White,
            Stroke = TemaNexus.Prim,
            StrokeThickness = 2,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Padding = 14,
            HorizontalOptions = LayoutOptions.Center,
            Content = qrView
        };

        if (!AnimacoesNexus.ReduzirMovimento)
        {
            _ = Task.Run(async () =>
            {
                for (int i = 0; i < 40; i++)
                {
                    await MainThread.InvokeOnMainThreadAsync(() => molduraQr.ScaleToAsync(1.03, 700, Easing.SinInOut));
                    await MainThread.InvokeOnMainThreadAsync(() => molduraQr.ScaleToAsync(1.0, 700, Easing.SinInOut));
                }
            });
        }

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(22, 26),
                Spacing = 14,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label { Text = "Pague com Pix", FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, HorizontalTextAlignment = TextAlignment.Center },
                    new Label { Text = nomeLoja, FontSize = 13.5, TextColor = TemaNexus.Leve, HorizontalTextAlignment = TextAlignment.Center },
                    new Label { Text = DadosLocais.FormatarMoeda(valorPix), FontSize = 34, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Prim, HorizontalTextAlignment = TextAlignment.Center },
                    seloAguardando,
                    molduraQr,
                    new Label { Text = $"Chave Pix: {chavePix}", FontSize = 12, TextColor = TemaNexus.Suave, HorizontalTextAlignment = TextAlignment.Center },
                    btnCopiar,
                    new BoxView { HeightRequest = 4, Color = Colors.Transparent },
                    btnRecebi,
                    btnCancelar
                }
            }
        };
    }

    protected override bool OnBackButtonPressed()
    {
        _tcs.TrySetResult(false);
        return base.OnBackButtonPressed();
    }
}
