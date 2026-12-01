using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using NexusLS.BarTender.Models.Designer;
using NexusLS.BarTender.Services;
using NexusLS.BarTender.ViewModels;

namespace NexusLS.BarTender.Views.Designer;

public partial class DesignerView
{
    private void DesenharReguas()
    {
        if (VM == null || ReguaHorizontalCanvas == null || ReguaVerticalCanvas == null) return;

        ReguaHorizontalCanvas.Children.Clear();
        ReguaVerticalCanvas.Children.Clear();

        var zoom = VM.ZoomNivel;
        var largMm = VM.Modelo.LarguraMm;
        var altMm = VM.Modelo.AlturaMm;

        var largDip = EditorDesenhoService.Dip(largMm) * zoom;
        var altDip = EditorDesenhoService.Dip(altMm) * zoom;

        ReguaHorizontalCanvas.Width = largDip;
        ReguaVerticalCanvas.Height = altDip;

        var pincelTicks = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)); // slate-400
        var pincelTexto = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69)); // slate-600

        // Destaca nas réguas a faixa ocupada pelo elemento selecionado
        if (VM.ElementoSelecionado != null)
        {
            var sel = VM.ElementoSelecionado;
            var faixaH = new Rectangle
            {
                Width = Math.Max(2, EditorDesenhoService.Dip(sel.Largura) * zoom),
                Height = 24,
                Fill = new SolidColorBrush(Color.FromArgb(0x28, 0x25, 0x63, 0xEB))
            };
            Canvas.SetLeft(faixaH, EditorDesenhoService.Dip(sel.X) * zoom);
            Canvas.SetTop(faixaH, 0);
            ReguaHorizontalCanvas.Children.Add(faixaH);

            var faixaV = new Rectangle
            {
                Width = 24,
                Height = Math.Max(2, EditorDesenhoService.Dip(sel.Altura) * zoom),
                Fill = new SolidColorBrush(Color.FromArgb(0x28, 0x25, 0x63, 0xEB))
            };
            Canvas.SetLeft(faixaV, 0);
            Canvas.SetTop(faixaV, EditorDesenhoService.Dip(sel.Y) * zoom);
            ReguaVerticalCanvas.Children.Add(faixaV);
        }

        // Régua Horizontal (X em mm)
        for (int mm = 0; mm <= (int)Math.Ceiling(largMm); mm++)
        {
            var xDip = EditorDesenhoService.Dip(mm) * zoom;
            double tickHeight = (mm % 10 == 0) ? 12 : (mm % 5 == 0) ? 7 : 4;

            var linha = new Line
            {
                X1 = xDip,
                Y1 = 24 - tickHeight,
                X2 = xDip,
                Y2 = 24,
                Stroke = pincelTicks,
                StrokeThickness = (mm % 10 == 0) ? 1.0 : 0.6
            };
            ReguaHorizontalCanvas.Children.Add(linha);

            if (mm % 10 == 0 && mm > 0 && mm < largMm)
            {
                var txt = new TextBlock
                {
                    Text = mm.ToString(),
                    FontSize = 9,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = pincelTexto
                };
                Canvas.SetLeft(txt, xDip + 2);
                Canvas.SetTop(txt, 2);
                ReguaHorizontalCanvas.Children.Add(txt);
            }
        }

        // Régua Vertical (Y em mm)
        for (int mm = 0; mm <= (int)Math.Ceiling(altMm); mm++)
        {
            var yDip = EditorDesenhoService.Dip(mm) * zoom;
            double tickWidth = (mm % 10 == 0) ? 12 : (mm % 5 == 0) ? 7 : 4;

            var linha = new Line
            {
                X1 = 24 - tickWidth,
                Y1 = yDip,
                X2 = 24,
                Y2 = yDip,
                Stroke = pincelTicks,
                StrokeThickness = (mm % 10 == 0) ? 1.0 : 0.6
            };
            ReguaVerticalCanvas.Children.Add(linha);

            if (mm % 10 == 0 && mm > 0 && mm < altMm)
            {
                var txt = new TextBlock
                {
                    Text = mm.ToString(),
                    FontSize = 8.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = pincelTexto
                };
                Canvas.SetLeft(txt, 2);
                Canvas.SetTop(txt, yDip + 2);
                ReguaVerticalCanvas.Children.Add(txt);
            }
        }
    }

    private void CanvasScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        // Alinha os offsets das réguas conforme o scroll da bancada
        if (ReguaHorizontalCanvas != null && CanvasScrollViewer != null)
        {
            var transformH = new TranslateTransform(-CanvasScrollViewer.HorizontalOffset + 32, 0);
            ReguaHorizontalCanvas.RenderTransform = transformH;
        }

        if (ReguaVerticalCanvas != null && CanvasScrollViewer != null)
        {
            var transformV = new TranslateTransform(0, -CanvasScrollViewer.VerticalOffset + 32);
            ReguaVerticalCanvas.RenderTransform = transformV;
        }
    }

    private FrameworkElement CriarVisualElemento(ElementoDesign el)
    {
        var xDip = EditorDesenhoService.Dip(el.X);
        var yDip = EditorDesenhoService.Dip(el.Y);
        var largDip = Math.Max(EditorDesenhoService.Dip(el.Largura), 4);
        var altDip = Math.Max(EditorDesenhoService.Dip(el.Altura), 2);

        var container = new Border
        {
            Width = largDip,
            Height = altDip,
            Tag = el,
            Background = Brushes.Transparent,
            Cursor = Cursors.SizeAll
        };

        Canvas.SetLeft(container, xDip);
        Canvas.SetTop(container, yDip);

        if (el.Rotacao != 0)
        {
            container.RenderTransformOrigin = new Point(0.5, 0.5);
            container.RenderTransform = new RotateTransform(el.Rotacao);
        }

        UIElement conteudo;

        switch (el.Tipo)
        {
            case TipoElemento.Texto:
                var tamAtivo = VM?.TamanhoParaTeste;
                var textoBase = (VM?.MostrarDadosReais ?? true)
                    ? EditorDesenhoService.ResolverTexto(el, VM?.ProdutoAtual, tamAtivo, VM?.NomeLoja ?? "NEXUS LS")
                    : el.Texto;
                var textoExibicao = EditorDesenhoService.AplicarEspacamento(textoBase, el.EspacamentoLetras);

                var txt = new TextBlock
                {
                    Text = textoExibicao,
                    FontFamily = new FontFamily(!string.IsNullOrWhiteSpace(el.Fonte) ? el.Fonte : "Segoe UI"),
                    FontSize = el.TamanhoFonte,
                    FontWeight = el.Negrito ? FontWeights.Bold : FontWeights.Normal,
                    FontStyle = el.Italico ? FontStyles.Italic : FontStyles.Normal,
                    TextAlignment = el.Alinhamento,
                    TextTrimming = TextTrimming.WordEllipsis,
                    Foreground = EditorDesenhoService.ConverterCor(el.CorTexto, Brushes.Black),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false
                };

                if (el.Riscado)
                {
                    txt.TextDecorations = TextDecorations.Strikethrough;
                }

                conteudo = txt;
                break;

            case TipoElemento.Imagem:
                var imgCtrl = new Image
                {
                    Stretch = el.ManterProporcao ? Stretch.Uniform : Stretch.Fill,
                    IsHitTestVisible = false
                };

                if (!string.IsNullOrWhiteSpace(el.ImagemBase64))
                {
                    try
                    {
                        var bytes = Convert.FromBase64String(el.ImagemBase64);
                        var ms = new System.IO.MemoryStream(bytes);
                        var bi = new System.Windows.Media.Imaging.BitmapImage();
                        bi.BeginInit();
                        bi.StreamSource = ms;
                        bi.EndInit();
                        imgCtrl.Source = bi;
                    }
                    catch (Exception exLog) { NexusLS.BarTender.App.Log($"DesignerView.xaml #1: {exLog.Message}"); }
                }
                else
                {
                    var placeholderStack = new StackPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    placeholderStack.Children.Add(new Wpf.Ui.Controls.SymbolIcon
                    {
                        Symbol = Wpf.Ui.Controls.SymbolRegular.Image24,
                        FontSize = Math.Max(12, Math.Min(22, altDip * 0.4)),
                        Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
                        HorizontalAlignment = HorizontalAlignment.Center
                    });
                    placeholderStack.Children.Add(new TextBlock
                    {
                        Text = "Logotipo",
                        FontSize = 8,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 2, 0, 0)
                    });

                    var bordaPlaceholder = new Border
                    {
                        BorderBrush = new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1)),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(2),
                        Background = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC)),
                        Child = placeholderStack
                    };
                    conteudo = bordaPlaceholder;
                    container.Child = conteudo;
                    ConfigurarEventosElemento(container, el);
                    return container;
                }

                conteudo = imgCtrl;
                break;

            case TipoElemento.CodigoBarras:
                var cod = EditorDesenhoService.ResolverCodigo(el, VM?.ProdutoAtual, VM?.TamanhoParaTeste);
                // Mesmo desenho vetorial da impressão: a tela mostra as barras na largura em que vão sair.
                var barras = new DrawingGroup();
                using (var dcBarras = barras.Open())
                {
                    var comTexto = el.MostrarTextoLegivel && el.TipoCodigo != TipoSimboloCodigo.QrCode;
                    var area = new Rect(EditorDesenhoService.Dip(el.X), EditorDesenhoService.Dip(el.Y),
                        largDip, Math.Max(6.0, altDip - (comTexto ? 10.0 : 0.0)));
                    var etiqueta = new Size(
                        EditorDesenhoService.Dip(VM?.Modelo.LarguraMm ?? el.X * 2 + el.Largura),
                        EditorDesenhoService.Dip(VM?.Modelo.AlturaMm ?? el.Y * 2 + el.Altura));

                    dcBarras.PushTransform(new TranslateTransform(-area.X, -area.Y));
                    dcBarras.DrawRectangle(Brushes.Transparent, null, area);
                    BarrasVetoriais.Desenhar(dcBarras, cod, el.TipoCodigo, area, etiqueta, default);
                    dcBarras.Pop();
                }

                var gridBarcode = new Grid { IsHitTestVisible = false };
                gridBarcode.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

                var imgBarcode = new Image
                {
                    Source = new DrawingImage(barras),
                    // Código comprido pode usar a margem da etiqueta: a prévia passa da caixa como na impressão.
                    Margin = barras.Bounds.IsEmpty
                        ? default
                        : new Thickness(barras.Bounds.Left, 0, largDip - barras.Bounds.Right, 0),
                    Stretch = Stretch.Fill
                };
                Grid.SetRow(imgBarcode, 0);
                gridBarcode.Children.Add(imgBarcode);

                if (el.MostrarTextoLegivel && el.TipoCodigo != TipoSimboloCodigo.QrCode)
                {
                    gridBarcode.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var txtLegivel = new TextBlock
                    {
                        Text = cod,
                        FontSize = Math.Clamp(altDip * 0.28, 6.5, 9.5),
                        FontFamily = new FontFamily("Segoe UI, Consolas"),
                        TextAlignment = TextAlignment.Center,
                        Foreground = Brushes.Black,
                        Margin = new Thickness(0, 1, 0, 0)
                    };
                    Grid.SetRow(txtLegivel, 1);
                    gridBarcode.Children.Add(txtLegivel);
                }
                conteudo = gridBarcode;
                break;

            case TipoElemento.Retangulo:
                var raioDip = EditorDesenhoService.Dip(el.RaioCanto);
                conteudo = new Rectangle
                {
                    RadiusX = raioDip,
                    RadiusY = raioDip,
                    Stroke = EditorDesenhoService.ConverterCor(el.CorTexto, Brushes.Black),
                    StrokeThickness = Math.Max(0.5, el.EspessuraBorda * 0.8),
                    Fill = el.Preenchido ? EditorDesenhoService.ConverterCor(el.CorFundo, Brushes.Black) : Brushes.Transparent,
                    IsHitTestVisible = false
                };
                break;

            case TipoElemento.Linha:
                conteudo = new Line
                {
                    X1 = 0,
                    Y1 = altDip / 2,
                    X2 = largDip,
                    Y2 = altDip / 2,
                    Stroke = EditorDesenhoService.ConverterCor(el.CorTexto, Brushes.Black),
                    StrokeThickness = Math.Max(0.5, el.EspessuraBorda * 0.8),
                    IsHitTestVisible = false
                };
                break;

            default:
                conteudo = new Border { Background = Brushes.LightGray };
                break;
        }

        container.Child = conteudo;
        ConfigurarEventosElemento(container, el);
        return container;
    }
}
