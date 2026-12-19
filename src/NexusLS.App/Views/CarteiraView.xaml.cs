using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class CarteiraView : UserControl
{
    private CarteiraViewModel? _ligado;
    private List<string> _ordem = new();   // o último é o cartão da frente

    public CarteiraView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Ligar();
        Loaded += (_, _) => Ligar();
    }

    private void Ligar()
    {
        if (DataContext is not CarteiraViewModel vm || ReferenceEquals(vm, _ligado)) return;
        _ligado = vm;
        vm.Cartoes.CollectionChanged += (_, _) => Dispatcher.BeginInvoke(new Action(Reconstruir), System.Windows.Threading.DispatcherPriority.Background);
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(CarteiraViewModel.Selecionado)) Dispatcher.BeginInvoke(new Action(TrazerParaFrente), System.Windows.Threading.DispatcherPriority.Background); };
        Reconstruir();
    }

    private const double AlturaCartao = 214, AlturaPilha = 440;
    private double Passo => _ordem.Count > 1 ? Math.Min(64, (AlturaPilha - AlturaCartao) / (_ordem.Count - 1)) : 0;

    private ContentPresenter? Carta(string chave) => Pilha.Children.OfType<ContentPresenter>().FirstOrDefault(c => (c.Content as CartaoVisual)?.Chave == chave);

    private void Reconstruir()
    {
        if (Vm is not { } vm) return;
        Pilha.Children.Clear();
        var chaves = vm.Cartoes.Select(c => c.Chave).ToList();
        _ordem = chaves.Where(c => c != vm.ChaveSelecionada).Concat(chaves.Where(c => c == vm.ChaveSelecionada)).ToList();
        var modelo = (DataTemplate)Resources["FaceDoCartao"];
        foreach (var cartao in vm.Cartoes)
        {
            var cp = new ContentPresenter { Content = cartao, ContentTemplate = modelo, Cursor = Cursors.Hand, Width = 340,
                RenderTransformOrigin = new Point(0.5, 1), RenderTransform = new TransformGroup { Children = { new ScaleTransform(1, 1), new TranslateTransform() } } };
            cp.MouseEnter += (_, _) => Elevar(cp, -18);
            cp.MouseLeave += (_, _) => Elevar(cp, 0);
            cp.MouseLeftButtonUp += (_, _) => { if (cp.Content is CartaoVisual c) vm.Selecionar(c.Chave); };
            Canvas.SetLeft(cp, 0);
            Pilha.Children.Add(cp);
        }
        Posicionar(animar: false);
    }

    private void TrazerParaFrente()
    {
        if (Vm is not { ChaveSelecionada: { } chave }) return;
        if (_ordem.Count == 0 || _ordem[^1] == chave) { return; }
        _ordem.Remove(chave); _ordem.Add(chave);
        Posicionar(animar: true);
    }

    private void Posicionar(bool animar)
    {
        var n = _ordem.Count;
        for (var pos = 0; pos < n; pos++)
        {
            if (Carta(_ordem[pos]) is not { } cp) continue;
            var profundidade = n - 1 - pos;                // 0 = frente
            var topo = pos * Passo;
            var escala = 1 - 0.035 * profundidade;
            Panel.SetZIndex(cp, pos);
            var grupo = (TransformGroup)cp.RenderTransform; var sc = (ScaleTransform)grupo.Children[0];
            if (!animar) { Canvas.SetTop(cp, topo); sc.ScaleX = sc.ScaleY = escala; continue; }
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            cp.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(topo, TimeSpan.FromMilliseconds(420)) { EasingFunction = ease });
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(escala, TimeSpan.FromMilliseconds(420)) { EasingFunction = ease });
            sc.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(escala, TimeSpan.FromMilliseconds(420)) { EasingFunction = ease });
        }
    }

    /// <summary>O cartão sobe quando o mouse passa por cima e volta quando sai.</summary>
    private static void Elevar(ContentPresenter cp, double y)
    {
        var t = (TranslateTransform)((TransformGroup)cp.RenderTransform).Children[1];
        t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private async void VerDados_Click(object s, RoutedEventArgs e) { if (Vm is { } v && IdDoCartao(s) is int id) await CarteiraDialogos.VerDadosDoCartaoAsync(Janela, v, id); }

    private CarteiraViewModel? Vm => DataContext as CarteiraViewModel;
    private Window? Janela => Window.GetWindow(this);

    private async void Entrada_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.MovimentoAsync(Janela, v, "entrada"); }
    private async void Saida_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.MovimentoAsync(Janela, v, "saida"); }
    private async void Transferir_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.MovimentoAsync(Janela, v, "transferir"); }
    private async void Retirada_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.MovimentoAsync(Janela, v, "retirada"); }
    private async void Salario_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.MovimentoAsync(Janela, v, "salario"); }
    private async void NovoCartao_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.NovoCartaoOuContaAsync(Janela, v); }
    private async void NovaFixa_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.FixaAsync(Janela, v); }
    private async void MetaLoja_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.MetaAsync(Janela, v, "Loja", "Meta da loja"); }
    private async void MetaVendedor_Click(object s, RoutedEventArgs e) { if (Vm is { } v && s is FrameworkElement { Tag: string nome }) await CarteiraDialogos.MetaAsync(Janela, v, nome, $"Meta de {nome}"); }
    private async void RemoverFixa_Click(object s, RoutedEventArgs e) { if (Vm is { } v && s is FrameworkElement { Tag: int id }) await v.RemoverFixaAsync(id); }

    private static int? IdDoCartao(object s) => s is FrameworkElement { Tag: string chave } && chave.StartsWith('k') && int.TryParse(chave[1..], out var id) ? id : null;
    private async void CompraCartao_Click(object s, RoutedEventArgs e) { if (Vm is { } v && IdDoCartao(s) is int id) await CarteiraDialogos.CompraNoCartaoAsync(Janela, v, id); }
    private async void PagarFatura_Click(object s, RoutedEventArgs e) { if (Vm is { } v && IdDoCartao(s) is int id) await CarteiraDialogos.PagarFaturaAsync(Janela, v, id); }
}
