using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NexusLS.App.Aparencia;

/// <summary>
/// "Escreve, Enter, vai para o próximo campo" (o jeito do ARPA). Marque um painel, tela ou janela com
/// <c>aparencia:EnterAvanca.Ativo="True"</c> e, dentro dele, o Enter numa caixa de texto de uma linha (ou lista) passa o foco ao
/// próximo campo; Shift+Enter volta. No último campo o foco cai no botão seguinte (Salvar) e o Enter seguinte aperta o botão.
/// Campo opcional não trava: vazio, é só apertar Enter. Fica de fora, sozinho: caixa de várias linhas (o Enter dela é quebra de
/// linha), caixa que já tem uma ação própria no Enter (busca, adicionar item) e lista com a gaveta aberta.
/// O valor é herdado: marcar o painel de fora vale para tudo que está dentro.
/// </summary>
public static class EnterAvanca
{
    public static readonly DependencyProperty AtivoProperty = DependencyProperty.RegisterAttached(
        "Ativo", typeof(bool), typeof(EnterAvanca),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetAtivo(DependencyObject o) => (bool)o.GetValue(AtivoProperty);
    public static void SetAtivo(DependencyObject o, bool valor) => o.SetValue(AtivoProperty, valor);

    private static bool _registrado;

    /// <summary>Liga o tratamento do Enter (uma vez só, no começo do programa).</summary>
    public static void Registrar()
    {
        if (_registrado) return;
        _registrado = true;
        EventManager.RegisterClassHandler(typeof(TextBox), UIElement.PreviewKeyDownEvent, new KeyEventHandler(AoTeclar));
        EventManager.RegisterClassHandler(typeof(ComboBox), UIElement.PreviewKeyDownEvent, new KeyEventHandler(AoTeclar));
    }

    /// <summary>Esta tecla, neste campo, deve andar para o próximo campo? (separado para poder testar sem tela)</summary>
    public static bool DeveAvancar(DependencyObject campo, Key tecla, ModifierKeys modificadores)
    {
        if (tecla != Key.Enter) return false;
        if ((modificadores & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0) return false;
        if (!GetAtivo(campo)) return false;
        if (campo is TextBox caixa)
        {
            if (caixa.AcceptsReturn || caixa.IsReadOnly) return false;
            if (TemEnterProprio(caixa)) return false;
            // A caixa de texto de dentro de uma lista editável / seletor de data: o dono dela cuida do Enter.
            if (caixa.TemplatedParent is ComboBox { IsDropDownOpen: true }) return false;
            if (caixa.TemplatedParent is ComboBox combo && TemEnterProprio(combo)) return false;
        }
        else if (campo is ComboBox lista)
        {
            if (lista.IsDropDownOpen) return false; // o Enter escolhe o item da lista aberta
            if (TemEnterProprio(lista)) return false;
        }
        return true;
    }

    private static bool TemEnterProprio(UIElement e) =>
        e.InputBindings.OfType<KeyBinding>().Any(k => k.Key is Key.Enter or Key.Return && k.Modifiers == ModifierKeys.None);

    private static void AoTeclar(object sender, KeyEventArgs e)
    {
        if (e.Handled || sender is not UIElement campo) return;
        if (!DeveAvancar(campo, e.Key, Keyboard.Modifiers & ~ModifierKeys.Shift)) return;
        var voltar = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        campo.MoveFocus(new TraversalRequest(voltar ? FocusNavigationDirection.Previous : FocusNavigationDirection.Next));
        e.Handled = true;
    }
}
