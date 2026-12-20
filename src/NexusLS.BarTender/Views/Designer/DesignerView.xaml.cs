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

public partial class DesignerView : UserControl
{
    private Point _pontoInicialClique;
    private bool _estaArrastando;
    private bool _estaRedimensionando;
    private ElementoDesign? _elementoSendoArrastado;
    private double _origemXMm;
    private double _origemYMm;
    private AdornerLayer? _camadaAdorner;
    private ElementoAdorner? _adornerAtual;

    // Controle de Navegação Pan (Mãozinha estilo CAD / Corel + Barra de Espaço)
    private bool _estaEmPan;
    private bool _espacoPressionado;
    private Point _pontoInicialPan;
    private double _offsetInicialPanH;
    private double _offsetInicialPanV;

    // Guias Magnéticas Inteligentes (Smart Guides)
    private Line? _guiaMagneticaV;
    private Line? _guiaMagneticaH;

    public DesignerView()
    {
        InitializeComponent();
        DataContextChanged += DesignerView_DataContextChanged;
        Loaded += DesignerView_Loaded;
        Unloaded += DesignerView_Unloaded;
    }

    private void DesignerView_Loaded(object sender, RoutedEventArgs e)
    {
        _camadaAdorner = AdornerLayer.GetAdornerLayer(EditorCanvas);
        var win = Window.GetWindow(this);
        if (win != null)
        {
            win.PreviewKeyDown -= Window_PreviewKeyDown;
            win.PreviewKeyDown += Window_PreviewKeyDown;
            win.PreviewKeyUp -= Window_PreviewKeyUp;
            win.PreviewKeyUp += Window_PreviewKeyUp;
        }
        ReconstruirCanvas();
    }

    private void DesignerView_Unloaded(object sender, RoutedEventArgs e)
    {
        var win = Window.GetWindow(this);
        if (win != null)
        {
            win.PreviewKeyDown -= Window_PreviewKeyDown;
            win.PreviewKeyUp -= Window_PreviewKeyUp;
        }
    }

    private void DesignerView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is DesignerViewModel vmAntigo)
        {
            vmAntigo.PropertyChanged -= Vm_PropertyChanged;
            vmAntigo.ElementoPropriedadeAlterada -= Vm_ElementoPropriedadeAlterada;
        }

        if (e.NewValue is DesignerViewModel vmNovo)
        {
            vmNovo.PropertyChanged += Vm_PropertyChanged;
            vmNovo.ElementoPropriedadeAlterada += Vm_ElementoPropriedadeAlterada;
            ReconstruirCanvas();
        }
    }

    private void Vm_ElementoPropriedadeAlterada(object? sender, EventArgs e)
    {
        if (!_estaArrastando && !_estaRedimensionando && !(VM?.EmOperacaoInterativa ?? false))
        {
            Dispatcher.InvokeAsync(ReconstruirCanvas);
        }
    }

    private void Vm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DesignerViewModel.Modelo) ||
            e.PropertyName == nameof(DesignerViewModel.FolhaLarguraMm) ||
            e.PropertyName == nameof(DesignerViewModel.FolhaAlturaMm) ||
            e.PropertyName == nameof(DesignerViewModel.ProdutoAtual) ||
            e.PropertyName == nameof(DesignerViewModel.TamanhoParaTeste) ||
            e.PropertyName == nameof(DesignerViewModel.MostrarDadosReais) ||
            e.PropertyName == nameof(DesignerViewModel.MostrarGrade))
        {
            var trocouModelo = e.PropertyName == nameof(DesignerViewModel.Modelo);
            Dispatcher.InvokeAsync(() =>
            {
                ReconstruirCanvas();
                // 8.5, "Trocar de modelo": cada parte da etiqueta entra uma depois da outra, em vez de a etiqueta piscar.
                if (trocouModelo)
                {
                    // Desfazer/refazer: cada parte desliza do lugar onde estava até o lugar novo. Trocar de modelo: entram uma a uma.
                    var antes = VM?.PosicoesAntesDoDesfazer;
                    if (VM is not null) VM.PosicoesAntesDoDesfazer = null;
                    if (antes is not null) EfeitosEtiquetas.DeslizarParaOLugar(EditorCanvas, antes);
                    else EfeitosEtiquetas.EntrarUmAUm(EditorCanvas);
                }
            });
        }
        else if (e.PropertyName == nameof(DesignerViewModel.ElementoSelecionado))
        {
            AtualizarAdornerParaSelecionado();
        }
        else if (e.PropertyName == nameof(DesignerViewModel.ZoomNivel))
        {
            DesenharReguas();
        }
        else if (e.PropertyName == nameof(DesignerViewModel.FerramentaMaoAtiva))
        {
            if (CanvasScrollViewer != null)
            {
                CanvasScrollViewer.Cursor = (VM?.FerramentaMaoAtiva ?? false) ? Cursors.Hand : Cursors.Arrow;
            }
            if (EditorCanvas != null)
            {
                EditorCanvas.Cursor = (VM?.FerramentaMaoAtiva ?? false) ? Cursors.Hand : Cursors.Arrow;
            }
        }
    }

    private void AtualizarAdornerParaSelecionado()
    {
        RemoverAdorner();
        DesenharReguas();
        if (VM?.ElementoSelecionado == null || EditorCanvas == null) return;

        foreach (UIElement child in EditorCanvas.Children)
        {
            if (child is FrameworkElement fe && fe.Tag == VM.ElementoSelecionado)
            {
                AplicarAdorner(fe, VM.ElementoSelecionado);
                break;
            }
        }
    }

    private DesignerViewModel? VM => DataContext as DesignerViewModel;

    public void ReconstruirCanvas()
    {
        var vm = VM;
        if (vm?.Modelo?.Elementos == null || EditorCanvas == null) return;

        EditorCanvas.Children.Clear();
        RemoverAdorner();

        var larguraDip = EditorDesenhoService.Dip(vm.Modelo.LarguraMm);
        var alturaDip = EditorDesenhoService.Dip(vm.Modelo.AlturaMm);

        EditorCanvas.Width = larguraDip;
        EditorCanvas.Height = alturaDip;

        // Fundo com grade quadriculada suave (cada quadrado = 5mm)
        var tamanhoGrade = EditorDesenhoService.Dip(5.0);
        var grupoGeometria = new GeometryGroup();
        grupoGeometria.Children.Add(new LineGeometry(new Point(0, 0), new Point(tamanhoGrade, 0)));
        grupoGeometria.Children.Add(new LineGeometry(new Point(0, 0), new Point(0, tamanhoGrade)));

        var brushGrade = new DrawingBrush
        {
            Viewport = new Rect(0, 0, tamanhoGrade, tamanhoGrade),
            ViewportUnits = BrushMappingMode.Absolute,
            TileMode = TileMode.Tile,
            Drawing = new GeometryDrawing
            {
                Pen = new Pen(new SolidColorBrush(Color.FromArgb(0x18, 0, 0, 0)), 0.6),
                Geometry = grupoGeometria
            }
        };
        EditorCanvas.Background = (VM?.MostrarGrade ?? true) ? brushGrade : Brushes.White;

        // Desenhar guias de margem segura (1.5mm das bordas)
        var margemSeguraDip = EditorDesenhoService.Dip(1.5);
        var retMargem = new Rectangle
        {
            Width = Math.Max(0, larguraDip - (margemSeguraDip * 2)),
            Height = Math.Max(0, alturaDip - (margemSeguraDip * 2)),
            Stroke = new SolidColorBrush(Color.FromArgb(0x35, 0x25, 0x63, 0xEB)),
            StrokeThickness = 0.8,
            StrokeDashArray = new DoubleCollection { 3, 3 },
            IsHitTestVisible = false
        };
        Canvas.SetLeft(retMargem, margemSeguraDip);
        Canvas.SetTop(retMargem, margemSeguraDip);
        EditorCanvas.Children.Add(retMargem);

        foreach (var el in vm.Modelo.Elementos)
        {
            if (!el.Visivel) continue; // camada escondida (olho apagado) some da bancada, como some da impressão
            var elementoVisual = CriarVisualElemento(el);
            EditorCanvas.Children.Add(elementoVisual);

            if (el.IsSelected)
            {
                if (ReferenceEquals(el, vm.ElementoSelecionado))
                {
                    Dispatcher.InvokeAsync(() => AplicarAdorner(elementoVisual, el), System.Windows.Threading.DispatcherPriority.Loaded);
                }
                else
                {
                    // Demais itens da seleção múltipla ganham um contorno tracejado
                    var area = SelecaoPorRetangulo.AreaDoElemento(el);
                    var contorno = new Rectangle
                    {
                        Width = EditorDesenhoService.Dip(area.Largura),
                        Height = EditorDesenhoService.Dip(area.Altura),
                        Stroke = new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB)),
                        StrokeThickness = 1.0 / Math.Max(vm.ZoomNivel, 0.01),
                        StrokeDashArray = new DoubleCollection { 4, 3 },
                        IsHitTestVisible = false
                    };
                    Canvas.SetLeft(contorno, EditorDesenhoService.Dip(area.X));
                    Canvas.SetTop(contorno, EditorDesenhoService.Dip(area.Y));
                    EditorCanvas.Children.Add(contorno);
                }
            }
        }

        DesenharReguas();
    }
}
