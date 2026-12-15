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
    private void ConfigurarEventosElemento(FrameworkElement element, ElementoDesign el)
    {
        element.MouseLeftButtonDown += (s, e) =>
        {
            // Se a ferramenta Mão estiver ativa, qualquer clique navega a prancheta (Pan)
            if (VM != null && VM.FerramentaMaoAtiva)
            {
                _estaEmPan = true;
                _pontoInicialPan = e.GetPosition(CanvasScrollViewer);
                _offsetInicialPanH = CanvasScrollViewer.HorizontalOffset;
                _offsetInicialPanV = CanvasScrollViewer.VerticalOffset;
                CanvasScrollViewer.CaptureMouse();
                CanvasScrollViewer.Cursor = Cursors.Hand;
                e.Handled = true;
                return;
            }

            // Elementos bloqueados não podem ser selecionados ou movidos no canvas
            if (el.Bloqueado)
            {
                return;
            }

            if (e.ClickCount == 2)
            {
                if (el.Tipo == TipoElemento.Texto)
                {
                    IniciarEdicaoTextoInline(element as Border, el);
                    e.Handled = true;
                    return;
                }
                else if (el.Tipo == TipoElemento.Imagem)
                {
                    VM?.TrocarImagemElementoCommand.Execute(null);
                    e.Handled = true;
                    return;
                }
            }

            // Seleção múltipla com SHIFT ou CTRL + clique (alterna o elemento na seleção)
            if ((Keyboard.Modifiers & (ModifierKeys.Shift | ModifierKeys.Control)) != 0)
            {
                el.IsSelected = !el.IsSelected;
                if (VM != null)
                {
                    VM.ElementoSelecionado = el.IsSelected ? el : VM.Modelo.Elementos.LastOrDefault(i => i.IsSelected);
                }
                ReconstruirCanvas();
                e.Handled = true;
                return;
            }

            e.Handled = true;
            this.Focus();

            // Clicar num elemento que já faz parte de uma seleção múltipla move o grupo todo
            var selecionadosAgora = VM?.Modelo.Elementos.Where(i => i.IsSelected && i.Visivel && !i.Bloqueado).ToList();
            if (el.IsSelected && selecionadosAgora != null && selecionadosAgora.Count > 1)
            {
                _origensArrasteMulti = selecionadosAgora.Select(i => (i, i.X, i.Y)).ToList();
            }
            else
            {
                _origensArrasteMulti = null;
                VM?.SelecionarElemento(el);
            }

            _estaArrastando = true;
            _elementoSendoArrastado = el;
            if (VM != null) VM.EmOperacaoInterativa = true;
            _pontoInicialClique = e.GetPosition(EditorCanvas);
            _origemXMm = el.X;
            _origemYMm = el.Y;
            element.CaptureMouse();
        };

        element.MouseMove += (s, e) =>
        {
            if (_estaArrastando && _elementoSendoArrastado == el && _origensArrasteMulti != null)
            {
                MoverSelecaoMultipla(e.GetPosition(EditorCanvas));
                return;
            }

            if (_estaArrastando && _elementoSendoArrastado == el)
            {
                var pontoAtual = e.GetPosition(EditorCanvas);
                var dxMm = EditorDesenhoService.Mm(pontoAtual.X - _pontoInicialClique.X);
                var dyMm = EditorDesenhoService.Mm(pontoAtual.Y - _pontoInicialClique.Y);

                // Comportamento CorelDRAW: SHIFT durante o movimento restringe em linha reta (horizontal ou vertical)
                if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
                {
                    if (Math.Abs(dxMm) >= Math.Abs(dyMm))
                    {
                        dyMm = 0;
                    }
                    else
                    {
                        dxMm = 0;
                    }
                }

                // Snap suave de 0.5 mm ou contínuo
                var step = (VM?.SnapGrade ?? true) ? 0.5 : 0.1;
                var novoX = Math.Round((_origemXMm + dxMm) / step) * step;
                var novoY = Math.Round((_origemYMm + dyMm) / step) * step;

                var largFolha = VM?.Modelo.LarguraMm ?? 50.0;
                var altFolha = VM?.Modelo.AlturaMm ?? 30.0;

                // Margem livre para permitir reposicionar elementos
                var margemLivre = 20.0;
                var limiteX = largFolha + margemLivre;
                var limiteY = altFolha + margemLivre;
                novoX = Math.Clamp(novoX, -margemLivre, limiteX);
                novoY = Math.Clamp(novoY, -margemLivre, limiteY);

                // Guias Magnéticas Inteligentes (Smart Guides) quando o Imã está ativo
                double? snapGuiaXMm = null;
                double? snapGuiaYMm = null;

                if (VM?.SnapGrade ?? true)
                {
                    var centroXEl = novoX + (el.Largura / 2.0);
                    var centroYEl = novoY + (el.Altura / 2.0);
                    var centroXFolha = largFolha / 2.0;
                    var centroYFolha = altFolha / 2.0;

                    if (Math.Abs(centroXEl - centroXFolha) <= 0.8)
                    {
                        novoX = Math.Round(centroXFolha - (el.Largura / 2.0), 1);
                        snapGuiaXMm = centroXFolha;
                    }
                    if (Math.Abs(centroYEl - centroYFolha) <= 0.8)
                    {
                        novoY = Math.Round(centroYFolha - (el.Altura / 2.0), 1);
                        snapGuiaYMm = centroYFolha;
                    }

                    // 8.5, "Guias que encaixam": também alinha com as bordas e o centro dos outros itens da etiqueta.
                    if (VM?.Modelo is { } modeloAtual)
                    {
                        foreach (var outro in modeloAtual.Elementos)
                        {
                            if (ReferenceEquals(outro, el)) continue;
                            if (snapGuiaXMm is null)
                            {
                                var alvo = AlinharComOutro(novoX, el.Largura, outro.X, outro.Largura);
                                if (alvo is { } a) { novoX = Math.Round(novoX + a.Ajuste, 1); snapGuiaXMm = a.Guia; }
                            }
                            if (snapGuiaYMm is null)
                            {
                                var alvo = AlinharComOutro(novoY, el.Altura, outro.Y, outro.Altura);
                                if (alvo is { } a) { novoY = Math.Round(novoY + a.Ajuste, 1); snapGuiaYMm = a.Guia; }
                            }
                        }
                    }
                }

                AtualizarGuiasMagneticas(snapGuiaXMm, snapGuiaYMm, largFolha, altFolha);

                el.X = novoX;
                el.Y = novoY;

                Canvas.SetLeft(element, EditorDesenhoService.Dip(el.X));
                Canvas.SetTop(element, EditorDesenhoService.Dip(el.Y));

                _camadaAdorner?.Update();
                DesenharReguas();

                VM?.AtualizarCoordenadasMouse(novoX, novoY);
            }
        };

        element.MouseLeftButtonUp += (s, e) =>
        {
            if (_estaArrastando)
            {
                var eraMulti = _origensArrasteMulti != null;
                _origensArrasteMulti = null;
                _estaArrastando = false;
                _elementoSendoArrastado = null;
                element.ReleaseMouseCapture();
                OcultarGuiasMagneticas();
                if (VM != null) VM.EmOperacaoInterativa = false;
                _camadaAdorner?.Update();
                DesenharReguas();
                VM?.RegistrarSnapshot();
                VM?.AtualizarPreview();
                if (eraMulti) ReconstruirCanvas();
            }
        };
    }

    private void MoverSelecaoMultipla(Point pontoAtual)
    {
        if (_origensArrasteMulti == null || VM == null) return;

        var dxMm = EditorDesenhoService.Mm(pontoAtual.X - _pontoInicialClique.X);
        var dyMm = EditorDesenhoService.Mm(pontoAtual.Y - _pontoInicialClique.Y);
        if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
        {
            if (Math.Abs(dxMm) >= Math.Abs(dyMm)) dyMm = 0; else dxMm = 0;
        }

        var step = VM.SnapGrade ? 0.5 : 0.1;
        foreach (var (alvo, x0, y0) in _origensArrasteMulti)
        {
            var (x, y) = Bancada.Prender(
                Math.Round((x0 + dxMm) / step) * step,
                Math.Round((y0 + dyMm) / step) * step,
                VM.Modelo.LarguraMm, VM.Modelo.AlturaMm);
            alvo.X = x;
            alvo.Y = y;

            foreach (UIElement filho in EditorCanvas.Children)
            {
                if (filho is FrameworkElement fe && ReferenceEquals(fe.Tag, alvo))
                {
                    Canvas.SetLeft(fe, EditorDesenhoService.Dip(alvo.X));
                    Canvas.SetTop(fe, EditorDesenhoService.Dip(alvo.Y));
                    break;
                }
            }
        }

        _camadaAdorner?.Update();
        DesenharReguas();
    }

    /// <summary>
    /// Compara começo, meio e fim do item arrastado com os do outro item (num eixo só). Se algum está a menos de 0,8 mm,
    /// devolve quanto mover e onde fica a guia.
    /// </summary>
    private static (double Ajuste, double Guia)? AlinharComOutro(double inicio, double tamanho, double inicioOutro, double tamanhoOutro)
    {
        (double Ajuste, double Guia)? melhor = null;
        foreach (var meu in new[] { 0.0, tamanho / 2.0, tamanho })
            foreach (var dele in new[] { 0.0, tamanhoOutro / 2.0, tamanhoOutro })
            {
                var dif = (inicioOutro + dele) - (inicio + meu);
                if (Math.Abs(dif) <= 0.8 && (melhor is null || Math.Abs(dif) < Math.Abs(melhor.Value.Ajuste)))
                    melhor = (dif, inicioOutro + dele);
            }
        return melhor;
    }

    private TextBlock? _rotuloGuiaV, _rotuloGuiaH;

    /// <summary>Medida da guia em mm, ao lado dela (o tamanho do texto acompanha o zoom para ficar sempre legível).</summary>
    private void MostrarRotuloDaGuia(ref TextBlock? rotulo, double? mm, double x, double y)
    {
        if (EditorCanvas == null) return;
        if (mm is null)
        {
            if (rotulo != null) EditorCanvas.Children.Remove(rotulo);
            return;
        }
        var zoom = Math.Max(VM?.ZoomNivel ?? 1.0, 0.01);
        rotulo ??= new TextBlock
        {
            Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(0xEC, 0x48, 0x99)),
            Padding = new Thickness(4, 1, 4, 1), FontWeight = FontWeights.SemiBold, IsHitTestVisible = false,
        };
        rotulo.FontSize = 10 / zoom;
        rotulo.Text = $"{mm.Value:0.#} mm";
        Canvas.SetLeft(rotulo, x);
        Canvas.SetTop(rotulo, y);
        if (!EditorCanvas.Children.Contains(rotulo)) EditorCanvas.Children.Add(rotulo);
    }

    private void AtualizarGuiasMagneticas(double? xMm, double? yMm, double largFolhaMm, double altFolhaMm)
    {
        if (EditorCanvas == null) return;
        MostrarRotuloDaGuia(ref _rotuloGuiaV, xMm, xMm.HasValue ? EditorDesenhoService.Dip(xMm.Value) + 2 : 0, 2);
        MostrarRotuloDaGuia(ref _rotuloGuiaH, yMm, 2, yMm.HasValue ? EditorDesenhoService.Dip(yMm.Value) + 2 : 0);

        if (xMm.HasValue)
        {
            _guiaMagneticaV ??= new Line
            {
                Stroke = new SolidColorBrush(Color.FromRgb(0xEC, 0x48, 0x99)), // magenta/rosa de precisão
                StrokeThickness = 0.9,
                StrokeDashArray = new DoubleCollection { 3, 2 },
                IsHitTestVisible = false
            };
            var xDip = EditorDesenhoService.Dip(xMm.Value);
            _guiaMagneticaV.X1 = xDip;
            _guiaMagneticaV.X2 = xDip;
            _guiaMagneticaV.Y1 = 0;
            _guiaMagneticaV.Y2 = EditorDesenhoService.Dip(altFolhaMm);
            if (!EditorCanvas.Children.Contains(_guiaMagneticaV))
                EditorCanvas.Children.Add(_guiaMagneticaV);
        }
        else if (_guiaMagneticaV != null && EditorCanvas.Children.Contains(_guiaMagneticaV))
        {
            EditorCanvas.Children.Remove(_guiaMagneticaV);
        }

        if (yMm.HasValue)
        {
            _guiaMagneticaH ??= new Line
            {
                Stroke = new SolidColorBrush(Color.FromRgb(0xEC, 0x48, 0x99)),
                StrokeThickness = 0.9,
                StrokeDashArray = new DoubleCollection { 3, 2 },
                IsHitTestVisible = false
            };
            var yDip = EditorDesenhoService.Dip(yMm.Value);
            _guiaMagneticaH.X1 = 0;
            _guiaMagneticaH.X2 = EditorDesenhoService.Dip(largFolhaMm);
            _guiaMagneticaH.Y1 = yDip;
            _guiaMagneticaH.Y2 = yDip;
            if (!EditorCanvas.Children.Contains(_guiaMagneticaH))
                EditorCanvas.Children.Add(_guiaMagneticaH);
        }
        else if (_guiaMagneticaH != null && EditorCanvas.Children.Contains(_guiaMagneticaH))
        {
            EditorCanvas.Children.Remove(_guiaMagneticaH);
        }
    }

    private void OcultarGuiasMagneticas()
    {
        if (EditorCanvas == null) return;
        if (_guiaMagneticaV != null && EditorCanvas.Children.Contains(_guiaMagneticaV))
            EditorCanvas.Children.Remove(_guiaMagneticaV);
        if (_guiaMagneticaH != null && EditorCanvas.Children.Contains(_guiaMagneticaH))
            EditorCanvas.Children.Remove(_guiaMagneticaH);
        if (_rotuloGuiaV != null) EditorCanvas.Children.Remove(_rotuloGuiaV);
        if (_rotuloGuiaH != null) EditorCanvas.Children.Remove(_rotuloGuiaH);
    }

    private void IniciarEdicaoTextoInline(Border? container, ElementoDesign el)
    {
        if (container == null || VM == null) return;

        var tb = new TextBox
        {
            Text = el.Texto,
            FontFamily = new FontFamily(!string.IsNullOrWhiteSpace(el.Fonte) ? el.Fonte : "Segoe UI"),
            FontSize = el.TamanhoFonte,
            FontWeight = el.Negrito ? FontWeights.Bold : FontWeights.Normal,
            FontStyle = el.Italico ? FontStyles.Italic : FontStyles.Normal,
            TextAlignment = el.Alinhamento,
            Foreground = EditorDesenhoService.ConverterCor(el.CorTexto, Brushes.Black),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB)),
            BorderThickness = new Thickness(1.5),
            Padding = new Thickness(2),
            VerticalContentAlignment = VerticalAlignment.Center
        };

        var conteudoOriginal = container.Child;
        container.Child = tb;

        void Finalizar(bool salvar)
        {
            if (salvar)
            {
                var digitado = tb.Text?.Trim() ?? "";
                if (el.Variavel == VariavelEtiqueta.Tamanho &&
                    !string.IsNullOrEmpty(digitado) &&
                    VM.TamanhosParaTesteDisponiveis.Any(t => string.Equals(t, digitado, StringComparison.OrdinalIgnoreCase)))
                {
                    VM.TamanhoParaTeste = VM.TamanhosParaTesteDisponiveis.First(t => string.Equals(t, digitado, StringComparison.OrdinalIgnoreCase));
                    el.Texto = "{Tamanho}";
                }
                else
                {
                    el.Texto = tb.Text ?? "";
                    VM.AplicarRegrasInteligentesDeGrade();
                }
            }
            container.Child = conteudoOriginal;
            if (conteudoOriginal is TextBlock txtOriginal)
            {
                txtOriginal.Text = (VM.MostrarDadosReais)
                    ? EditorDesenhoService.ResolverTexto(el, VM.ProdutoAtual, VM.TamanhoParaTeste, VM.NomeLoja)
                    : el.Texto;
            }
            VM.AtualizarPreview();
        }

        tb.KeyDown += (s, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Finalizar(salvar: true);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                Finalizar(salvar: false);
                e.Handled = true;
            }
        };

        tb.LostFocus += (s, e) => Finalizar(salvar: true);

        Dispatcher.InvokeAsync(() =>
        {
            tb.Focus();
            tb.SelectAll();
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    private void AplicarAdorner(FrameworkElement element, ElementoDesign el)
    {
        RemoverAdorner();
        _camadaAdorner = AdornerLayer.GetAdornerLayer(EditorCanvas);
        if (_camadaAdorner != null)
        {
            _adornerAtual = new ElementoAdorner(
                element,
                el,
                onRedimensionado: () =>
                {
                    _estaRedimensionando = false;
                    if (VM != null) VM.EmOperacaoInterativa = false;
                    VM?.RegistrarSnapshot();
                    VM?.AtualizarPreview();
                },
                onRedimensionandoIniciado: () =>
                {
                    _estaRedimensionando = true;
                    if (VM != null) VM.EmOperacaoInterativa = true;
                });
            _camadaAdorner.Add(_adornerAtual);
        }
    }

    private void RemoverAdorner()
    {
        if (_camadaAdorner != null && _adornerAtual != null)
        {
            _camadaAdorner.Remove(_adornerAtual);
            _adornerAtual = null;
        }
    }
}
