using System.Windows.Controls;
using System.Windows.Input;

namespace NexusLS.BarTender.Views.Designer;

public partial class InspectorDesigner : UserControl
{
    public InspectorDesigner()
    {
        InitializeComponent();
    }

    private void FolhaTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox tb)
        {
            var be = tb.GetBindingExpression(TextBox.TextProperty);
            be?.UpdateSource();
            Keyboard.ClearFocus();
            this.Focus();
            e.Handled = true;
        }
    }

    private readonly HashSet<string> _camadasJaMostradas = new();
    private bool _listaPronta;

    /// <summary>Camada nova na lista: a linha abre espaço (cresce da altura zero) e aparece. A lista é refeita a cada mudança, por isso só anima quem ainda não tinha sido mostrado.</summary>
    private void LinhaDaCamada_Loaded(object sender, System.Windows.RoutedEventArgs e)
    {
        if (sender is not System.Windows.FrameworkElement linha || linha.DataContext is not Models.Designer.ElementoDesign el) return;
        if (!_listaPronta)
        {
            // As linhas que já estavam na primeira carga da lista não animam.
            _camadasJaMostradas.Add(el.Id);
            Dispatcher.BeginInvoke(() => _listaPronta = true, System.Windows.Threading.DispatcherPriority.ContextIdle);
            return;
        }
        if (!_camadasJaMostradas.Add(el.Id) || !EfeitosEtiquetas.Ligados) return;
        var escala = new System.Windows.Media.ScaleTransform(1, 0);
        linha.LayoutTransform = escala;
        var curva = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        var abre = new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = curva };
        abre.Completed += (_, _) => linha.LayoutTransform = System.Windows.Media.Transform.Identity;
        escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, abre);
        linha.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop });
    }
}
