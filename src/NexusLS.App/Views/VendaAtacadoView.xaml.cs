using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class VendaAtacadoView : UserControl
{
    private VendaAtacadoViewModel? _vm;

    public VendaAtacadoView()
    {
        InitializeComponent();
        Loaded += (_, _) => Ligar();
        DataContextChanged += (_, _) => Ligar();
        Unloaded += (_, _) => Desligar();
        PainelGrade.PreviewKeyDown += GradeTeclas;
    }

    private void Desligar()
    {
        if (_vm is null) return;
        _vm.PedirFocoBusca -= FocarBusca;
        _vm.PedirFocoGrade -= FocarGrade;
        _vm = null;
    }

    private void Ligar()
    {
        Desligar();
        _vm = DataContext as VendaAtacadoViewModel;
        if (_vm is null) return;
        _vm.PedirFocoBusca += FocarBusca;
        _vm.PedirFocoGrade += FocarGrade;
        FocarBusca();
    }

    /// <summary>O leitor de código de barras "digita" no campo de busca: ele precisa estar sempre com o cursor.</summary>
    private void FocarBusca() => Dispatcher.BeginInvoke(new Action(() => { CaixaBusca.Focus(); Keyboard.Focus(CaixaBusca); }), DispatcherPriority.Input);

    private void FocarGrade() => Dispatcher.BeginInvoke(new Action(() =>
    {
        Filhos<TextBox>(ListaGrade).FirstOrDefault(t => t.IsEnabled)?.Focus();
    }), DispatcherPriority.Loaded);

    private void Quantidade_GotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox t) t.SelectAll();
    }

    /// <summary>↑ e ↓ trocam de tamanho; + e − mudam a quantidade; Enter confirma; Esc cancela.</summary>
    private void GradeTeclas(object sender, KeyEventArgs e)
    {
        if (_vm is null || e.OriginalSource is not TextBox caixa || caixa.DataContext is not LinhaGradeAtacadoViewModel linha) return;
        switch (e.Key)
        {
            case Key.Down or Key.Right: caixa.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)); e.Handled = true; break;
            case Key.Up or Key.Left: caixa.MoveFocus(new TraversalRequest(FocusNavigationDirection.Previous)); e.Handled = true; break;
            case Key.Add or Key.OemPlus: linha.MaisCommand.Execute(null); caixa.SelectAll(); e.Handled = true; break;
            case Key.Subtract or Key.OemMinus: linha.MenosCommand.Execute(null); caixa.SelectAll(); e.Handled = true; break;
            case Key.Enter: if (_vm.ConfirmarGradeCommand.CanExecute(null)) _vm.ConfirmarGradeCommand.Execute(null); e.Handled = true; break;
            case Key.Escape: _vm.CancelarGradeCommand.Execute(null); e.Handled = true; break;
        }
    }

    private static IEnumerable<T> Filhos<T>(DependencyObject raiz) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var filho = VisualTreeHelper.GetChild(raiz, i);
            if (filho is T achou) yield return achou;
            foreach (var neto in Filhos<T>(filho)) yield return neto;
        }
    }
}
