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
        };
    }

    /// <summary>
    /// 8.7: recolher/abrir o menu anima a largura em 200 ms. Fechando, os textos somem antes (o gatilho os
    /// esconde na hora); abrindo, eles voltam com um fade só depois de o menu terminar de abrir.
    /// </summary>
    private void AoMudar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != "MenuRecolhido" || !IsLoaded || !GerenciadorDeDesempenho.AnimacoesAtivas) return;
        var de = Raiz.ActualWidth;
        Dispatcher.BeginInvoke(() =>
        {
            var para = Raiz.Width;
            if (double.IsNaN(para) || Math.Abs(para - de) < 1) return;
            var abrindo = para > de;
            var largura = new DoubleAnimation(de, para, TimeSpan.FromMilliseconds(200))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
                FillBehavior = FillBehavior.Stop
            };
            Raiz.BeginAnimation(WidthProperty, largura);
            if (!abrindo) return;
            var volta = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)) { BeginTime = TimeSpan.FromMilliseconds(200) };
            foreach (var t in Textos(Raiz)) t.BeginAnimation(OpacityProperty, volta);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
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
