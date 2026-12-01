namespace NexusLS.Android;

public partial class MainPage : ContentPage
{
    private const string ChaveEndereco = "endereco";

    public MainPage()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (EnderecoSalvo is null) await PedirEnderecoAsync();
        else Abrir();
        await VerificarAtualizacaoAsync();
    }

    private bool _verificou;

    /// <summary>Uma vez por abertura do app: se há versão nova no GitHub, oferece instalar.</summary>
    private async Task VerificarAtualizacaoAsync()
    {
        if (_verificou) return;
        _verificou = true;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var atual = NexusLS.Core.Atualizacao.VersaoPrograma.TryParse(AppInfo.Current.VersionString, out var v) ? v : default;
            var nova = await AtualizadorDoApp.VerificarAsync(http, atual);
            if (nova is null) return;
            if (!await DisplayAlertAsync("Atualização do Nexus Mobile", $"Chegou a versão {nova.Versao}. Baixar e instalar agora?", "Atualizar", "Depois")) return;

            using var longo = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            var arquivo = Path.Combine(InstaladorDeApk.PastaDoDownload, AtualizadorDoApp.NomeDoApk);
            await AtualizadorDoApp.BaixarAsync(longo, nova, arquivo);
            if (!InstaladorDeApk.Instalar(arquivo))
            {
                await DisplayAlertAsync("Falta uma permissão", "Libere \"Instalar apps desconhecidos\" para o Nexus Mobile na tela que abriu, volte e abra o app de novo.", "OK");
                _verificou = false;
            }
        }
        catch (Exception erro)
        {
            // Sem internet ou GitHub fora do ar não pode atrapalhar o uso do app.
            System.Diagnostics.Debug.WriteLine("atualização: " + erro.Message);
        }
    }

    private static string? EnderecoSalvo => Preferences.Default.Get<string?>(ChaveEndereco, null);

    /// <summary>Aceita "192.168.0.4", "192.168.0.4:5123" ou o endereço completo. Só rede local, só HTTP.</summary>
    public static string? NormalizarEndereco(string? texto)
    {
        var t = (texto ?? "").Trim();
        if (t.Length == 0) return null;
        if (!t.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) t = "http://" + t;
        if (!Uri.TryCreate(t, UriKind.Absolute, out var u) || u.Host.Length == 0) return null;
        var porta = u.IsDefaultPort ? 5123 : u.Port;
        return $"http://{u.Host}:{porta}/";
    }

    private async Task PedirEnderecoAsync()
    {
        var atual = EnderecoSalvo?.Replace("http://", "").TrimEnd('/') ?? "";
        var resposta = await DisplayPromptAsync("Endereço do computador",
            "Digite o endereço que aparece na janela do Nexus Móvel no computador da loja (exemplo: 192.168.0.4:5123).",
            "Salvar", "Cancelar", "192.168.0.4:5123", 40, Keyboard.Url, atual);
        if (resposta is null) { Mostrar(EnderecoSalvo is null ? "Falta informar o endereço do computador da loja." : null); return; }

        var endereco = NormalizarEndereco(resposta);
        if (endereco is null)
        {
            await DisplayAlertAsync("Endereço inválido", "Confira o endereço e tente de novo.", "OK");
            await PedirEnderecoAsync();
            return;
        }
        Preferences.Default.Set(ChaveEndereco, endereco);
        Abrir();
    }

    private void Abrir()
    {
        var endereco = EnderecoSalvo;
        if (endereco is null) return;
        Endereco.Text = endereco;
        Mostrar(null);
        Pagina.Source = new UrlWebViewSource { Url = endereco };
        Pagina.IsVisible = true;
    }

    private void Mostrar(string? aviso)
    {
        Aviso.IsVisible = aviso is not null;
        TextoAviso.Text = aviso;
        if (aviso is not null) Pagina.IsVisible = false;
    }

    private void AoNavegar(object? sender, WebNavigatedEventArgs e)
    {
        if (e.Result == WebNavigationResult.Success) return;
        Mostrar("Não consegui falar com o computador da loja. Confira se o Nexus Móvel está aberto lá e se o celular está no mesmo Wi-Fi.");
    }

    private void AoTentar(object? sender, EventArgs e) => Abrir();
    private async void AoTrocarEndereco(object? sender, EventArgs e) => await PedirEnderecoAsync();

    private async void AoLerCodigo(object? sender, EventArgs e)
    {
        var pagina = new LeitorPage();
        await Navigation.PushModalAsync(pagina);
        var codigo = await pagina.Resultado;
        await Navigation.PopModalAsync();
        if (string.IsNullOrWhiteSpace(codigo)) return;

        // Escreve o código no campo da página e aperta Enter, como se tivesse sido digitado.
        var js = "(function(c){var cx=document.getElementById('aba-contagem');var i=document.getElementById(cx&&!cx.hidden?'contagem-codigo':'codigo');if(!i)return;i.value=c;" +
                 "i.dispatchEvent(new Event('input',{bubbles:true}));" +
                 "i.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true}));})(" +
                 System.Text.Json.JsonSerializer.Serialize(codigo.Trim()) + ");";
        await Pagina.EvaluateJavaScriptAsync(js);
    }
}
