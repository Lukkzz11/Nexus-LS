using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using NexusLS.App.Aparencia;
using NexusLS.Core.Vitrine;

namespace NexusLS.App.Views;

/// <summary>
/// A vitrine da tela de descanso do PDV (seção 8.2, nº 4 do VISUAL_NOVO), igual à web aprovada: logo e nome da loja,
/// relógio, promoções passando sozinhas (a cada 4 s, com fade, o texto entrando e a foto num zoom lento), pontinhos
/// da posição e a faixa de avisos correndo embaixo. Desenhada num quadro 16:9 que se ajusta a qualquer tela.
/// No modo leve as promoções só trocam (sem fade, zoom nem faixa correndo).
/// </summary>
public sealed class VitrineDeDescanso : Grid
{
    private const double L = 1600, A = 900; // o quadro (16:9)
    public static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(4);

    private static readonly Color Fundo = Color.FromRgb(0x0B, 0x1F, 0x3A);
    private static readonly Color FundoFaixa = Color.FromRgb(0x06, 0x14, 0x2A);
    private static readonly Color Amarelo = Color.FromRgb(0xFA, 0xCC, 0x15);

    private readonly Grid _quadro = new() { Width = L, Height = A, ClipToBounds = true };
    private readonly Grid _slides = new() { Margin = new Thickness(96, 140, 96, 150) };
    private readonly StackPanel _pontos = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(96, 0, 0, 126) };
    private readonly TextBlock _hora = new() { FontSize = 36, FontWeight = FontWeights.SemiBold, Opacity = 0.9, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 44, 64, 0) };
    private readonly TextBlock _nomeLoja = new() { FontSize = 30, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 1000 };
    private readonly Border _logo = new() { Width = 58, Height = 58, CornerRadius = new CornerRadius(29), ClipToBounds = true };
    private readonly Canvas _faixa = new() { ClipToBounds = true };
    private readonly TextBlock _textoFaixa = new() { FontSize = 28, VerticalAlignment = VerticalAlignment.Center };
    private readonly TranslateTransform _correFaixa = new();
    private readonly DispatcherTimer _troca = new() { Interval = Intervalo };
    private readonly DispatcherTimer _relogio = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly List<Slide> _lista = new();
    private int _atual = -1;
    private int _vez; // cada Comecar/Parar: a saída antiga não esconde uma vitrine que voltou

    /// <summary>Para os testes: o relógio mostrado (nulo = a hora de verdade).</summary>
    public Func<DateTime> Agora { get; set; } = () => DateTime.Now;

    public int Atual => _atual;
    public int Quantidade => _lista.Count;
    public string TextoDaFaixa => _textoFaixa.Text;

    public VitrineDeDescanso()
    {
        Background = new SolidColorBrush(Fundo);
        TextElement.SetForeground(this, Brushes.White);
        TextElement.SetFontFamily(this, new FontFamily("Segoe UI"));
        Visibility = Visibility.Collapsed;
        IsHitTestVisible = false;

        // Loja (esquerda) e hora (direita) no alto.
        var loja = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(64, 40, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        loja.Children.Add(_logo);
        loja.Children.Add(_nomeLoja);

        // Faixa de avisos embaixo.
        var faixa = new Border { Height = 90, VerticalAlignment = VerticalAlignment.Bottom, Background = new SolidColorBrush(FundoFaixa), Child = _faixa };
        _textoFaixa.RenderTransform = _correFaixa;
        _faixa.Children.Add(_textoFaixa);
        _faixa.SizeChanged += (_, _) => CorrerFaixa();
        _textoFaixa.SizeChanged += (_, _) => CorrerFaixa();

        _quadro.Children.Add(_slides);
        _quadro.Children.Add(loja);
        _quadro.Children.Add(_hora);
        _quadro.Children.Add(_pontos);
        _quadro.Children.Add(faixa);
        Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = _quadro });

        _troca.Tick += (_, _) => Mostrar(_atual + 1, animar: true);
        _relogio.Tick += (_, _) => AtualizarHora();
    }

    /// <summary>Monta a vitrine: loja, promoções (sem nenhuma, um "Seja bem-vindo!") e os avisos da faixa.</summary>
    public void Preencher(string nomeLoja, ImageSource? logo, IReadOnlyList<PromocaoDaVitrine> promocoes, string textoFaixa)
    {
        _nomeLoja.Text = nomeLoja;
        _logo.Background = new SolidColorBrush(Amarelo);
        _logo.Child = logo is not null
            ? new Image { Source = logo, Stretch = Stretch.UniformToFill }
            : new TextBlock { Text = Iniciais(nomeLoja), FontSize = 22, FontWeight = FontWeights.ExtraBold, Foreground = new SolidColorBrush(Fundo), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

        _slides.Children.Clear();
        _pontos.Children.Clear();
        _lista.Clear();
        var itens = promocoes.Count > 0 ? promocoes : new[] { new PromocaoDaVitrine("Seja bem-vindo", nomeLoja, null, "", null) };
        foreach (var p in itens)
        {
            var s = new Slide(p);
            _lista.Add(s);
            _slides.Children.Add(s.Raiz);
            var ponto = new Border { Height = 14, Width = 14, CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 12, 0), Background = new SolidColorBrush(Color.FromArgb(0x55, 255, 255, 255)) };
            _pontos.Children.Add(ponto);
            s.Ponto = ponto;
        }
        _pontos.Visibility = _lista.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

        _textoFaixa.Text = textoFaixa;
        _atual = -1;
    }

    /// <summary>Aparece (fade de 0,6 s) e começa a passar as promoções.</summary>
    public void Comecar()
    {
        _vez++;
        Visibility = Visibility.Visible;
        AtualizarHora();
        Mostrar(0, animar: false);
        if (GerenciadorDeDesempenho.AnimacoesAtivas)
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        else BeginAnimation(OpacityProperty, null);
        CorrerFaixa();
        _relogio.Start();
        if (_lista.Count > 1) _troca.Start();
    }

    /// <summary>Sai rápido (0,25 s) e para tudo.</summary>
    public void Parar()
    {
        _troca.Stop();
        _relogio.Stop();
        if (Visibility != Visibility.Visible) return;
        if (!GerenciadorDeDesempenho.AnimacoesAtivas) { Esconder(); return; }
        var sai = new DoubleAnimation(0, TimeSpan.FromMilliseconds(250));
        var vez = ++_vez;
        sai.Completed += (_, _) => { if (vez == _vez) Esconder(); };
        BeginAnimation(OpacityProperty, sai);
    }

    private void Esconder()
    {
        BeginAnimation(OpacityProperty, null);
        Visibility = Visibility.Collapsed;
        _correFaixa.BeginAnimation(TranslateTransform.XProperty, null);
        foreach (var s in _lista) s.Parar();
    }

    public bool Ativa => Visibility == Visibility.Visible && _relogio.IsEnabled;

    /// <summary>Passa para a promoção <paramref name="indice"/> (dá a volta no fim).</summary>
    public void Mostrar(int indice, bool animar)
    {
        if (_lista.Count == 0) return;
        indice = ((indice % _lista.Count) + _lista.Count) % _lista.Count;
        var anima = animar && GerenciadorDeDesempenho.AnimacoesAtivas;
        for (var i = 0; i < _lista.Count; i++)
        {
            if (i == indice) _lista[i].Entrar(anima);
            else if (i == _atual) _lista[i].Sair(anima);
            else _lista[i].Parar();
        }
        _atual = indice;
    }

    private void AtualizarHora() => _hora.Text = Agora().ToString("HH:mm");

    /// <summary>A faixa corre da direita para a esquerda sem parar (velocidade fixa, como um letreiro).</summary>
    private void CorrerFaixa()
    {
        Canvas.SetTop(_textoFaixa, Math.Max(0, (_faixa.ActualHeight - _textoFaixa.ActualHeight) / 2));
        if (Visibility != Visibility.Visible || _faixa.ActualWidth < 1 || _textoFaixa.ActualWidth < 1) return;
        if (!GerenciadorDeDesempenho.AnimacoesAtivas)
        {
            _correFaixa.BeginAnimation(TranslateTransform.XProperty, null);
            _correFaixa.X = Math.Max(48, (_faixa.ActualWidth - _textoFaixa.ActualWidth) / 2);
            return;
        }
        var de = _faixa.ActualWidth;
        var ate = -_textoFaixa.ActualWidth;
        var segundos = (de - ate) / 110.0; // ~110 px/s no quadro
        _correFaixa.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(de, ate, TimeSpan.FromSeconds(segundos)) { RepeatBehavior = RepeatBehavior.Forever });
    }

    private static string Iniciais(string nome)
    {
        var partes = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => char.IsLetterOrDigit(p[0])).ToList();
        return partes.Count switch
        {
            0 => "N",
            1 => partes[0][..1].ToUpperInvariant(),
            _ => (partes[0][..1] + partes[1][..1]).ToUpperInvariant()
        };
    }

    /// <summary>Uma promoção: texto à esquerda (selo, nome, "de" riscado, "por" grande) e foto à direita.</summary>
    private sealed class Slide
    {
        public readonly Grid Raiz = new() { Opacity = 0 };
        public Border? Ponto;
        private readonly StackPanel _texto = new() { VerticalAlignment = VerticalAlignment.Center };
        private readonly TranslateTransform _entraTexto = new();
        private readonly ScaleTransform _zoom = new(1.04, 1.04);

        public Slide(PromocaoDaVitrine p)
        {
            Raiz.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            Raiz.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });

            _texto.RenderTransform = _entraTexto;
            _texto.Children.Add(new Border
            {
                Background = new SolidColorBrush(Amarelo), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 5, 14, 6),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock { Text = p.Selo, FontSize = 26, FontWeight = FontWeights.ExtraBold, Foreground = new SolidColorBrush(Fundo) }
            });
            _texto.Children.Add(new TextBlock { Text = p.Nome, FontSize = 60, FontWeight = FontWeights.Bold, LineHeight = 64, TextWrapping = TextWrapping.Wrap, MaxHeight = 140, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 18, 24, 8) });
            if (!string.IsNullOrEmpty(p.De))
                _texto.Children.Add(new TextBlock { Text = p.De, FontSize = 32, Opacity = 0.65, TextDecorations = TextDecorations.Strikethrough });
            if (!string.IsNullOrEmpty(p.Por))
                _texto.Children.Add(new TextBlock { Text = p.Por, FontSize = 92, FontWeight = FontWeights.ExtraBold, Foreground = new SolidColorBrush(Amarelo), Margin = new Thickness(0, 2, 0, 0) });
            Raiz.Children.Add(_texto);

            FrameworkElement figura = Foto(p.Foto) is { } foto
                ? new Border { CornerRadius = new CornerRadius(24), ClipToBounds = true, Child = new Image { Source = foto, Stretch = Stretch.Uniform, MaxHeight = 520 } }
                : DesenhoEtiqueta();
            figura.HorizontalAlignment = HorizontalAlignment.Center;
            figura.VerticalAlignment = VerticalAlignment.Center;
            figura.RenderTransformOrigin = new Point(0.5, 0.5);
            figura.RenderTransform = _zoom;
            Grid.SetColumn(figura, 1);
            Raiz.Children.Add(figura);
        }

        private static ImageSource? Foto(string? caminho)
        {
            if (string.IsNullOrEmpty(caminho)) return null;
            try
            {
                var b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.DecodePixelWidth = 800;
                b.UriSource = new Uri(caminho, UriKind.Absolute);
                b.EndInit();
                b.Freeze();
                return b;
            }
            catch (Exception ex) when (ex is System.IO.IOException or NotSupportedException or UriFormatException or InvalidOperationException or ArgumentException)
            {
                return null; // foto estragada: a promoção vai sem foto
            }
        }

        /// <summary>Sem foto: uma etiqueta de preço grande desenhada no amarelo da loja.</summary>
        private static FrameworkElement DesenhoEtiqueta()
        {
            var amarelo = new SolidColorBrush(Amarelo);
            var etiqueta = new Path
            {
                Data = Geometry.Parse("M2.5 11.6V3.6a1.1 1.1 0 0 1 1.1-1.1h8l9.4 9.4a1.1 1.1 0 0 1 0 1.6l-7.9 7.9a1.1 1.1 0 0 1-1.6 0z M7.5 6.2a1.3 1.3 0 1 0 0.01 0z"),
                Stroke = amarelo, StrokeThickness = 1.1, StrokeLineJoin = PenLineJoin.Round,
                Fill = new SolidColorBrush(Color.FromArgb(0x22, Amarelo.R, Amarelo.G, Amarelo.B))
            };
            return new Viewbox { Width = 380, Height = 380, Child = new Canvas { Width = 24, Height = 24, Children = { etiqueta } } };
        }

        public void Entrar(bool animar)
        {
            Raiz.Visibility = Visibility.Visible;
            if (Ponto is not null)
            {
                Ponto.Background = Brushes.White;
                Largura(Ponto, 42, animar);
            }
            if (!animar)
            {
                Raiz.BeginAnimation(UIElement.OpacityProperty, null);
                Raiz.Opacity = 1;
                _texto.BeginAnimation(UIElement.OpacityProperty, null);
                _entraTexto.BeginAnimation(TranslateTransform.XProperty, null);
                _zoom.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _zoom.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _zoom.ScaleX = _zoom.ScaleY = GerenciadorDeDesempenho.AnimacoesAtivas ? 1.04 : 1;
                if (GerenciadorDeDesempenho.AnimacoesAtivas) Zoom();
                return;
            }
            Raiz.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(800)));
            var suave = new CubicEase { EasingMode = EasingMode.EaseOut };
            _texto.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600)) { BeginTime = TimeSpan.FromMilliseconds(250), EasingFunction = suave, FillBehavior = FillBehavior.HoldEnd });
            _entraTexto.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-14, 0, TimeSpan.FromMilliseconds(600)) { BeginTime = TimeSpan.FromMilliseconds(250), EasingFunction = suave });
            Zoom();
        }

        /// <summary>A foto vai chegando perto devagar (1,04 → 1,14 em 4,2 s).</summary>
        private void Zoom()
        {
            var z = new DoubleAnimation(1.04, 1.14, TimeSpan.FromSeconds(4.2));
            _zoom.BeginAnimation(ScaleTransform.ScaleXProperty, z);
            _zoom.BeginAnimation(ScaleTransform.ScaleYProperty, z);
        }

        public void Sair(bool animar)
        {
            Apagar();
            if (animar) Raiz.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(800)));
            else Parar();
        }

        public void Parar()
        {
            Apagar();
            Raiz.BeginAnimation(UIElement.OpacityProperty, null);
            Raiz.Opacity = 0;
            _zoom.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _zoom.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        }

        private void Apagar()
        {
            if (Ponto is null) return;
            Ponto.Background = new SolidColorBrush(Color.FromArgb(0x55, 255, 255, 255));
            Largura(Ponto, 14, GerenciadorDeDesempenho.AnimacoesAtivas);
        }

        private static void Largura(Border ponto, double largura, bool animar)
        {
            if (animar) ponto.BeginAnimation(WidthProperty, new DoubleAnimation(largura, TimeSpan.FromMilliseconds(400)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            else { ponto.BeginAnimation(WidthProperty, null); ponto.Width = largura; }
        }
    }
}
