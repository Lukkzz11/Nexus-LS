using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using NexusLS.App.Aparencia;
using Path = System.Windows.Shapes.Path;

namespace NexusLS.App;

/// <summary>
/// A caixa de mensagem do Nexus (seção 8.9 do VISUAL_NOVO): no lugar do <c>MessageBox</c> do Windows, uma janela no visual
/// novo (canto 14, ícone redondo por tipo, botões do programa, claro e escuro). Usa as mesmas opções do MessageBox, então
/// a troca é direta. Só para o que precisa de resposta ou de leitura; sucesso não trava a tela (use <c>Avisos</c>).
/// </summary>
public static class CaixaDeMensagem
{
    public static MessageBoxResult Mostrar(string texto, string titulo = "Nexus", MessageBoxButton botoes = MessageBoxButton.OK,
        MessageBoxImage imagem = MessageBoxImage.None, MessageBoxResult padrao = MessageBoxResult.None) =>
        Mostrar(null, texto, titulo, botoes, imagem, padrao);

    public static MessageBoxResult Mostrar(Window? dono, string texto, string titulo = "Nexus", MessageBoxButton botoes = MessageBoxButton.OK,
        MessageBoxImage imagem = MessageBoxImage.None, MessageBoxResult padrao = MessageBoxResult.None)
    {
        var app = Application.Current;
        if (app is null) return Resposta.Neutra(botoes);
        if (!app.Dispatcher.CheckAccess()) return app.Dispatcher.Invoke(() => Mostrar(dono, texto, titulo, botoes, imagem, padrao));
        dono ??= app.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? app.MainWindow;
        if (dono is { IsLoaded: false } || dono is { Visibility: not System.Windows.Visibility.Visible }) dono = null;
        var janela = new JanelaMensagem(texto, titulo, botoes, imagem, padrao);
        if (dono is not null && !ReferenceEquals(dono, janela)) { janela.Owner = dono; janela.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else janela.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        janela.ShowDialog();
        return janela.Escolha;
    }

    internal static class Resposta
    {
        /// <summary>O que vale quando a pessoa fecha sem escolher (Esc): a saída mais segura.</summary>
        public static MessageBoxResult Neutra(MessageBoxButton b) => b switch
        {
            MessageBoxButton.OK => MessageBoxResult.OK,
            MessageBoxButton.OKCancel => MessageBoxResult.Cancel,
            MessageBoxButton.YesNoCancel => MessageBoxResult.Cancel,
            _ => MessageBoxResult.No,
        };
    }
}

public sealed class JanelaMensagem : Window
{
    public MessageBoxResult Escolha { get; private set; }

    public JanelaMensagem(string texto, string titulo, MessageBoxButton botoes, MessageBoxImage imagem, MessageBoxResult padrao)
    {
        Escolha = CaixaDeMensagem.Resposta.Neutra(botoes);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = titulo;
        AutomationProperties.SetName(this, titulo);
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        var (chave, desenho, aro) = imagem switch
        {
            MessageBoxImage.Error => ("CorPerigo", "M7,7 L17,17 M17,7 L7,17", false),
            MessageBoxImage.Warning => ("CorAviso", "M12,6 L12,14 M12,18.5 L12,18.51", false),
            MessageBoxImage.Question => ("CorPrimaria", "M9.5,9.5 C9.5,6.5 14.5,6.5 14.5,9.5 C14.5,11.5 12,11.5 12,14 M12,18.2 L12,18.21", true),
            _ => ("CorPrimaria", "M12,11 L12,17 M12,7.5 L12,7.51", true),
        };
        var cor = (Application.Current?.TryFindResource(chave) as SolidColorBrush) ?? Brushes.SteelBlue;
        var traco = new Path
        {
            Data = Geometry.Parse(desenho), StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        };
        traco.SetResourceReference(Shape.StrokeProperty, chave);
        var tela = new Canvas { Width = 24, Height = 24, Children = { traco } };
        if (aro)
        {
            var circulo = new Ellipse { Width = 20, Height = 20, StrokeThickness = 1.6 };
            circulo.SetResourceReference(Shape.StrokeProperty, chave);
            Canvas.SetLeft(circulo, 2); Canvas.SetTop(circulo, 2);
            tela.Children.Insert(0, circulo);
        }
        var icone = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(22), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 16, 0),
            Background = new SolidColorBrush(Color.FromArgb(0x26, cor.Color.R, cor.Color.G, cor.Color.B)),
            Child = new Viewbox { Width = 26, Height = 26, Child = tela },
        };

        var textos = new StackPanel { MaxWidth = 380 };
        var cabeca = new TextBlock { Text = titulo, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        cabeca.SetResourceReference(TextBlock.ForegroundProperty, "CorTextoSuave");
        var corpo = new TextBlock { Text = texto, FontSize = 14.5, TextWrapping = TextWrapping.Wrap, LineHeight = 21 };
        corpo.SetResourceReference(TextBlock.ForegroundProperty, "CorTexto");
        textos.Children.Add(cabeca);
        textos.Children.Add(corpo);

        var topo = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(26, 24, 26, 22) };
        topo.Children.Add(icone);
        topo.Children.Add(textos);

        var rodape = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(18, 12, 18, 12) };
        var linha = new Border { BorderThickness = new Thickness(0, 1, 0, 0), CornerRadius = new CornerRadius(0, 0, 14, 14), Child = rodape };
        linha.SetResourceReference(Border.BorderBrushProperty, "CorBorda");
        linha.SetResourceReference(Border.BackgroundProperty, "CorFundo");

        var perigo = imagem is MessageBoxImage.Warning or MessageBoxImage.Error && botoes is MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel;
        var lista = botoes switch
        {
            MessageBoxButton.OK => new[] { MessageBoxResult.OK },
            MessageBoxButton.OKCancel => new[] { MessageBoxResult.Cancel, MessageBoxResult.OK },
            MessageBoxButton.YesNo => new[] { MessageBoxResult.No, MessageBoxResult.Yes },
            _ => new[] { MessageBoxResult.Cancel, MessageBoxResult.No, MessageBoxResult.Yes },
        };
        var principal = padrao != MessageBoxResult.None && lista.Contains(padrao) ? padrao : lista[^1];
        Button? foco = null;
        foreach (var r in lista)
        {
            var ehPrincipal = r == principal;
            var b = new Button
            {
                Content = r switch { MessageBoxResult.Yes => "Sim", MessageBoxResult.No => "Não", MessageBoxResult.Cancel => "Cancelar", _ => "OK" },
                MinWidth = 88, Margin = new Thickness(8, 0, 0, 0),
                IsDefault = ehPrincipal, IsCancel = r == CaixaDeMensagem.Resposta.Neutra(botoes),
            };
            b.SetResourceReference(StyleProperty, ehPrincipal ? (perigo && r == MessageBoxResult.Yes ? "BotaoPerigo" : "BotaoPrimario") : "BotaoSecundario");
            var escolhido = r;
            b.Click += (_, _) => { Escolha = escolhido; Close(); };
            rodape.Children.Add(b);
            if (ehPrincipal) foco = b;
        }

        var miolo = new StackPanel { Children = { topo, linha } };
        var moldura = new Border
        {
            CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Margin = new Thickness(18), MinWidth = 360, Child = miolo,
            Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 8, Direction = 270, Opacity = 0.3, Color = Color.FromRgb(13, 21, 38) },
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1),
        };
        moldura.SetResourceReference(Border.BackgroundProperty, "CorPainel");
        moldura.SetResourceReference(Border.BorderBrushProperty, "CorBorda");
        Content = moldura;

        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is not Button) { try { DragMove(); } catch (InvalidOperationException) { } } };
        Loaded += (_, _) =>
        {
            foco?.Focus();
            if (!GerenciadorDeDesempenho.AnimacoesAtivas) return;
            var dur = TimeSpan.FromMilliseconds(180);
            moldura.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur));
            // Outro efeito da janela pode ter trocado o RenderTransform: nunca assumir o tipo (isso causava "Specified cast is not valid").
            if (moldura.RenderTransform is not ScaleTransform { IsFrozen: false } esc) { esc = new ScaleTransform(1, 1); moldura.RenderTransform = esc; }
            var pulo = new DoubleAnimation(0.94, 1, dur) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            esc.BeginAnimation(ScaleTransform.ScaleXProperty, pulo);
            esc.BeginAnimation(ScaleTransform.ScaleYProperty, pulo);
        };
    }
}
