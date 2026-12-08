using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NexusLS.App.Aparencia;
using NexusLS.Core.Novidades;

namespace NexusLS.App.Views;

/// <summary>
/// "Novidades" depois de atualizar (8.8): uma página por novidade, com ícone, título curto e uma frase; Próximo/Pular,
/// bolinhas mostrando a página e Esc fecha. No modo leve, sem animação.
/// </summary>
public sealed class NovidadesWindow : Window
{
    private static readonly Color Fundo = Color.FromRgb(0x0F, 0x27, 0x47);
    private readonly IReadOnlyList<PaginaDeNovidade> _paginas;
    private readonly Grid _palco = new();
    private readonly StackPanel _bolinhas = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Button _proximo;
    private int _atual = -1;

    public int PaginaAtual => _atual;
    public int TotalDePaginas => _paginas.Count;

    public NovidadesWindow(IReadOnlyList<PaginaDeNovidade> paginas, string versao)
    {
        _paginas = paginas;
        Title = "O que mudou";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Width = 460;
        Height = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var cartao = new Border { CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(Fundo), Margin = new Thickness(18),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 36, ShadowDepth = 10, Direction = 270, Opacity = 0.45 } };
        var grade = new Grid { Margin = new Thickness(26, 22, 26, 22) };
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grade.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grade.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        grade.Children.Add(new TextBlock { Text = $"Novidades da versão {versao}", Foreground = new SolidColorBrush(Color.FromArgb(0xB3, 255, 255, 255)), FontSize = 12.5 });
        Grid.SetRow(_palco, 1);
        grade.Children.Add(_palco);

        var rodape = new Grid();
        rodape.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rodape.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rodape.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var pular = new Button { Content = "Pular", Padding = new Thickness(14, 6, 14, 6), Background = Brushes.Transparent, Foreground = new SolidColorBrush(Color.FromArgb(0xB3, 255, 255, 255)), BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
        pular.Click += (_, _) => Close();
        _proximo = new Button { Padding = new Thickness(18, 7, 18, 7), Background = Brushes.White, Foreground = new SolidColorBrush(Fundo), BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand };
        _proximo.Click += (_, _) => Avancar();
        Grid.SetColumn(_bolinhas, 1);
        Grid.SetColumn(_proximo, 2);
        rodape.Children.Add(pular);
        rodape.Children.Add(_bolinhas);
        rodape.Children.Add(_proximo);
        Grid.SetRow(rodape, 2);
        grade.Children.Add(rodape);

        for (var i = 0; i < paginas.Count; i++)
            _bolinhas.Children.Add(new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Margin = new Thickness(3, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center });
        cartao.Child = grade;
        Content = cartao;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Close(); }
            else if (e.Key is Key.Right or Key.Enter or Key.Space) { e.Handled = true; Avancar(); }
        };
        Loaded += (_, _) => { Focus(); Mostrar(0); };
    }

    /// <summary>Próxima página; na última, fecha.</summary>
    public void Avancar()
    {
        if (_atual + 1 >= _paginas.Count) { Close(); return; }
        Mostrar(_atual + 1);
    }

    private void Mostrar(int i)
    {
        _atual = i;
        var p = _paginas[i];
        _palco.Children.Clear();
        var pilha = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var iconeFundo = new Border
        {
            Width = 104, Height = 104, CornerRadius = new CornerRadius(28), HorizontalAlignment = HorizontalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255)), RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(1, 1),
            Child = new TextBlock { Text = p.Icone, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 46, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        pilha.Children.Add(iconeFundo);
        pilha.Children.Add(new TextBlock { Text = p.Titulo, Foreground = Brushes.White, FontSize = 22, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 24, 0, 8), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        pilha.Children.Add(new TextBlock { Text = p.Frase, Foreground = new SolidColorBrush(Color.FromArgb(0xD9, 255, 255, 255)), FontSize = 14.5,
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 360, LineHeight = 21 });
        _palco.Children.Add(pilha);

        for (var b = 0; b < _bolinhas.Children.Count; b++)
            ((System.Windows.Shapes.Ellipse)_bolinhas.Children[b]).Fill = new SolidColorBrush(b == i ? Colors.White : Color.FromArgb(0x59, 255, 255, 255));
        _proximo.Content = i == _paginas.Count - 1 ? "Começar" : "Próximo";

        if (GerenciadorDeDesempenho.AnimacoesAtivas)
        {
            pilha.Opacity = 0;
            pilha.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
            var pulo = new DoubleAnimation(0.85, 1, TimeSpan.FromMilliseconds(380)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 } };
            ((ScaleTransform)iconeFundo.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty, pulo);
            ((ScaleTransform)iconeFundo.RenderTransform).BeginAnimation(ScaleTransform.ScaleYProperty, pulo);
        }
    }

    /// <summary>Abre por cima da janela dona e guarda que esta versão foi vista.</summary>
    public static void Abrir(Window? dono, string versao, NovidadesVistasStore? guardar = null)
    {
        var janela = new NovidadesWindow(Novidades.Paginas, versao);
        if (dono is { IsLoaded: true }) janela.Owner = dono; else janela.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        guardar?.Marcar(versao);
        janela.ShowDialog();
    }
}
