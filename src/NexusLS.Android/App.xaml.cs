using Microsoft.Extensions.DependencyInjection;

namespace NexusLS.Android;

public partial class App : Application
{
	public static bool PularTravaProximaAbertura { get; set; }
	private static DateTime? _foraDaTelaDesde;

	public App()
	{
		InitializeComponent();
		// Abre com o último acesso conferido deste e-mail (nunca com mais permissão); o Firebase confere de novo ao abrir a tela.
		if (NuvemDaLoja.Entrou) Dados.SessaoUsuario.RestaurarSalva(NuvemDaLoja.Email);
		UserAppTheme = Dados.AjustesApp.TemaEscuro ? AppTheme.Dark : AppTheme.Light;
	}

	public static void AplicarTemaERecarregar()
	{
		if (Current is null) return;
		PularTravaProximaAbertura = true;
		Current.UserAppTheme = Dados.AjustesApp.TemaEscuro ? AppTheme.Dark : AppTheme.Light;
		var win = Current.Windows.FirstOrDefault();
		if (win is not null)
		{
			// A tela antiga sai: para o sincronizador dela e solta os avisos (senão cada troca de tema somava mais um).
			if (Shell.Current?.CurrentPage is Pages.HubHostPage antiga) antiga.Desligar();
			win.Page = new AppShell();
		}
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var window = new Window(new AppShell());
		// Só pede a segurança do celular de novo se o app ficou fora da tela por mais de 30 s:
		// compartilhar um PDF, escanear um documento ou ler um QR e voltar logo não tranca o app.
		window.Stopped += (_, _) => _foraDaTelaDesde = DateTime.UtcNow;
		window.Resumed += (_, _) =>
		{
			var fora = _foraDaTelaDesde is { } desde ? DateTime.UtcNow - desde : TimeSpan.MaxValue;
			_foraDaTelaDesde = null;
			if (fora < TimeSpan.FromSeconds(30)) return;
			if (Shell.Current?.CurrentPage is Pages.HubHostPage hub)
				hub.BloquearAoRetomar();
		};
		return window;
	}
}