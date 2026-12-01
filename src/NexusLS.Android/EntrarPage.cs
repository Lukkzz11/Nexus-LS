namespace NexusLS.Android;

/// <summary>Pede o e-mail e a senha do usuário do Nexus. Devolve true se entrou.</summary>
public sealed class EntrarPage : ContentPage
{
    private readonly TaskCompletionSource<bool> _fim = new();
    public Task<bool> Resultado => _fim.Task;

    public EntrarPage()
    {
        Title = "Entrar";
        var email = new Entry { Placeholder = "E-mail", Keyboard = Keyboard.Email, Text = NuvemDaLoja.Email ?? "" };
        var senha = new Entry { Placeholder = "Senha", IsPassword = true };
        var aviso = new Label { TextColor = Colors.Firebrick, IsVisible = false };
        var entrar = new Button { Text = "Entrar" };
        var voltar = new Button { Text = "Voltar", BackgroundColor = Color.FromArgb("#E4E6EB"), TextColor = Color.FromArgb("#222") };
        entrar.Clicked += async (_, _) =>
        {
            entrar.IsEnabled = false;
            var erro = await NuvemDaLoja.EntrarAsync(email.Text, senha.Text);
            entrar.IsEnabled = true;
            if (erro is null) { _fim.TrySetResult(true); return; }
            aviso.Text = erro;
            aviso.IsVisible = true;
        };
        voltar.Clicked += (_, _) => _fim.TrySetResult(false);
        Content = new VerticalStackLayout
        {
            Padding = 24, Spacing = 12, VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = "Entre com o usuário que você usa no Nexus.", FontSize = 16 },
                email, senha, aviso, entrar, voltar
            }
        };
    }

    protected override bool OnBackButtonPressed()
    {
        _fim.TrySetResult(false);
        return true;
    }
}
