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
    // Seleção por retângulo (marquee) na área de criação
    private bool _estaEmMarquee;
    private bool _marqueeArrastou;
    private bool _marqueeSomar;
    private Point _pontoInicialMarquee;      // coordenadas do canvas (já fora do zoom/rolagem)
    private Point _pontoInicialMarqueeTela;  // coordenadas da área de rolagem (para o limite de arraste)
    private List<ElementoDesign> _marqueeSelecaoInicial = new();
    private Rectangle? _retanguloMarquee;

    // Arraste de seleção múltipla
    private List<(ElementoDesign El, double X, double Y)>? _origensArrasteMulti;

    // =========================================================================
    // NAVEGAÇÃO PAN (MÃOZINHA) & ZOOM CENTRADO NO CURSOR (ESTILO CAD / COREL)
    // =========================================================================
    private void CanvasScrollViewer_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        // Se a ferramenta Mão estiver ativa ou o botão do meio estiver pressionado, inicia Pan
        if (e.MiddleButton == MouseButtonState.Pressed || (VM != null && VM.FerramentaMaoAtiva && e.LeftButton == MouseButtonState.Pressed))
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

        // Clicar no fundo (folha vazia ou mesa cinza) começa a seleção por retângulo
        if (e.LeftButton == MouseButtonState.Pressed && e.ChangedButton == MouseButton.Left)
        {
            var hit = e.OriginalSource as DependencyObject;
            while (hit != null && hit != CanvasScrollViewer)
            {
                if ((hit is Border b && b.Tag is ElementoDesign)
                    || hit is Thumb
                    || hit is Adorner
                    || hit is System.Windows.Controls.Primitives.ScrollBar)
                {
                    return;
                }
                hit = hit is Visual
                    ? VisualTreeHelper.GetParent(hit)
                    : LogicalTreeHelper.GetParent(hit);
            }

            this.Focus();
            IniciarMarquee(e);
            e.Handled = true;
        }
    }

    // =========================================================================
    // SELEÇÃO POR RETÂNGULO (MARQUEE)
    // =========================================================================
    private void IniciarMarquee(MouseButtonEventArgs e)
    {
        if (VM == null || EditorCanvas == null) return;

        _estaEmMarquee = true;
        _marqueeArrastou = false;
        _marqueeSomar = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0;
        _marqueeSelecaoInicial = _marqueeSomar
            ? VM.Modelo.Elementos.Where(el => el.IsSelected).ToList()
            : new List<ElementoDesign>();
        _pontoInicialMarquee = e.GetPosition(EditorCanvas);
        _pontoInicialMarqueeTela = e.GetPosition(CanvasScrollViewer);

        CanvasScrollViewer.CaptureMouse();
    }

    private void AtualizarMarquee(MouseEventArgs e)
    {
        var telaAtual = e.GetPosition(CanvasScrollViewer);
        if (!_marqueeArrastou)
        {
            if (!SelecaoPorRetangulo.PassouDoLimite(
                    telaAtual.X - _pontoInicialMarqueeTela.X,
                    telaAtual.Y - _pontoInicialMarqueeTela.Y))
            {
                return;
            }

            _marqueeArrastou = true;
            var zoom = Math.Max(VM?.ZoomNivel ?? 1.0, 0.01);
            _retanguloMarquee ??= new Rectangle
            {
                Stroke = new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB)),
                Fill = new SolidColorBrush(Color.FromArgb(0x20, 0x25, 0x63, 0xEB)),
                IsHitTestVisible = false
            };
            // Mantém 1 px de traço na tela, qualquer que seja o zoom
            _retanguloMarquee.StrokeThickness = 1.0 / zoom;
            _retanguloMarquee.StrokeDashArray = new DoubleCollection { 4, 3 };
            // 8.5, "Seleção com laço": o traço anda (formigas marchando).
            if (EfeitosEtiquetas.Ligados)
                _retanguloMarquee.BeginAnimation(Shape.StrokeDashOffsetProperty,
                    new System.Windows.Media.Animation.DoubleAnimation(0, -7, TimeSpan.FromMilliseconds(600)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
            if (!EditorCanvas.Children.Contains(_retanguloMarquee))
            {
                EditorCanvas.Children.Add(_retanguloMarquee);
            }
        }

        // Rolagem automática: arrastando perto da borda (ou para fora), a área acompanha o mouse.
        const double borda = 24, passo = 20;
        var sv = CanvasScrollViewer;
        if (telaAtual.X < borda) sv.ScrollToHorizontalOffset(Math.Max(0, sv.HorizontalOffset - passo));
        else if (telaAtual.X > sv.ViewportWidth - borda) sv.ScrollToHorizontalOffset(Math.Min(sv.ScrollableWidth, sv.HorizontalOffset + passo));
        if (telaAtual.Y < borda) sv.ScrollToVerticalOffset(Math.Max(0, sv.VerticalOffset - passo));
        else if (telaAtual.Y > sv.ViewportHeight - borda) sv.ScrollToVerticalOffset(Math.Min(sv.ScrollableHeight, sv.VerticalOffset + passo));

        var pos = e.GetPosition(EditorCanvas);
        Canvas.SetLeft(_retanguloMarquee!,Math.Min(pos.X, _pontoInicialMarquee.X));
        Canvas.SetTop(_retanguloMarquee!, Math.Min(pos.Y, _pontoInicialMarquee.Y));
        _retanguloMarquee!.Width = Math.Abs(pos.X - _pontoInicialMarquee.X);
        _retanguloMarquee.Height = Math.Abs(pos.Y - _pontoInicialMarquee.Y);
    }

    private void EncerrarMarquee(MouseEventArgs? e, bool cancelar)
    {
        if (!_estaEmMarquee) return;
        _estaEmMarquee = false;
        if (CanvasScrollViewer.IsMouseCaptured) CanvasScrollViewer.ReleaseMouseCapture();
        if (_retanguloMarquee != null) EditorCanvas.Children.Remove(_retanguloMarquee);

        var vm = VM;
        if (cancelar || vm == null) return;

        if (!_marqueeArrastou)
        {
            // Clique no fundo sem arrastar: limpa a seleção (Ctrl/Shift preserva)
            if (!_marqueeSomar)
            {
                vm.DesmarcarSelecao();
                RemoverAdorner();
                ReconstruirCanvas();
            }
            return;
        }

        var fim = e?.GetPosition(EditorCanvas) ?? _pontoInicialMarquee;
        var retangulo = RetanguloMm.DeDoisPontos(
            EditorDesenhoService.Mm(_pontoInicialMarquee.X), EditorDesenhoService.Mm(_pontoInicialMarquee.Y),
            EditorDesenhoService.Mm(fim.X), EditorDesenhoService.Mm(fim.Y));

        var selecionados = SelecaoPorRetangulo.Resolver(vm.Modelo.Elementos, _marqueeSelecaoInicial, retangulo, _marqueeSomar);
        foreach (var el in vm.Modelo.Elementos)
        {
            el.IsSelected = selecionados.Contains(el);
        }

        vm.ElementoSelecionado = selecionados.LastOrDefault();
        ReconstruirCanvas();
    }

    private void CanvasScrollViewer_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_estaEmMarquee)
        {
            AtualizarMarquee(e);
            e.Handled = true;
            return;
        }

        if (_estaEmPan)
        {
            var posAtual = e.GetPosition(CanvasScrollViewer);
            var deltaX = posAtual.X - _pontoInicialPan.X;
            var deltaY = posAtual.Y - _pontoInicialPan.Y;
            CanvasScrollViewer.ScrollToHorizontalOffset(_offsetInicialPanH - deltaX);
            CanvasScrollViewer.ScrollToVerticalOffset(_offsetInicialPanV - deltaY);
            e.Handled = true;
        }
    }

    private void CanvasScrollViewer_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_estaEmMarquee && e.ChangedButton == MouseButton.Left)
        {
            EncerrarMarquee(e, cancelar: false);
            e.Handled = true;
            return;
        }

        if (_estaEmPan)
        {
            _estaEmPan = false;
            CanvasScrollViewer.ReleaseMouseCapture();
            CanvasScrollViewer.Cursor = (VM != null && VM.FerramentaMaoAtiva) ? Cursors.Hand : Cursors.Arrow;
            e.Handled = true;
        }
    }

    private double? _zoomAlvo;
    private double _ancoraLogicaX, _ancoraLogicaY;
    private Point _ancoraViewer;

    private void PassoDoZoomSuave(object? sender, EventArgs e)
    {
        if (VM == null || _zoomAlvo is not { } alvo) { CompositionTarget.Rendering -= PassoDoZoomSuave; return; }
        var atual = VM.ZoomNivel;
        // Anda 28% do que falta por quadro: começa rápido e assenta devagar (cerca de 150 ms).
        var proximo = Math.Abs(alvo - atual) < 0.01 ? alvo : atual + (alvo - atual) * 0.28;
        VM.ZoomNivel = proximo;
        CanvasScrollViewer.UpdateLayout();
        CanvasScrollViewer.ScrollToHorizontalOffset(_ancoraLogicaX * proximo - _ancoraViewer.X);
        CanvasScrollViewer.ScrollToVerticalOffset(_ancoraLogicaY * proximo - _ancoraViewer.Y);
        if (proximo == alvo)
        {
            _zoomAlvo = null;
            CompositionTarget.Rendering -= PassoDoZoomSuave;
            VM.ZoomNivel = Math.Round(alvo, 2);
        }
    }

    private void CanvasScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (VM == null || CanvasScrollViewer == null) return;

        var posViewerAntes = e.GetPosition(CanvasScrollViewer);
        double fator = e.Delta > 0 ? 1.15 : (1.0 / 1.15);

        // Zoom suave: a roda só empurra o alvo e a tela escorrega até ele, sempre ancorada no ponto sob o mouse.
        if (EfeitosEtiquetas.Ligados)
        {
            var baseZoom = _zoomAlvo ?? VM.ZoomNivel;
            var alvo = Math.Clamp(Math.Round(baseZoom * fator, 2), 0.5, 4.0);
            if (Math.Abs(alvo - baseZoom) > 0.005)
            {
                if (_zoomAlvo is null)
                {
                    // Ponto da etiqueta sob o mouse, em unidades independentes do zoom.
                    _ancoraLogicaX = (CanvasScrollViewer.HorizontalOffset + posViewerAntes.X) / VM.ZoomNivel;
                    _ancoraLogicaY = (CanvasScrollViewer.VerticalOffset + posViewerAntes.Y) / VM.ZoomNivel;
                }
                _ancoraViewer = posViewerAntes;
                _zoomAlvo = alvo;
                CompositionTarget.Rendering -= PassoDoZoomSuave;
                CompositionTarget.Rendering += PassoDoZoomSuave;
            }
            e.Handled = true;
            return;
        }

        var zoomNovo = Math.Clamp(Math.Round(VM.ZoomNivel * fator, 2), 0.5, 4.0);

        if (Math.Abs(zoomNovo - VM.ZoomNivel) > 0.005)
        {
            var zoomAntigo = VM.ZoomNivel;
            var escala = zoomNovo / zoomAntigo;

            var contentX = CanvasScrollViewer.HorizontalOffset + posViewerAntes.X;
            var contentY = CanvasScrollViewer.VerticalOffset + posViewerAntes.Y;

            VM.ZoomNivel = zoomNovo;

            Dispatcher.InvokeAsync(() =>
            {
                var novoOffsetH = (contentX * escala) - posViewerAntes.X;
                var novoOffsetV = (contentY * escala) - posViewerAntes.Y;
                CanvasScrollViewer.ScrollToHorizontalOffset(novoOffsetH);
                CanvasScrollViewer.ScrollToVerticalOffset(novoOffsetV);
                DesenharReguas();
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        }

        e.Handled = true;
    }

    private void CanvasScrollViewer_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Botão direito sobre um elemento fora da seleção seleciona esse elemento antes do menu abrir
        var hit = e.OriginalSource as DependencyObject;
        while (hit != null && hit != CanvasScrollViewer)
        {
            if (hit is Border b && b.Tag is ElementoDesign el)
            {
                if (!el.Bloqueado && !el.IsSelected)
                {
                    VM?.SelecionarElemento(el);
                    ReconstruirCanvas();
                }
                return;
            }
            hit = hit is Visual ? VisualTreeHelper.GetParent(hit) : LogicalTreeHelper.GetParent(hit);
        }
    }

    private void ScrollViewer_MouseDown(object sender, MouseButtonEventArgs e)
    {
        // Botão direito abre o menu de contexto sem perder a seleção
        if (e.ChangedButton != MouseButton.Left) return;
        this.Focus();
        VM?.DesmarcarSelecao();
        RemoverAdorner();
    }

    private void Canvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // A seleção por retângulo é tratada na área de rolagem (cobre também a mesa cinza)
        this.Focus();
    }

    private void Canvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (VM == null || EditorCanvas == null) return;
        var pos = e.GetPosition(EditorCanvas);
        VM.AtualizarCoordenadasMouse(EditorDesenhoService.Mm(pos.X), EditorDesenhoService.Mm(pos.Y));
    }

    private void Canvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        UserControl_KeyDown(sender, e);
    }

    private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        UserControl_KeyUp(sender, e);
    }

    private void UserControl_KeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && _espacoPressionado)
        {
            _espacoPressionado = false;
            _estaEmPan = false;
            if (VM != null)
            {
                VM.FerramentaMaoAtiva = false;
            }
            if (CanvasScrollViewer != null)
            {
                CanvasScrollViewer.ReleaseMouseCapture();
                CanvasScrollViewer.Cursor = Cursors.Arrow;
            }
            if (EditorCanvas != null)
            {
                EditorCanvas.Cursor = Cursors.Arrow;
            }
            e.Handled = true;
        }
    }

    private void FolhaTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox tb)
        {
            var be = tb.GetBindingExpression(TextBox.TextProperty);
            be?.UpdateSource();
            Keyboard.ClearFocus();
            this.Focus();
            e.Handled = true;
        }
    }

    private void UserControl_KeyDown(object sender, KeyEventArgs e)
    {
        if (VM == null || e.Handled) return;

        // ESC durante o arraste da seleção por retângulo: cancela sem alterar a seleção
        if (_estaEmMarquee && e.Key == Key.Escape)
        {
            EncerrarMarquee(null, cancelar: true);
            e.Handled = true;
            return;
        }

        // Se estiver digitando em uma caixa de texto inline, não intercepta atalhos da prancheta
        if (Keyboard.FocusedElement is TextBox tb)
        {
            if (e.Key == Key.Escape)
            {
                Keyboard.ClearFocus();
                this.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                var be = tb.GetBindingExpression(TextBox.TextProperty);
                be?.UpdateSource();
                Keyboard.ClearFocus();
                this.Focus();
                e.Handled = true;
            }
            return;
        }

        var isCtrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        var isShift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
        var isAlt = (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;

        // CTRL + S: Salvar projeto
        if (isCtrl && !isShift && e.Key == Key.S)
        {
            VM.SalvarProjetoRapidoCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // CTRL + SHIFT + S: Salvar projeto como
        if (isCtrl && isShift && e.Key == Key.S)
        {
            VM.SalvarProjetoComoCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // CTRL + N: Novo Documento
        if (isCtrl && !isShift && e.Key == Key.N)
        {
            VM.AbrirNovoDocumentoCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // CTRL + P: Ir para a tela de Impressão (Fila de Impressão)
        if (isCtrl && !isShift && e.Key == Key.P)
        {
            VM.IrParaImpressaoRapidaCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // CTRL + Z: Desfazer
        if (isCtrl && !isShift && e.Key == Key.Z)
        {
            VM.DesfazerCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // CTRL + Y ou CTRL + SHIFT + Z: Refazer
        if ((isCtrl && e.Key == Key.Y) || (isCtrl && isShift && e.Key == Key.Z))
        {
            VM.RefazerCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // CTRL + C: Copiar
        if (isCtrl && !isShift && e.Key == Key.C)
        {
            VM.CopiarCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // CTRL + V: Colar
        if (isCtrl && !isShift && e.Key == Key.V)
        {
            VM.ColarCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // CTRL + X: Recortar
        if (isCtrl && !isShift && e.Key == Key.X)
        {
            VM.RecortarCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // CTRL + A: Selecionar tudo
        if (isCtrl && !isShift && e.Key == Key.A)
        {
            VM.SelecionarTudoCommand.Execute(null);
            ReconstruirCanvas();
            e.Handled = true;
            return;
        }

        // CTRL + D: Duplicar objeto
        if (isCtrl && !isShift && e.Key == Key.D)
        {
            VM.DuplicarSelecionadoCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // CTRL + G: Agrupar objetos
        if (isCtrl && !isShift && e.Key == Key.G)
        {
            VM.AgruparCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // CTRL + SHIFT + G: Desagrupar objetos
        if (isCtrl && isShift && e.Key == Key.G)
        {
            VM.DesagruparCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // BARRA DE ESPAÇO (segurar): Ativa temporariamente a Ferramenta Mão para mover a prancheta
        if (e.Key == Key.Space && !isCtrl && !isAlt)
        {
            if (!_espacoPressionado)
            {
                _espacoPressionado = true;
                VM.FerramentaMaoAtiva = true;
                if (CanvasScrollViewer != null) CanvasScrollViewer.Cursor = Cursors.Hand;
                if (EditorCanvas != null) EditorCanvas.Cursor = Cursors.Hand;
            }
            e.Handled = true;
            return;
        }

        // H: Ativar/Alternar Ferramenta Mão (Hand Tool)
        if (e.Key == Key.H && !isCtrl && !isAlt)
        {
            VM.AlternarFerramentaMaoCommand.Execute(null);
            if (CanvasScrollViewer != null)
            {
                CanvasScrollViewer.Cursor = VM.FerramentaMaoAtiva ? Cursors.Hand : Cursors.Arrow;
            }
            if (EditorCanvas != null)
            {
                EditorCanvas.Cursor = VM.FerramentaMaoAtiva ? Cursors.Hand : Cursors.Arrow;
            }
            e.Handled = true;
            return;
        }

        // ESC: Fechar Modais se abertos, ou desselecionar / sair da Ferramenta Mão
        if (e.Key == Key.Escape)
        {
            if (VM.PreviaImpressaoAberta)
            {
                VM.PreviaImpressaoAberta = false;
                e.Handled = true;
                return;
            }
            if (VM.ModalCodigoAberto)
            {
                VM.ModalCodigoAberto = false;
                e.Handled = true;
                return;
            }
            if (VM.NovoDocumentoAberto || VM.GaleriaModelosAberta)
            {
                VM.NovoDocumentoAberto = false;
                VM.GaleriaModelosAberta = false;
                e.Handled = true;
                return;
            }
            if (VM.FerramentaMaoAtiva)
            {
                VM.FerramentaMaoAtiva = false;
                if (CanvasScrollViewer != null) CanvasScrollViewer.Cursor = Cursors.Arrow;
                if (EditorCanvas != null) EditorCanvas.Cursor = Cursors.Arrow;
            }
            else
            {
                VM.DesmarcarSelecao();
                RemoverAdorner();
            }
            e.Handled = true;
            return;
        }

        // DELETE / BACKSPACE: Excluir objeto selecionado
        if (e.Key == Key.Delete || e.Key == Key.Back)
        {
            VM.ExcluirSelecionadoCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // Atalhos de Z-Index / Camadas:
        // CTRL + SHIFT + ]: Trazer para a frente
        // CTRL + SHIFT + [: Enviar para o fundo
        // CTRL + ]: Avançar uma posição
        // CTRL + [: Enviar uma posição para trás
        bool isOpenBracket = e.Key == Key.OemOpenBrackets || e.Key == Key.Oem4 || e.Key == Key.Oem1 || e.Key == Key.PageDown;
        bool isCloseBracket = e.Key == Key.OemCloseBrackets || e.Key == Key.Oem6 || e.Key == Key.Oem2 || e.Key == Key.PageUp;

        if (isCtrl && isShift && isCloseBracket)
        {
            VM.TrazerParaFrenteCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (isCtrl && isShift && isOpenBracket)
        {
            VM.EnviarParaTrasCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (isCtrl && !isShift && isCloseBracket)
        {
            VM.AvancarCamadaCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (isCtrl && !isShift && isOpenBracket)
        {
            VM.RecuarCamadaCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // F4: Zoom para Ajustar Etiqueta inteira
        if (e.Key == Key.F4)
        {
            VM.ZoomAjustarCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // G: Alternar Grade (quando não pressionado com Ctrl)
        if (e.Key == Key.G && !isCtrl && !isAlt)
        {
            VM.AlternarGradeCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (VM.ElementoSelecionado == null) return;

        var el = VM.ElementoSelecionado;

        // P: Centralizar na Página
        if (e.Key == Key.P && !isCtrl && !isAlt)
        {
            VM.CentralizarNaPaginaCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // C: Centralizar Horizontalmente
        if (e.Key == Key.C && !isCtrl && !isAlt)
        {
            VM.CentralizarHorizontalmenteCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // E: Centralizar Verticalmente
        if (e.Key == Key.E && !isCtrl && !isAlt)
        {
            VM.CentralizarVerticalmenteCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // T: Alinhar Topo
        if (e.Key == Key.T && !isCtrl && !isAlt)
        {
            VM.AlinharTopoCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // B: Alinhar Base
        if (e.Key == Key.B && !isCtrl && !isAlt)
        {
            VM.AlinharBaseCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // L: Alinhar Esquerda
        if (e.Key == Key.L && !isCtrl && !isAlt)
        {
            VM.AlinharEsquerdaCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // R: Alinhar Direita
        if (e.Key == Key.R && !isCtrl && !isAlt)
        {
            VM.AlinharDireitaCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // Deslocamento por setas (Nudge): Setas = 0.5mm, Shift+Setas = 2.0mm, Ctrl+Setas = 0.1mm
        double step = 0.5;
        if (isShift) step = 2.0; // Super Nudge (Shift + Setas)
        else if (isCtrl) step = 0.1; // Micro Nudge (Ctrl + Setas)

        switch (e.Key)
        {
            case Key.Left:
                el.X = Math.Round((el.X - step) * 10) / 10.0;
                e.Handled = true;
                break;
            case Key.Right:
                el.X = Math.Round((el.X + step) * 10) / 10.0;
                e.Handled = true;
                break;
            case Key.Up:
                el.Y = Math.Round((el.Y - step) * 10) / 10.0;
                e.Handled = true;
                break;
            case Key.Down:
                el.Y = Math.Round((el.Y + step) * 10) / 10.0;
                e.Handled = true;
                break;
        }

        if (e.Handled)
        {
            Dispatcher.InvokeAsync(ReconstruirCanvas);
            VM.AtualizarPreview();
        }
    }
}
