using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NexusLS.App.Aparencia;
using NexusLS.App.Busca;

namespace NexusLS.App.Views;

/// <summary>
/// 8.4 "Busca universal (Ctrl+K)": caixa por cima da tela que acha produto, cliente, venda, tela e configuração,
/// agrupados. Setas escolhem, Enter abre, Esc fecha. Igual ao exemplo aprovado na web (ideias, nº 5).
/// </summary>
public sealed class BuscaUniversalWindow : Window
{
    private readonly BuscaUniversal _busca;
    private readonly TextBox _caixa = new()
    {
        FontSize = 17, BorderThickness = new Thickness(0), Background = Brushes.Transparent, VerticalContentAlignment = VerticalAlignment.Center,
        Padding = new Thickness(0),
    };
    private readonly TextBlock _dica = new() { Text = "Buscar produto, cliente, venda ou tela…", FontSize = 17, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly ListBox _lista = new()
    {
        BorderThickness = new Thickness(0), Background = Brushes.Transparent, MaxHeight = 380, Padding = new Thickness(8, 4, 8, 6),
        HorizontalContentAlignment = HorizontalAlignment.Stretch, Focusable = false,
    };
    private readonly TextBlock _vazio = new() { Margin = new Thickness(18, 14, 18, 16), FontSize = 13, Visibility = Visibility.Collapsed };
    private readonly DispatcherTimer _espera = new() { Interval = TimeSpan.FromMilliseconds(160) };
    private int _rodada;

    /// <summary>O resultado escolhido com Enter ou clique (nulo se fechou sem escolher).</summary>
    public ResultadoBusca? Escolhido { get; private set; }

    public BuscaUniversalWindow(BuscaUniversal busca)
    {
        _busca = busca;
        Title = "Buscar";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.Height;
        Width = 580;
        WindowStartupLocation = WindowStartupLocation.Manual;

        _dica.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        _vazio.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        _caixa.SetResourceReference(Control.ForegroundProperty, "CorTexto");
        _caixa.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "CorPrimaria");
        System.Windows.Automation.AutomationProperties.SetName(_caixa, "Buscar em todo o Nexus");

        var lupa = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M11,4 A7,7 0 1 1 10.99,4 Z M20,20 L16.5,16.5"), Width = 18, Height = 18, Stretch = Stretch.Uniform,
            StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Margin = new Thickness(0, 0, 12, 0),
        };
        lupa.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "CorTextoSuave");
        var topo = new DockPanel { Margin = new Thickness(16, 12, 16, 12) };
        DockPanel.SetDock(lupa, Dock.Left);
        topo.Children.Add(lupa);
        topo.Children.Add(new Grid { Children = { _dica, _caixa } });
        var linhaTopo = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Child = topo };
        linhaTopo.SetResourceReference(Border.BorderBrushProperty, "CorBorda");

        _lista.ItemTemplate = ModeloDaLinha();
        _lista.GroupStyle.Add(new GroupStyle { HeaderTemplate = ModeloDoGrupo() });
        _lista.ItemContainerStyle = EstiloDaLinha();
        _lista.MouseLeftButtonUp += (_, _) => AbrirEscolhido();

        var pe = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 8, 16, 9) };
        pe.Children.Add(Tecla("↑ ↓", "escolher"));
        pe.Children.Add(Tecla("Enter", "abrir"));
        pe.Children.Add(Tecla("Esc", "fechar"));
        var linhaPe = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = pe };
        linhaPe.SetResourceReference(Border.BorderBrushProperty, "CorBorda");

        var cartao = new Border
        {
            CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Margin = new Thickness(24, 8, 24, 32),
            Child = new StackPanel { Children = { linhaTopo, _vazio, _lista, linhaPe } },
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 40, ShadowDepth = 12, Direction = 270, Opacity = 0.3, Color = Color.FromRgb(15, 23, 42) },
        };
        cartao.SetResourceReference(Border.BackgroundProperty, "CorPainel");
        cartao.SetResourceReference(Border.BorderBrushProperty, "CorBorda");
        Content = cartao;

        _caixa.TextChanged += (_, _) =>
        {
            _dica.Visibility = _caixa.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _espera.Stop();
            _espera.Start();
        };
        _espera.Tick += async (_, _) => { _espera.Stop(); await BuscarAsync(); };
        PreviewKeyDown += AoTeclar;
        Deactivated += (_, _) => { if (IsVisible && Escolhido is null) TryClose(); };
        Loaded += (_, _) => { _caixa.Focus(); Keyboard.Focus(_caixa); };
    }

    private void TryClose()
    {
        try { Close(); } catch (InvalidOperationException) { /* já fechando */ }
    }

    private void AoTeclar(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: e.Handled = true; Close(); break;
            case Key.Down: e.Handled = true; Mover(1); break;
            case Key.Up: e.Handled = true; Mover(-1); break;
            case Key.Enter: e.Handled = true; AbrirEscolhido(); break;
        }
    }

    private void Mover(int passo)
    {
        if (_lista.Items.Count == 0) return;
        var i = Math.Clamp(_lista.SelectedIndex + passo, 0, _lista.Items.Count - 1);
        _lista.SelectedIndex = i;
        _lista.ScrollIntoView(_lista.SelectedItem);
    }

    private void AbrirEscolhido()
    {
        if (_lista.SelectedItem is not ResultadoBusca r) return;
        Escolhido = r;
        Close();
    }

    /// <summary>Busca o texto da caixa e mostra os grupos (a última digitação vence).</summary>
    public async Task BuscarAsync()
    {
        var rodada = ++_rodada;
        var texto = _caixa.Text;
        IReadOnlyList<ResultadoBusca> achados;
        try { achados = await _busca.BuscarAsync(texto); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Falha("busca universal", ex);
            achados = Array.Empty<ResultadoBusca>();
        }
        if (rodada != _rodada) return;
        var vista = new ListCollectionView(achados.ToList());
        vista.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ResultadoBusca.Grupo)));
        _lista.ItemsSource = vista;
        _lista.SelectedIndex = achados.Count > 0 ? 0 : -1;
        _vazio.Text = texto.Trim().Length < 2 ? "" : $"Nada encontrado para “{texto.Trim()}”.";
        _vazio.Visibility = achados.Count == 0 && texto.Trim().Length >= 2 ? Visibility.Visible : Visibility.Collapsed;
        if (GerenciadorDeDesempenho.AnimacoesAtivas)
            await Dispatcher.InvokeAsync(() => Movimentos.Cascata(_lista), DispatcherPriority.Loaded);
    }

    /// <summary>Texto digitado (para os testes).</summary>
    public string Texto { get => _caixa.Text; set => _caixa.Text = value; }

    /// <summary>Quantos resultados estão na lista agora.</summary>
    public int Quantidade => _lista.Items.Count;

    private static StackPanel Tecla(string tecla, string texto)
    {
        var selo = new Border { BorderThickness = new Thickness(1, 1, 1, 2), CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 0, 5, 0), Margin = new Thickness(0, 0, 5, 0),
            Child = new TextBlock { Text = tecla, FontSize = 11.5, FontWeight = FontWeights.SemiBold } };
        selo.SetResourceReference(Border.BorderBrushProperty, "CorBorda");
        var t = new TextBlock { Text = texto, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        t.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        return new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 0), Children = { selo, t } };
    }

    private static DataTemplate ModeloDaLinha()
    {
        var grade = new FrameworkElementFactory(typeof(DockPanel));
        var quadro = new FrameworkElementFactory(typeof(Border));
        quadro.SetValue(WidthProperty, 28.0);
        quadro.SetValue(HeightProperty, 28.0);
        quadro.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        quadro.SetValue(MarginProperty, new Thickness(0, 0, 10, 0));
        quadro.SetValue(DockPanel.DockProperty, Dock.Left);
        quadro.SetBinding(Border.BackgroundProperty, new Binding(nameof(ResultadoBusca.Cor)));
        var sigla = new FrameworkElementFactory(typeof(TextBlock));
        sigla.SetBinding(TextBlock.TextProperty, new Binding(nameof(ResultadoBusca.Sigla)));
        sigla.SetValue(TextBlock.ForegroundProperty, Brushes.White);
        sigla.SetValue(TextBlock.FontSizeProperty, 11.5);
        sigla.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
        sigla.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        sigla.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        quadro.AppendChild(sigla);
        grade.AppendChild(quadro);
        var detalhe = new FrameworkElementFactory(typeof(TextBlock));
        detalhe.SetBinding(TextBlock.TextProperty, new Binding(nameof(ResultadoBusca.Detalhe)));
        detalhe.SetValue(DockPanel.DockProperty, Dock.Right);
        detalhe.SetValue(TextBlock.FontSizeProperty, 12.5);
        detalhe.SetValue(MarginProperty, new Thickness(10, 0, 0, 0));
        detalhe.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        detalhe.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        grade.AppendChild(detalhe);
        var titulo = new FrameworkElementFactory(typeof(TextBlock));
        titulo.SetBinding(TextBlock.TextProperty, new Binding(nameof(ResultadoBusca.Titulo)));
        titulo.SetValue(TextBlock.FontSizeProperty, 14.0);
        titulo.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        titulo.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        titulo.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        grade.AppendChild(titulo);
        return new DataTemplate { VisualTree = grade };
    }

    private static DataTemplate ModeloDoGrupo()
    {
        var t = new FrameworkElementFactory(typeof(TextBlock));
        t.SetBinding(TextBlock.TextProperty, new Binding("Name"));
        t.SetValue(TextBlock.FontSizeProperty, 12.0);
        t.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        t.SetValue(MarginProperty, new Thickness(8, 8, 8, 3));
        t.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        return new DataTemplate { VisualTree = t };
    }

    private static Style EstiloDaLinha()
    {
        var estilo = new Style(typeof(ListBoxItem));
        var fundo = new FrameworkElementFactory(typeof(Border), "b");
        fundo.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        fundo.SetValue(Border.PaddingProperty, new Thickness(8, 6, 8, 6));
        fundo.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        fundo.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var modelo = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = fundo };
        var sel = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
        sel.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("CorSelecao"), "b"));
        var sobre = new Trigger { Property = IsMouseOverProperty, Value = true };
        sobre.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("CorSelecao"), "b"));
        modelo.Triggers.Add(sobre);
        modelo.Triggers.Add(sel);
        estilo.Setters.Add(new Setter(TemplateProperty, modelo));
        estilo.Setters.Add(new Setter(FocusVisualStyleProperty, null));
        estilo.Setters.Add(new Setter(CursorProperty, Cursors.Hand));
        return estilo;
    }

    /// <summary>Abre a busca por cima da janela e, se a pessoa escolheu algo, leva até lá.</summary>
    public static void Abrir(Window? dono, BuscaUniversal busca)
    {
        var janela = new BuscaUniversalWindow(busca);
        if (dono is { IsLoaded: true })
        {
            janela.Owner = dono;
            var largura = dono.WindowState == WindowState.Maximized ? SystemParameters.WorkArea.Width : dono.ActualWidth;
            var esquerda = dono.WindowState == WindowState.Maximized ? SystemParameters.WorkArea.Left : dono.Left;
            var topo = dono.WindowState == WindowState.Maximized ? SystemParameters.WorkArea.Top : dono.Top;
            janela.Left = esquerda + (largura - janela.Width) / 2;
            janela.Top = topo + 70;
        }
        else janela.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        janela.ShowDialog();
        janela.Escolhido?.Abrir();
    }
}
