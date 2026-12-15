using System.Globalization;
using System.Windows;
using NexusLS.Core.Diagnostico;

namespace NexusLS.LojaOnline;

public partial class App : Application
{
    public App()
    {
        // O programa fala pt-BR independente do formato regional do Windows (mesma regra do PDV).
        var br = CultureInfo.GetCultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = br;
        CultureInfo.DefaultThreadCurrentUICulture = br;
        CultureInfo.CurrentCulture = br;
        CultureInfo.CurrentUICulture = br;
    }

    private static InstanciaUnica? _instancia;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Um Catálogo só: abrir de novo traz o que já está aberto (e não cria outra janela).
        _instancia = InstanciaUnica.Assumir("NexusCatalogo", TimeSpan.FromSeconds(10));
        if (_instancia is null) { Environment.Exit(0); return; } // ainda não abriu nada: só sai
        _instancia.AoSerChamado(() => Dispatcher.BeginInvoke(() =>
        {
            if (Windows.OfType<Window>().LastOrDefault(w => w.IsVisible) is not { } janela) return;
            janela.Activate();
            InstanciaUnica.TrazerParaFrente(new System.Windows.Interop.WindowInteropHelper(janela).Handle);
        }));
        global::NexusLS.Aparencia.AjusteDeTela.Ligar(); // tela se ajusta ao monitor (8.32)
        base.OnStartup(e);
    }
}
