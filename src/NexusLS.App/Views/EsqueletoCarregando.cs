using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using NexusLS.App.Aparencia;

namespace NexusLS.App.Views;

/// <summary>
/// Esqueleto de carregamento (seção 8.2, nº 3): blocos cinza no formato de uma tela (título, cartões de números e
/// linhas de tabela) com um brilho passando a cada 1,1 s, só enquanto os dados não chegam. No modo leve fica parado.
/// </summary>
public sealed class EsqueletoCarregando : Grid
{
    private readonly LinearGradientBrush _tinta;
    private readonly TranslateTransform _brilho = new(-1, 0);

    public EsqueletoCarregando()
    {
        IsHitTestVisible = false;
        Margin = new Thickness(24, 20, 24, 20);
        AutomationProperties_SetName("Carregando a tela");

        var baseCor = (TryFindResource("CorBorda") as SolidColorBrush ?? Brushes.Gainsboro).Color;
        var luz = (TryFindResource("CorPainel") as SolidColorBrush ?? Brushes.White).Color;
        _tinta = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5),
            RelativeTransform = _brilho,
            GradientStops =
            {
                new GradientStop(baseCor, 0), new GradientStop(baseCor, 0.35), new GradientStop(luz, 0.5),
                new GradientStop(baseCor, 0.65), new GradientStop(baseCor, 1),
            },
        };
        Background = Brushes.Transparent;

        var pilha = new StackPanel();
        pilha.Children.Add(Bloco(240, 24, 0));
        pilha.Children.Add(Bloco(380, 12, 8));

        var cartoes = new UniformGrid { Rows = 1, Margin = new Thickness(-6, 22, -6, 0) };
        for (var i = 0; i < 4; i++)
        {
            var c = new Border { Height = 92, Margin = new Thickness(6), CornerRadius = new CornerRadius(10), Background = _tinta, Opacity = 0.6 };
            cartoes.Children.Add(c);
        }
        pilha.Children.Add(cartoes);

        pilha.Children.Add(Bloco(double.NaN, 36, 22));
        double[] larguras = [0.92, 0.78, 0.86, 0.7, 0.9, 0.64, 0.82, 0.74];
        foreach (var l in larguras)
        {
            var linha = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(l, GridUnitType.Star) });
            linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - l, GridUnitType.Star) });
            linha.Children.Add(new Rectangle { Height = 13, RadiusX = 4, RadiusY = 4, Fill = _tinta });
            pilha.Children.Add(linha);
        }
        Children.Add(pilha);

        Loaded += (_, _) => Brilhar();
        Unloaded += (_, _) => _brilho.BeginAnimation(TranslateTransform.XProperty, null);
    }

    private void AutomationProperties_SetName(string nome) => System.Windows.Automation.AutomationProperties.SetName(this, nome);

    private Rectangle Bloco(double largura, double altura, double acima) => new()
    {
        Width = largura, Height = altura, RadiusX = 5, RadiusY = 5, Fill = _tinta,
        HorizontalAlignment = double.IsNaN(largura) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left, Margin = new Thickness(0, acima, 0, 0),
    };

    private void Brilhar()
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) { _brilho.X = 0; return; }
        _brilho.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(-1, 1, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever });
    }
}
