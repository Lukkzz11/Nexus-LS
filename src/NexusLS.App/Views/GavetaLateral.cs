using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using NexusLS.App.Aparencia;

namespace NexusLS.App.Views;

/// <summary>
/// Painel lateral de cadastro (modelo aprovado em 08/12/2026): entra da direita com o resto da tela escurecido.
/// Cada tela põe o formulário dentro e liga "Salvar"; "Cancelar", Esc e o clique no escuro fecham. Sem animação no modo leve.
/// </summary>
public sealed class GavetaLateral : Grid
{
    private readonly TextBlock _titulo = new() { FontSize = 18, FontWeight = FontWeights.SemiBold };
    private readonly ContentPresenter _corpo = new();
    private readonly TranslateTransform _desloca = new();
    private readonly Button _salvar = new() { Content = "Salvar", IsDefault = true, Margin = new Thickness(8, 0, 0, 0) };
    private readonly Button _cancelar = new() { Content = "Cancelar" };

    /// <summary>Chamado ao clicar em Salvar. Devolva true para fechar o painel.</summary>
    public Func<bool>? AoSalvar { get; set; }

    public GavetaLateral()
    {
        Visibility = Visibility.Collapsed;
        Panel.SetZIndex(this, 100);
        _titulo.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        _salvar.SetResourceReference(StyleProperty, "BotaoPrimario");
        _cancelar.SetResourceReference(StyleProperty, "BotaoSecundario");
        var rodape = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0), Children = { _cancelar, _salvar } };
        var conteudo = new DockPanel { LastChildFill = true, Margin = new Thickness(22, 20, 22, 18) };
        DockPanel.SetDock(_titulo, Dock.Top);
        DockPanel.SetDock(rodape, Dock.Bottom);
        conteudo.Children.Add(_titulo);
        conteudo.Children.Add(rodape);
        conteudo.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _corpo, Padding = new Thickness(0, 6, 8, 0) });
        var lateral = new Border
        {
            Width = 440, HorizontalAlignment = HorizontalAlignment.Right, Child = conteudo, RenderTransform = _desloca,
            Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 0, Opacity = 0.35 }
        };
        lateral.SetResourceReference(Border.BackgroundProperty, "CorPainel");
        var veu = new Border { Background = new SolidColorBrush(Color.FromArgb(0x66, 0x0F, 0x17, 0x2A)) };
        veu.MouseLeftButtonUp += (_, _) => Fechar();
        Children.Add(veu);
        Children.Add(lateral);
        _cancelar.Click += (_, _) => Fechar();
        _salvar.Click += (_, _) => { if (AoSalvar?.Invoke() ?? true) Fechar(); };
    }

    public bool Aberta => Visibility == Visibility.Visible;

    public void Abrir(string titulo, UIElement corpo)
    {
        _titulo.Text = titulo;
        _corpo.Content = corpo;
        Visibility = Visibility.Visible;
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return;
        _desloca.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(40, 0, TimeSpan.FromMilliseconds(250)));
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
    }

    public void Fechar()
    {
        BeginAnimation(OpacityProperty, null);
        Visibility = Visibility.Collapsed;
        _corpo.Content = null;
    }

    /// <summary>Liga o Esc da janela para fechar este painel antes de qualquer outra coisa.</summary>
    public void FecharComEsc(Window janela) => janela.PreviewKeyDown += (_, e) =>
    {
        if (e.Key != Key.Escape || !Aberta) return;
        Fechar();
        e.Handled = true;
    };
}
