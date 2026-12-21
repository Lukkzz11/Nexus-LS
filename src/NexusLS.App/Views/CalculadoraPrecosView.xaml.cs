using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class CalculadoraPrecosView : UserControl
{
    public CalculadoraPrecosView()
    {
        InitializeComponent();
        // Enter passa para a próxima caixa (Shift+Enter volta). A busca de produto tem o próprio Enter e fica de fora.
        AddHandler(PreviewKeyDownEvent, new System.Windows.Input.KeyEventHandler(AoApertarTecla), true);
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is CalculadoraPrecosViewModel vm)
                vm.Confirmar = texto =>
                    CaixaDeMensagem.Mostrar(Window.GetWindow(this), texto, "Calculadora de preços", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        };
    }

    private void CopiarPreco_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not CalculadoraPrecosViewModel { PrecoOk: true } vm) return;
        try { Clipboard.SetText(vm.PrecoSugeridoTexto); } catch (System.Runtime.InteropServices.COMException) { /* área de transferência ocupada */ }
    }

    private void AoApertarTecla(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter || e.OriginalSource is not TextBox caixa) return;
        if (caixa.AcceptsReturn || caixa.InputBindings.Count > 0) return;
        var voltar = (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) != 0;
        var direcao = voltar ? System.Windows.Input.FocusNavigationDirection.Previous : System.Windows.Input.FocusNavigationDirection.Next;
        e.Handled = true;
        if (!caixa.MoveFocus(new System.Windows.Input.TraversalRequest(direcao))) return;
        // Depois da última caixa de custo o Enter cai em "Quanto quer lucrar" (e não no botão de salvar padrão).
        if (!voltar && System.Windows.Input.Keyboard.FocusedElement is Button or not (TextBox or Slider) && CaixaLucro.IsVisible)
            CaixaLucro.Focus();
        if (System.Windows.Input.Keyboard.FocusedElement is TextBox novo) novo.SelectAll();
    }
}
