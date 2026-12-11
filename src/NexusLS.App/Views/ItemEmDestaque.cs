using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using NexusLS.App.Aparencia;

namespace NexusLS.App.Views;

/// <summary>
/// 8.4 "Foto do produto na tela do cliente": cada item bipado aparece grande, com a foto, por um instante e depois
/// encolhe descendo para a lista. Sem foto, mostra a inicial do produto num quadrado. Um item novo troca o anterior.
/// </summary>
public sealed class ItemEmDestaque : Border
{
    public static readonly TimeSpan Entrada = TimeSpan.FromMilliseconds(220);
    public static readonly TimeSpan Parado = TimeSpan.FromMilliseconds(1100);
    public static readonly TimeSpan Saida = TimeSpan.FromMilliseconds(320);

    private readonly Image _foto = new() { Stretch = Stretch.UniformToFill };
    private readonly Border _moldura;
    private readonly TextBlock _inicial = new() { FontSize = 120, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA4, 0xB2)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _nome = new() { FontSize = 34, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 18, 0, 0) };
    private readonly TextBlock _preco = new() { FontSize = 30, Foreground = new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80)), TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
    private readonly ScaleTransform _escala = new(1, 1);
    private readonly TranslateTransform _desce = new();
    private int _vez;

    public ItemEmDestaque()
    {
        Visibility = Visibility.Collapsed;
        IsHitTestVisible = false;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x1A, 0x1F, 0x26));
        CornerRadius = new CornerRadius(22);
        Padding = new Thickness(28);
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = new TransformGroup { Children = { _escala, _desce } };
        _moldura = new Border
        {
            Width = 300, Height = 300, CornerRadius = new CornerRadius(16), ClipToBounds = true,
            Background = new SolidColorBrush(Color.FromRgb(0x24, 0x2A, 0x33)),
            Child = new Grid { Children = { _inicial, _foto } },
        };
        Child = new StackPanel { Width = 380, Children = { _moldura, _nome, _preco } };
    }

    /// <summary>Quantas vezes já mostrou (para os testes).</summary>
    public int Mostrados { get; private set; }

    /// <summary>Mostra o item. Devolve false quando as animações estão desligadas (aí a lista basta).</summary>
    public bool Mostrar(string nome, string preco, string? caminhoDaFoto)
    {
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) return false;
        var vez = ++_vez;
        Mostrados++;
        _nome.Text = nome;
        _preco.Text = preco;
        _inicial.Text = string.IsNullOrWhiteSpace(nome) ? "" : nome.Trim()[..1].ToUpperInvariant();
        _foto.Source = Carregar(caminhoDaFoto);

        Visibility = Visibility.Visible;
        BeginAnimation(OpacityProperty, null);
        _desce.BeginAnimation(TranslateTransform.YProperty, null);
        var suave = new CubicEase { EasingMode = EasingMode.EaseOut };
        var entra = new DoubleAnimation(0.85, 1, Entrada) { EasingFunction = new BackEase { Amplitude = 0.3, EasingMode = EasingMode.EaseOut } };
        _escala.BeginAnimation(ScaleTransform.ScaleXProperty, entra);
        _escala.BeginAnimation(ScaleTransform.ScaleYProperty, entra);
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Entrada) { EasingFunction = suave });

        var relogio = new System.Windows.Threading.DispatcherTimer { Interval = Entrada + Parado };
        relogio.Tick += (_, _) =>
        {
            relogio.Stop();
            if (vez != _vez) return;
            var vai = new DoubleAnimation(1, 0.35, Saida) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            _escala.BeginAnimation(ScaleTransform.ScaleXProperty, vai);
            _escala.BeginAnimation(ScaleTransform.ScaleYProperty, vai);
            _desce.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, Math.Max(120, ActualHeight * 0.6), Saida) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
            var some = new DoubleAnimation(1, 0, Saida);
            some.Completed += (_, _) => { if (vez == _vez) Visibility = Visibility.Collapsed; };
            BeginAnimation(OpacityProperty, some);
        };
        relogio.Start();
        return true;
    }

    private static BitmapImage? Carregar(string? caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho) || !File.Exists(caminho)) return null;
        try
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad; // não prende o arquivo
            b.DecodePixelWidth = NexusLS.App.Aparencia.GerenciadorDeDesempenho.LarguraDeFoto(600);
            b.UriSource = new Uri(caminho);
            b.EndInit();
            b.Freeze();
            return b;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or InvalidOperationException)
        {
            return null;
        }
    }
}
