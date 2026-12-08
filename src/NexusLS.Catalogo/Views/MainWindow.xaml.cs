using System.ComponentModel;
using System.Windows;
using NexusLS.Catalogo.Aparencia;
using NexusLS.Catalogo.ViewModels;

namespace NexusLS.Catalogo.Views;

public partial class MainWindow : Window
{
    public MainViewModel ViewModel { get; }

    public MainWindow()
    {
        InitializeComponent();
        ViewModel = new MainViewModel();
        DataContext = ViewModel;
        _pedidosNovos = ViewModel.TotalPedidosNovos;
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(MainViewModel.TotalPedidosNovos)) return;
            var agora = ViewModel.TotalPedidosNovos;
            if (agora > _pedidosNovos) Dispatcher.BeginInvoke(TocarSininho);
            _pedidosNovos = agora;
        };
        Loaded += (_, _) => { if (_pedidosNovos > 0) TocarSininho(); };
    }

    private int _pedidosNovos;

    /// <summary>8.7: pedido novo — o sininho balança e o selo com o número dá um pulo.</summary>
    public void TocarSininho()
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        if (Sininho.RenderTransform is System.Windows.Media.RotateTransform giro)
        {
            var balanca = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(700) };
            double[] angulos = { 0, 18, -16, 12, -9, 5, -2, 0 };
            for (var i = 0; i < angulos.Length; i++)
                balanca.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(angulos[i],
                    System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(100.0 * i))));
            giro.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, balanca);
        }
        if (SeloPedidos.RenderTransform is System.Windows.Media.ScaleTransform escala)
        {
            var pulo = new System.Windows.Media.Animation.DoubleAnimation(1, 1.18, TimeSpan.FromMilliseconds(160)) { AutoReverse = true };
            escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, pulo);
            escala.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, pulo);
        }
    }

    private void AoCarregarJanela(object sender, RoutedEventArgs e)
    {
        GerenciadorDeTema.AplicarBarraDeTitulo(this, GerenciadorDeTema.EscuroAtivo);
    }

    private void AoFecharJanela(object? sender, CancelEventArgs e)
    {
        ViewModel.SalvarLocalSilencioso();
    }
}
