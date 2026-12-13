using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using NexusLS.BarTender.Aparencia;

namespace NexusLS.BarTender.Views;

/// <summary>
/// Aviso de sucesso que nunca trava a tela (8.9): aparece embaixo da janela que está aberta, o ✓ se desenha,
/// e some sozinho em poucos segundos. No modo leve entra e sai sem animação.
/// </summary>
public sealed class AvisoFlutuante : Window
{
    public const double SegundosNaTela = 3.2;

    private readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromSeconds(SegundosNaTela) };

    /// <summary>Texto mostrado (já sem o "!" do fim).</summary>
    public string Texto { get; }

    public static string Limpar(string? mensagem)
    {
        var t = (mensagem ?? "").Trim();
        while (t.EndsWith('!')) t = t[..^1].TrimEnd();
        return t;
    }

    public AvisoFlutuante(string titulo, string mensagem)
    {
        Texto = Limpar(mensagem);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Focusable = false;

        var leve = DesempenhoEtiquetas.Leve;
        var moldura = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16, 12, 20, 12),
            Margin = new Thickness(16),
            MaxWidth = 460,
            RenderTransform = new TranslateTransform(0, leve ? 0 : 18),
        };
        moldura.SetResourceReference(Border.BackgroundProperty, "CorPainel");
        moldura.SetResourceReference(Border.BorderBrushProperty, "CorBorda");
        if (!leve) moldura.Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = 0.28, Color = Colors.Black };

        var linha = new StackPanel { Orientation = Orientation.Horizontal };
        var selo = new Grid { Width = 30, Height = 30, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
        var disco = new Ellipse();
        disco.SetResourceReference(Shape.FillProperty, "CorSucessoFundo");
        disco.SetResourceReference(Shape.StrokeProperty, "CorSucessoBorda");
        disco.StrokeThickness = 1;
        var marca = new Path
        {
            Data = Geometry.Parse("M 9,15.5 L 13.5,20 L 21.5,10.5"),
            StrokeThickness = 2.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            StrokeDashArray = new DoubleCollection { 20, 20 },
            StrokeDashOffset = leve ? 0 : 20,
        };
        marca.SetResourceReference(Shape.StrokeProperty, "CorSucesso");
        selo.Children.Add(disco);
        selo.Children.Add(marca);
        linha.Children.Add(selo);

        var textos = new StackPanel();
        var t1 = new TextBlock { Text = titulo, FontWeight = FontWeights.SemiBold, FontSize = 13.5 };
        t1.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        var t2 = new TextBlock { Text = Texto, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
        t2.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        textos.Children.Add(t1);
        if (Texto.Length > 0) textos.Children.Add(t2);
        linha.Children.Add(textos);
        moldura.Child = linha;
        Content = moldura;
        Opacity = leve ? 1 : 0;

        Loaded += (_, _) =>
        {
            Posicionar();
            if (!leve)
            {
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
                ((TranslateTransform)moldura.RenderTransform).BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                marca.BeginAnimation(Shape.StrokeDashOffsetProperty,
                    new DoubleAnimation(20, 0, TimeSpan.FromMilliseconds(380)) { BeginTime = TimeSpan.FromMilliseconds(140), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
            _relogio.Start();
        };
        _relogio.Tick += (_, _) => Encerrar();
        MouseLeftButtonUp += (_, _) => Encerrar();
        Closed += (_, _) => _relogio.Stop();
    }

    private void Posicionar()
    {
        var dono = Owner;
        var area = SystemParameters.WorkArea;
        double esq = area.Left, topo = area.Top, larg = area.Width, alt = area.Height;
        if (dono is { IsVisible: true, WindowState: not WindowState.Minimized })
        {
            esq = dono.Left; topo = dono.Top; larg = dono.ActualWidth; alt = dono.ActualHeight;
            if (dono.WindowState == WindowState.Maximized) { esq = area.Left; topo = area.Top; larg = area.Width; alt = area.Height; }
        }
        Left = esq + (larg - ActualWidth) / 2;
        Top = topo + alt - ActualHeight - 24;
    }

    /// <summary>Fecha agora (no modo normal, com uma saída suave).</summary>
    public void Encerrar()
    {
        _relogio.Stop();
        if (!IsVisible) return;
        if (DesempenhoEtiquetas.Leve) { Close(); return; }
        var saida = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(200));
        saida.Completed += (_, _) => { if (IsVisible) Close(); };
        BeginAnimation(OpacityProperty, saida);
    }

    /// <summary>Mostra o aviso sobre a janela ativa, sem tomar o foco e sem esperar ninguém clicar.</summary>
    public static AvisoFlutuante? Mostrar(string titulo, string mensagem)
    {
        var app = Application.Current;
        if (app is null) return null;
        var aviso = new AvisoFlutuante(titulo, mensagem);
        var dono = app.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w.IsVisible && w is not AvisoFlutuante)
                   ?? app.Windows.OfType<Window>().LastOrDefault(w => w.IsVisible && w is not AvisoFlutuante);
        if (dono is not null) aviso.Owner = dono;
        aviso.Show();
        return aviso;
    }
}
