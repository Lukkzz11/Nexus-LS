using Microsoft.Maui.Controls.Shapes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Views;

/// <summary>
/// Central de Documentos integrada ao Nexus Mobile + Relatórios oficiais em PDF.
/// Permite abrir a Central de Documentos (scanner IA + Google Drive), capturar foto/PDF local
/// e gerar/compartilhar os relatórios oficiais da loja.
/// </summary>
public sealed class DocsView : ContentView
{
    private const string UrlCentralDocumentos = "https://central-documentos-gamma.vercel.app";

    private readonly Func<RelatorioMobile, Task> _aoCompartilharRelatorio;
    private readonly Action<string> _mostrarToast;
    private readonly VerticalStackLayout _relatoriosStack;

    public DocsView(Func<RelatorioMobile, Task> aoCompartilharRelatorio, Action<string> mostrarToast)
    {
        _aoCompartilharRelatorio = aoCompartilharRelatorio;
        _mostrarToast = mostrarToast;

        var btnCentralWeb = new Button
        {
            Text = "Abrir Central de Documentos (Scanner IA + Drive)",
            BackgroundColor = TemaNexus.Prim,
            TextColor = Colors.White,
            CornerRadius = 8,
            FontSize = 13.5,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 46
        };
        btnCentralWeb.Clicked += async (_, _) =>
        {
            try
            {
                await Browser.Default.OpenAsync(UrlCentralDocumentos, BrowserLaunchMode.SystemPreferred);
            }
            catch
            {
                _mostrarToast("Não consegui abrir a Central de Documentos.");
            }
        };

        var btnEscanearFoto = new Button
        {
            Text = "Tirar foto de documento (Câmera)",
            BackgroundColor = TemaNexus.Painel,
            TextColor = TemaNexus.Texto,
            BorderColor = TemaNexus.BordaCampo,
            BorderWidth = 1,
            CornerRadius = 8,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            HeightRequest = 42
        };
        btnEscanearFoto.Clicked += async (_, _) =>
        {
            try
            {
                var foto = await MediaPicker.Default.CapturePhotoAsync();
                if (foto is null) return;
                await Share.Default.RequestAsync(new ShareFileRequest
                {
                    Title = "Enviar documento escaneado",
                    File = new ShareFile(foto.FullPath)
                });
            }
            catch
            {
                _mostrarToast("Câmera indisponível neste aparelho.");
            }
        };

        var painelCentral = new Border
        {
            BackgroundColor = TemaNexus.Painel,
            Stroke = TemaNexus.Borda,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Padding = new Thickness(14, 14),
            Content = new VerticalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    new Label { Text = "Central de Documentos", FontSize = 15.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                    new Label { Text = "Escanear notas, boletos e comprovantes com classificação por IA e envio direto para as pastas do Google Drive.", FontSize = 12.5, TextColor = TemaNexus.Suave },
                    btnCentralWeb,
                    btnEscanearFoto
                }
            }
        };

        _relatoriosStack = new VerticalStackLayout { Spacing = 10 };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(16, 12, 16, 24),
                Spacing = 14,
                Children =
                {
                    new VerticalStackLayout
                    {
                        Spacing = 2,
                        Children =
                        {
                            new Label { Text = "Documentos e Relatórios", FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                            new Label { Text = "Central de Documentos + PDFs oficiais do Nexus", FontSize = 12, TextColor = TemaNexus.Leve }
                        }
                    },
                    painelCentral,
                    new Label { Text = "Relatórios oficiais em PDF", FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto, Margin = new Thickness(0, 4, 0, -4) },
                    _relatoriosStack
                }
            }
        };

        Atualizar();
    }

    public void Atualizar()
    {
        _relatoriosStack.Children.Clear();
        foreach (var r in DadosLocais.Relatorios)
        {
            var linhas = r.GerarLinhas();
            var total = r.ObterTotal();

            var linhasStack = new VerticalStackLayout { Spacing = 4, Margin = new Thickness(0, 6, 0, 6) };
            foreach (var (k, v) in linhas)
            {
                var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
                row.Add(new Label { Text = k, FontSize = 12.5, TextColor = TemaNexus.Suave }, 0, 0);
                row.Add(new Label { Text = v, FontSize = 12.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto }, 1, 0);
                linhasStack.Children.Add(row);
            }

            var btnPdf = new Button
            {
                Text = "Gerar e compartilhar PDF",
                BackgroundColor = TemaNexus.Prim,
                TextColor = Colors.White,
                CornerRadius = 8,
                FontSize = 13,
                FontAttributes = FontAttributes.Bold,
                HeightRequest = 40
            };
            var relLocal = r;
            btnPdf.Clicked += async (_, _) => await _aoCompartilharRelatorio(relLocal);

            var totalRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
            totalRow.Add(new Label { Text = "Total", FontSize = 13.5, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto }, 0, 0);
            totalRow.Add(new Label { Text = total, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Prim }, 1, 0);

            _relatoriosStack.Children.Add(new Border
            {
                BackgroundColor = TemaNexus.Painel,
                Stroke = TemaNexus.Borda,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 12 },
                Padding = new Thickness(14, 12),
                Content = new VerticalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        new Label { Text = r.Titulo, FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = TemaNexus.Texto },
                        new Label { Text = r.Subtitulo, FontSize = 12, TextColor = TemaNexus.Leve },
                        linhasStack,
                        new BoxView { HeightRequest = 1, Color = TemaNexus.Borda },
                        totalRow,
                        new BoxView { HeightRequest = 4, Color = Colors.Transparent },
                        btnPdf
                    }
                }
            });
        }
    }
}
