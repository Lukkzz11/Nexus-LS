using Microsoft.Extensions.DependencyInjection;

namespace NexusLS.Android;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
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