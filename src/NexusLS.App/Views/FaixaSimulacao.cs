using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NexusLS.App.Views;

/// <summary>
/// Faixa do Modo Simulação (8.11): fica no topo de todas as janelas enquanto a simulação está ligada, para ninguém esquecer
/// que nada do que se faz ali é salvo. Tem o botão "Sair da simulação", que fecha o programa e apaga a cópia.
/// </summary>
public sealed class FaixaSimulacao : Border
{
    public FaixaSimulacao()
    {
        Background = new SolidColorBrush(Color.FromRgb(0xB4, 0x53, 0x09)); // âmbar escuro, legível nos dois temas
        Padding = new Thickness(16, 6, 12, 6);
        var texto = new TextBlock
        {
            Text = "SIMULAÇÃO — nada do que você fizer aqui será salvo",
            Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
        };
        var sair = new Button
        {
            Content = "Sair da simulação", Padding = new Thickness(12, 3, 12, 3), Margin = new Thickness(16, 0, 0, 0), Cursor = System.Windows.Input.Cursors.Hand,
            Background = Brushes.White, Foreground = new SolidColorBrush(Color.FromRgb(0x7C, 0x2D, 0x12)), BorderThickness = new Thickness(0), FontSize = 12.5, FontWeight = FontWeights.SemiBold,
        };
        System.Windows.Automation.AutomationProperties.SetName(sair, "Sair da simulação");
        sair.Click += (_, _) => Application.Current?.Shutdown();
        var linha = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(sair, Dock.Right);
        linha.Children.Add(sair);
        linha.Children.Add(texto);
        Child = linha;
        System.Windows.Automation.AutomationProperties.SetName(this, "Faixa de simulação");
    }

    /// <summary>Põe a faixa no topo do conteúdo de uma janela (só se a simulação estiver ligada).</summary>
    public static void Envolver(Window janela)
    {
        if (!App.EmSimulacao || janela.Content is not UIElement original) return;
        janela.Content = null;
        var pilha = new DockPanel { LastChildFill = true };
        var faixa = new FaixaSimulacao();
        DockPanel.SetDock(faixa, Dock.Top);
        pilha.Children.Add(faixa);
        pilha.Children.Add(original);
        janela.Content = pilha;
        janela.Title += " — SIMULAÇÃO";
    }
}
