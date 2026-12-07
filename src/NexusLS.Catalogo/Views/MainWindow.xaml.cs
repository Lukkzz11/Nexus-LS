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
