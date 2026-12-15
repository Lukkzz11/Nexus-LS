using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace NexusLS.Core.Sincronizacao.Firebase;

/// <summary>
/// Login Google "de computador": abre o navegador na página do Google, o usuário confirma lá e o Google devolve o código para
/// um endereço local (127.0.0.1). Troca o código pelo id_token (PKCE). O Nexus nunca vê a senha do Google.
/// Precisa de um ID de cliente OAuth do tipo "Aplicativo para computador" criado no Google Cloud do projeto.
/// </summary>
public sealed class LoginGoogleDesktop
{
    private readonly HttpClient _http;
    private readonly Action<string> _abrirNavegador;

    public LoginGoogleDesktop(HttpClient http, Action<string>? abrirNavegador = null)
    {
        _http = http;
        _abrirNavegador = abrirNavegador ?? (url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }));
    }

    /// <summary>Devolve o id_token do Google. Falha com mensagem em português se o usuário não confirmar em 3 minutos.</summary>
    public async Task<string> ObterIdTokenAsync(string clientId, string? clientSecret, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(clientId))
            throw new FalhaLoginException("Falta o ID de cliente do Google (em Avançado).", TipoFalhaLogin.Credenciais);

        var verificador = Base64Url(RandomNumberGenerator.GetBytes(48));
        var desafio = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verificador)));
        var estado = Base64Url(RandomNumberGenerator.GetBytes(16));

        using var ouvinte = IniciarOuvinte(out var porta);
        var redirecionar = $"http://127.0.0.1:{porta}/";
        var url = "https://accounts.google.com/o/oauth2/v2/auth?response_type=code&scope=openid%20email%20profile"
            + $"&client_id={Uri.EscapeDataString(clientId.Trim())}&redirect_uri={Uri.EscapeDataString(redirecionar)}"
            + $"&code_challenge={desafio}&code_challenge_method=S256&state={estado}&prompt=select_account";
        _abrirNavegador(url);

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromMinutes(3));
        string? codigo = null;
        try
        {
            var ctx = await ouvinte.GetContextAsync().WaitAsync(limite.Token);
            var q = ctx.Request.QueryString;
            var ok = q["state"] == estado && !string.IsNullOrEmpty(q["code"]);
            codigo = ok ? q["code"] : null;
            var html = ok ? "<html><body style='font-family:sans-serif;text-align:center;margin-top:15%'><h2>Pronto!</h2><p>Pode fechar esta aba e voltar ao Nexus.</p></body></html>"
                          : "<html><body style='font-family:sans-serif;text-align:center;margin-top:15%'><h2>Não deu certo.</h2><p>Volte ao Nexus e tente de novo.</p></body></html>";
            var bytes = Encoding.UTF8.GetBytes(html);
            ctx.Response.ContentType = "text/html; charset=utf-8";
            ctx.Response.ContentLength64 = bytes.Length;
            await ctx.Response.OutputStream.WriteAsync(bytes, ct);
            ctx.Response.Close();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new FalhaLoginException("O login no Google não foi confirmado a tempo. Tente de novo.", TipoFalhaLogin.Credenciais);
        }
        if (codigo is null) throw new FalhaLoginException("O Google não confirmou o login.", TipoFalhaLogin.Credenciais);

        var campos = new Dictionary<string, string>
        {
            ["code"] = codigo, ["client_id"] = clientId.Trim(), ["redirect_uri"] = redirecionar,
            ["grant_type"] = "authorization_code", ["code_verifier"] = verificador
        };
        if (!string.IsNullOrWhiteSpace(clientSecret)) campos["client_secret"] = clientSecret.Trim();
        HttpResponseMessage resposta;
        try { resposta = await _http.PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(campos), ct); }
        catch (HttpRequestException ex) { throw new FalhaLoginException("Sem conexão com a internet.", TipoFalhaLogin.Conexao, ex); }
        var texto = await resposta.Content.ReadAsStringAsync(ct);
        if (!resposta.IsSuccessStatusCode)
            throw new FalhaLoginException("O Google recusou o login. Confira o ID de cliente (tipo Aplicativo para computador).", TipoFalhaLogin.Credenciais);
        var idToken = JsonNode.Parse(texto)?["id_token"]?.GetValue<string>();
        return string.IsNullOrEmpty(idToken)
            ? throw new FalhaLoginException("O Google não devolveu a identidade.", TipoFalhaLogin.Servidor)
            : idToken;
    }

    private static HttpListener IniciarOuvinte(out int porta)
    {
        for (var i = 0; i < 20; i++)
        {
            var tentativa = Random.Shared.Next(49152, 65000);
            var l = new HttpListener();
            l.Prefixes.Add($"http://127.0.0.1:{tentativa}/");
            try { l.Start(); porta = tentativa; return l; }
            catch (HttpListenerException) { l.Close(); }
        }
        throw new FalhaLoginException("Não consegui abrir uma porta local para o retorno do Google.", TipoFalhaLogin.Conexao);
    }

    private static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
