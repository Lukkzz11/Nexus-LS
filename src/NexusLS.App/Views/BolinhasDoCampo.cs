using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace NexusLS.App.Views;

/// <summary>
/// Todo campo de PIN e de senha do Nexus mostra bolinhas animadas (aprovado em 08/12/2026, seção 8.9): uma por número ou
/// letra, que enchem com um "pop", no lugar dos asteriscos. Liga sozinho em cada <see cref="PasswordBox"/> que carrega
/// (<see cref="LigarEmTodos"/>), por cima do campo, sem mudar o que ele guarda. O do login tem os pontinhos próprios
/// (<see cref="PontosDoPin"/>) e fica de fora (<c>Tag = "bolinhas-proprias"</c>).
/// </summary>
public static class BolinhasDoCampo
{
    public const string Proprias = "bolinhas-proprias";

    public static void LigarEmTodos() =>
        EventManager.RegisterClassHandler(typeof(PasswordBox), FrameworkElement.LoadedEvent, new RoutedEventHandler((o, _) => Ligar((PasswordBox)o)));

    public static void Ligar(PasswordBox campo)
    {
        if (campo.Tag as string == Proprias || campo.GetValue(LigadoProperty) is true) return;
        if (AdornerLayer.GetAdornerLayer(campo) is not { } camada) return; // sem camada: fica o ● simples
        campo.SetValue(LigadoProperty, true);
        var ehPin = (AutomationProperties.GetName(campo) ?? "").Contains("PIN", StringComparison.OrdinalIgnoreCase);
        var pontos = new PontosDoPin { Reservados = ehPin ? PontosDoPin.Minimo : 0, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(14, 0, 0, 0) };
        var adorno = new AdornoDePontos(campo, pontos);
        campo.PasswordChar = ' ';
        campo.CaretBrush = Brushes.Transparent;
        campo.PasswordChanged += (_, _) => pontos.Mostrar(campo.Password.Length);
        campo.Unloaded += (_, _) => { camada.Remove(adorno); campo.SetValue(LigadoProperty, false); };
        camada.Add(adorno);
        pontos.Mostrar(campo.Password.Length);
    }

    private static readonly DependencyProperty LigadoProperty = DependencyProperty.RegisterAttached("Ligado", typeof(bool), typeof(BolinhasDoCampo), new PropertyMetadata(false));

    private sealed class AdornoDePontos : Adorner
    {
        private readonly PontosDoPin _pontos;

        public AdornoDePontos(UIElement alvo, PontosDoPin pontos) : base(alvo)
        {
            _pontos = pontos;
            IsHitTestVisible = false;
            AddVisualChild(pontos);
        }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => _pontos;

        protected override Size MeasureOverride(Size limite)
        {
            _pontos.Measure(limite);
            return AdornedElement.RenderSize;
        }

        protected override Size ArrangeOverride(Size final)
        {
            _pontos.Arrange(new Rect(final));
            return final;
        }
    }
}
