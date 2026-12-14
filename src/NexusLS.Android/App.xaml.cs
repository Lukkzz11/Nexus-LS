using Microsoft.Extensions.DependencyInjection;

namespace NexusLS.Android;

public partial class App : Application
{
	public static bool PularTravaProximaAbertura { get; set; }

	public App()
	{
		InitializeComponent();
		UserAppTheme = Dados.AjustesApp.TemaEscuro ? AppTheme.Dark : AppTheme.Light;
	}

	public static void AplicarTemaERecarregar()
	{
		if (Current is null) return;
		PularTravaProximaAbertura = true;
		Current.UserAppTheme = Dados.AjustesApp.TemaEscuro ? AppTheme.Dark : AppTheme.Light;
		var win = Current.Windows.FirstOrDefault();
		if (win is not null)
			win.Page = new AppShell();
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var window = new Window(new AppShell());
		window.Resumed += (_, _) =>
		{
			if (Shell.Current?.CurrentPage is Pages.HubHostPage hub)
				hub.BloquearAoRetomar();
		};
		return window;
	}
}