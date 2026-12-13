using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NexusLS.Core.Services;

namespace NexusLS.App.Views;

/// <summary>
/// Escolher uma cor sem depender de nada do Windows: faixas de matiz, intensidade e brilho, cores prontas e o código
/// "#RRGGBB" (para quem tem a cor da marca anotada). A prévia muda na hora; "Usar esta cor" devolve o código.
/// </summary>
public sealed class SeletorDeCorWindow : Window
{
    private static readonly string[] Rapidas =
    {
        "#DB2777", "#E11D48", "#EA580C", "#D97706", "#CA8A04", "#65A30D", "#15803D", "#0D9488",
        "#0891B2", "#0067B8", "#2563EB", "#4F46E5", "#7C3AED", "#A21D3C", "#0B1F3F", "#0D1526",
        "#1F2328", "#334155", "#64748B", "#0F2A1E",
    };

    private readonly Slider _h = Faixa(0, 360), _s = Faixa(0, 100), _v = Faixa(0, 100);
    private readonly TextBox _hex = new() { MinHeight = 34, MaxLength = 7, FontFamily = new FontFamily("Consolas"), Width = 110, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Border _previa = new() { Height = 64, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1) };
    private bool _mexendo;

    /// <summary>A cor escolhida ("#RRGGBB"); nulo se a janela foi fechada sem confirmar.</summary>
    public string? Escolhida { get; private set; }

    public SeletorDeCorWindow(string titulo, string corAtual)
    {
        Title = "Nexus LS · " + titulo;
        Width = 420; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "CorFundo");
        SetResourceReference(ForegroundProperty, "CorTexto");

        var raiz = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };
        raiz.Children.Add(new TextBlock { Text = titulo, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });
        _previa.SetResourceReference(Border.BorderBrushProperty, "CorBordaCampo");
        raiz.Children.Add(_previa);

        raiz.Children.Add(Rotulo("Matiz (a cor)"));
        raiz.Children.Add(_h);
        raiz.Children.Add(Rotulo("Intensidade"));
        raiz.Children.Add(_s);
        raiz.Children.Add(Rotulo("Brilho (claro ↔ escuro)"));
        raiz.Children.Add(_v);

        var codigo = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        codigo.Children.Add(new TextBlock { Text = "Código da cor", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        codigo.Children.Add(_hex);
        raiz.Children.Add(codigo);

        raiz.Children.Add(Rotulo("Cores prontas"));
        var grade = new WrapPanel();
        foreach (var c in Rapidas)
        {
            var botao = new Button
            {
                Width = 30, Height = 30, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(0), ToolTip = c, Focusable = false,
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)), BorderThickness = new Thickness(1),
            };
            botao.SetResourceReference(Control.BorderBrushProperty, "CorBordaCampo");
            botao.Click += (_, _) => Definir(c);
            grade.Children.Add(botao);
        }
        raiz.Children.Add(grade);

        var botoes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var cancelar = new Button { Content = "Cancelar", MinWidth = 90, Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        var usar = new Button { Content = "Usar esta cor", MinWidth = 120, IsDefault = true };
        cancelar.SetResourceReference(StyleProperty, "BotaoSecundario");
        usar.SetResourceReference(StyleProperty, "BotaoPrimario");
        usar.Click += (_, _) => { Escolhida = TemaDaEmpresa.Normalizar(_hex.Text) ?? TemaDaEmpresa.Normalizar(Atual()); DialogResult = true; };
        botoes.Children.Add(cancelar);
        botoes.Children.Add(usar);
        raiz.Children.Add(botoes);
        Content = raiz;

        _h.ValueChanged += (_, _) => DosFaixas();
        _s.ValueChanged += (_, _) => DosFaixas();
        _v.ValueChanged += (_, _) => DosFaixas();
        _hex.TextChanged += (_, _) =>
        {
            if (_mexendo) return;
            if (TemaDaEmpresa.Normalizar(_hex.Text) is { } ok) Definir(ok, atualizarCodigo: false);
        };
        Definir(TemaDaEmpresa.Normalizar(corAtual) ?? TemaDaEmpresa.PrincipalPadrao);
    }

    private static Slider Faixa(double min, double max) => new() { Minimum = min, Maximum = max, Margin = new Thickness(0, 0, 0, 2), IsMoveToPointEnabled = true };

    private static TextBlock Rotulo(string t)
    {
        var r = new TextBlock { Text = t, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) };
        r.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        return r;
    }

    private string Atual() => TemaDaEmpresa.DeHsv(_h.Value, _s.Value / 100, _v.Value / 100);

    private void DosFaixas()
    {
        if (_mexendo) return;
        var hex = Atual();
        _mexendo = true;
        _hex.Text = hex;
        _mexendo = false;
        Pintar(hex);
    }

    private void Definir(string hex, bool atualizarCodigo = true)
    {
        var (h, s, v) = TemaDaEmpresa.ParaHsv(hex);
        _mexendo = true;
        _h.Value = h; _s.Value = s * 100; _v.Value = v * 100;
        if (atualizarCodigo) _hex.Text = hex;
        _mexendo = false;
        Pintar(hex);
    }

    private void Pintar(string hex) => _previa.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
}
