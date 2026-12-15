using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Markup;

namespace NexusLS.Catalogo;

public partial class App : Application
{
    private static Mutex? _mutexInstancia;

    public App()
    {
        var ptBr = CultureInfo.GetCultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = ptBr;
        CultureInfo.DefaultThreadCurrentUICulture = ptBr;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(ptBr.IetfLanguageTag)));
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        _mutexInstancia = new Mutex(true, "Global\\NexusCatalogo_InstanciaUnica", out var novaInstancia);
        if (!novaInstancia)
        {
            MessageBox.Show("O Nexus Catálogo já está aberto.", "Nexus Catálogo", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(0);
            return;
        }

        global::NexusLS.Aparencia.AjusteDeTela.Ligar(); // tela se ajusta ao monitor (8.32)
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _mutexInstancia?.Dispose();
        base.OnExit(e);
    }
}
