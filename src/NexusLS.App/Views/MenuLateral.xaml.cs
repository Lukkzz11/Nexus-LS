using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NexusLS.App.Aparencia;

namespace NexusLS.App.Views;

public partial class MenuLateral : UserControl
{
    private INotifyPropertyChanged? _vm;

    public MenuLateral()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null) _vm.PropertyChanged -= AoMudar;
            _vm = DataContext as INotifyPropertyChanged;
            if (_vm is not null) _vm.PropertyChanged += AoMudar;
            Raiz.Width = Recolhido ? LarguraRecolhido : LarguraAberto;
        };
    }

    private const double LarguraAberto = 228, LarguraRecolhido = 74;

    private bool Recolhido => (DataContext as ViewModels.MainViewModel)?.MenuRecolhido == true;

    /// <summary>
    /// 8.7: recolher/abrir o menu anima a largura em 200 ms. A largura final é posta aqui, na mesma hora em que a
    /// animação começa (antes ela vinha de um gatilho do XAML e a animação só começava um quadro depois: o menu
    /// pulava para o tamanho final e voltava, e era isso que parecia travado). Abrindo, os textos voltam com um
    /// fade depois de o menu terminar de abrir.
    /// </summary>
    private void AoMudar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != "MenuRecolhido") return;
        var para = Recolhido ? LarguraRecolhido : LarguraAberto;
        if (!IsLoaded || !GerenciadorDeDesempenho.AnimacoesAtivas)
        {
            Raiz.BeginAnimation(WidthProperty, null);
            Raiz.Width = para;
            return;
        }
        var de = Raiz.ActualWidth > 0 ? Raiz.ActualWidth : (para == LarguraRecolhido ? LarguraAberto : LarguraRecolhido);
        if (Math.Abs(para - de) < 1) { Raiz.Width = para; return; }
        var abrindo = para > de;
        Raiz.Width = para;
        var largura = new DoubleAnimation(de, para, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.Stop
        };
        Raiz.BeginAnimation(WidthProperty, largura);
        if (!abrindo) return;
        var volta = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)) { BeginTime = TimeSpan.FromMilliseconds(200) };
        foreach (var t in Textos(Raiz)) t.BeginAnimation(OpacityProperty, volta);
    }

    /// <summary>Os textos que só aparecem com o menu aberto (rótulos, teclas e as informações do rodapé).</summary>
    internal IEnumerable<FrameworkElement> Textos(DependencyObject raiz)
    {
        var estilos = new[] { "RotuloMenu", "TeclaMenu", "TextoInfoMenu" }.Select(k => TryFindResource(k)).Where(s => s is not null).ToList();
        var pilha = new Stack<DependencyObject>();
        pilha.Push(raiz);
        while (pilha.Count > 0)
        {
            var d = pilha.Pop();
            if (d is FrameworkElement fe && fe.Style is not null && estilos.Contains(fe.Style)) yield return fe;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) pilha.Push(VisualTreeHelper.GetChild(d, i));
        }
    }
}
