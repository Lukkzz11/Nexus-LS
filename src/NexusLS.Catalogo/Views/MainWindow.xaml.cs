using System.ComponentModel;
using System.Windows;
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

    private void AoFecharJanela(object? sender, CancelEventArgs e)
    {
        ViewModel.SalvarLocalSilencioso();
    }
}
