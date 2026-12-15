using System.Windows;
using System.Windows.Media;

namespace NexusLS.Aparencia;

/// <summary>
/// Tela se ajusta ao monitor (8.32): nenhuma janela passa da área útil da tela (sem a barra de tarefas). Se a janela é maior que a
/// tela, o conteúdo encolhe junto (nada de rodapé cortado); se só está fora do lugar, volta para dentro. Vale para todas as janelas
/// do app; as maximizadas já se ajustam sozinhas. Este arquivo é usado por todos os apps do Hub (compilado em cada um).
/// </summary>
internal static class AjusteDeTela
{
    private static bool _ligado;

    public static void Ligar()
    {
        if (_ligado) return;
        _ligado = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(AoCarregar));
    }

    private static void AoCarregar(object sender, RoutedEventArgs e)
    {
        if (sender is not Window janela || !ReferenceEquals(e.OriginalSource, janela)) return;
        try { Ajustar(janela, SystemParameters.WorkArea); }
        catch (Exception) { /* ajuste de tela nunca derruba a janela */ }
    }

    /// <summary>Calcula a escala e a posição para a janela caber na área útil (público para testar).</summary>
    internal static (double Escala, double Esquerda, double Topo) Calcular(double largura, double altura, double esquerda, double topo, Rect area)
    {
        var escala = Math.Min(1.0, Math.Min(area.Width / Math.Max(largura, 1), area.Height / Math.Max(altura, 1)));
        var l = largura * escala; var a = altura * escala;
        var x = Math.Max(area.Left, Math.Min(esquerda, area.Right - l));
        var y = Math.Max(area.Top, Math.Min(topo, area.Bottom - a));
        return (escala, x, y);
    }

    private static void Ajustar(Window janela, Rect area)
    {
        if (janela.WindowState != WindowState.Normal || janela.AllowsTransparency && janela.WindowStyle == WindowStyle.None) return;
        var l = janela.ActualWidth; var a = janela.ActualHeight;
        if (l <= 0 || a <= 0 || double.IsNaN(janela.Left) || double.IsNaN(janela.Top)) return;
        var (escala, x, y) = Calcular(l, a, janela.Left, janela.Top, area);
        if (escala < 0.999 && janela.Content is FrameworkElement conteudo && conteudo.LayoutTransform is not ScaleTransform)
        {
            conteudo.LayoutTransform = new ScaleTransform(escala, escala);
            janela.SizeToContent = SizeToContent.Manual;
            janela.MaxWidth = area.Width; janela.MaxHeight = area.Height;
            janela.Width = Math.Floor(l * escala); janela.Height = Math.Floor(a * escala);
        }
        if (Math.Abs(janela.Left - x) > 0.5) janela.Left = x;
        if (Math.Abs(janela.Top - y) > 0.5) janela.Top = y;
    }
}
