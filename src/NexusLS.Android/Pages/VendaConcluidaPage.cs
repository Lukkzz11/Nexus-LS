using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;
using NexusLS.Android.Servicos;

namespace NexusLS.Android.Pages;

/// <summary>
/// Tela animada de Venda Concluída (seção 3 do redesign):
/// Check verde com animação de entrada, resumo da venda, botão principal Enviar PDF no WhatsApp,
/// Comprovante de presente (sem preços) e + Nova venda.
/// </summary>
public sealed class VendaConcluidaPage : ContentPage
{
    private readonly Border _checkCircle;
    private readonly Label _lblValor;

    public VendaConcluidaPage(VendaMobile venda, Action aoNovaVenda)
    {
        Shell.SetNavBarIsVisible(this, false);
        BackgroundColor = TemaNexus.Fundo;

        _checkCircle = new Border
        {
            WidthRequest = 80,
            HeightRequest = 80,
            BackgroundColor = TemaNexus.Ok,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 40 },
            HorizontalOptions = LayoutOptions.Center,
            Content = new Label
            {
                Text = "✓",
                FontSize = 38,
                FontAttributes = FontAttributes.Bold,
                TextColor = Colors.White,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            }
        };

        var ehPix = venda.FormaPagamento.Contains("Pix", StringComparison.OrdinalIgnoreCase);
        var selo = TemaNexus.CriarSelo(ehPix ? "Pix recebido · confirmado" : "Venda concluída", "ok");
        selo.HorizontalOptions = LayoutOptions.Center;

        _lblValor = new Label
        {
            Text = DadosLocais.FormatarMoeda(venda.Total),
            FontSize = 34,
            FontAttributes = FontAttributes.Bold,
            TextColor = TemaNexus.Texto,
            HorizontalTextAlignment = TextAlignment.Center
        };

        var cardResumo = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Padding = new Thickness(16, 12),
            Content = new VerticalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    Linha("Venda", $"#{venda.Id}"),
                    Linha("Cliente", venda.Cliente),
                    Linha("Pagamento", venda.FormaPagamento),
                    Linha("Peças", $"{venda.Itens.Sum(i => i.Quantidade)} unidade(s)"),
                    Linha("Estoque", "Baixado no Firebase ✓", TemaNexus.Ok)
                }
            }
        };

        var btnWhats = new Button
        {
            Text = "Enviar PDF no WhatsApp",
            BackgroundColor = TemaNexus.Ok,
            TextColor = Colors.White,
            CornerRadius = 12,
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 50
        };
        btnWhats.Clicked += async (_, _) =>
        {
            await TemaNexus.AnimarToqueAsync(btnWhats);
            await GeradorPdfAndroid.CompartilharComprovanteAsync(venda);
        };

        var btnPresente = new Button
        {
            Text = "Comprovante de presente (sem preços)",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto,
            BorderColor = TemaNexus.BordaCampo,
            BorderWidth = 1,
            CornerRadius = 12,
            FontSize = 13.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 44
        };
        btnPresente.Clicked += async (_, _) =>
        {
            await TemaNexus.AnimarToqueAsync(btnPresente);
            await GeradorPdfAndroid.CompartilharComprovantePresenteAsync(venda);
        };

        var btnNova = new Button
        {
            Text = "+ Fazer nova venda",
            BackgroundColor = TemaNexus.SelSuave,
            TextColor = TemaNexus.Prim,
            BorderColor = TemaNexus.Prim,
            BorderWidth = 1,
            CornerRadius = 12,
            FontSize = 14,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 46
        };
        btnNova.Clicked += async (_, _) =>
        {
            await Navigation.PopModalAsync();
            aoNovaVenda();
        };

        var btnFechar = new Button
        {
            Text = "Voltar ao Início",
            BackgroundColor = Colors.Transparent,
            TextColor = TemaNexus.Suave,
            FontSize = 13.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 40
        };
        btnFechar.Clicked += async (_, _) => await Navigation.PopModalAsync();

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(20, 36, 20, 28),
                Spacing = 14,
                Children =
                {
                    _checkCircle,
                    selo,
                    _lblValor,
                    cardResumo,
                    btnWhats,
                    btnPresente,
                    btnNova,
                    btnFechar
                }
            }
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _checkCircle.Scale = 0.5;
        _checkCircle.Opacity = 0;
        await Task.WhenAll(
            _checkCircle.ScaleToAsync(1.08, 220, Easing.CubicOut),
            _checkCircle.FadeToAsync(1, 180, Easing.CubicOut));
        await _checkCircle.ScaleToAsync(1.0, 180, Easing.SpringOut);
        await _lblValor.ScaleToAsync(1.05, 110, Easing.CubicOut);
        await _lblValor.ScaleToAsync(1.0, 140, Easing.SpringOut);
    }

    private static Grid Linha(string rotulo, string valor, Color? corValor = null)
    {
        var g = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        g.Add(new Label { Text = rotulo, FontSize = 13, TextColor = TemaNexus.Leve }, 0, 0);
        g.Add(new Label { Text = valor, FontSize = 13.5, FontAttributes = FontAttributes.Bold, TextColor = corValor ?? TemaNexus.Texto, HorizontalTextAlignment = TextAlignment.End }, 1, 0);
        return g;
    }
}
