using System.Net;
using System.Text;
using NexusLS.Core.Sincronizacao.Firebase;
using Xunit;

namespace NexusLS.Tests;

public sealed class LoginGoogleDesktopTests
{
    private sealed class Falso : HttpMessageHandler
    {
        public readonly List<(string Url, string Corpo)> Pedidos = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var corpo = r.Content is null ? "" : await r.Content.ReadAsStringAsync(ct);
            Pedidos.Add((r.RequestUri!.ToString(), corpo));
            var json = r.RequestUri.Host.Contains("oauth2") ? "{\"id_token\":\"IDT-GOOGLE\"}"
                : "{\"localId\":\"u1\",\"email\":\"jarbas@x.com\",\"refreshToken\":\"R1\",\"idToken\":\"T1\",\"expiresIn\":\"3600\"}";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class Protetor : IProtetorSegredo
    {
        public string Proteger(string t) => "p:" + t;
        public string? Desproteger(string t) => t.StartsWith("p:") ? t[2..] : null;
    }

    [Fact]
    public async Task Abre_o_navegador_recebe_o_codigo_no_endereco_local_e_entra_no_firebase_sem_senha()
    {
        var falso = new Falso();
        var http = new HttpClient(falso);
        string? urlAberta = null;
        var login = new LoginGoogleDesktop(http, url =>
        {
            urlAberta = url;
            var q = System.Web.HttpUtility.ParseQueryString(new Uri(url).Query);
            // o "navegador": o Google devolve o código para o endereço local
            _ = Task.Run(async () => await new HttpClient().GetAsync($"{q["redirect_uri"]}?code=COD&state={q["state"]}"));
        });

        var idToken = await login.ObterIdTokenAsync("cliente-123.apps.googleusercontent.com", null);

        Assert.Equal("IDT-GOOGLE", idToken);
        Assert.StartsWith("https://accounts.google.com/", urlAberta);
        Assert.Contains("code_challenge_method=S256", urlAberta);
        Assert.Contains(falso.Pedidos, p => p.Url.Contains("oauth2.googleapis.com/token") && p.Corpo.Contains("code=COD") && p.Corpo.Contains("code_verifier="));

        var pasta = Path.Combine(Path.GetTempPath(), "nx_lg_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            var store = new SessaoStore(Path.Combine(pasta, "s.json"));
            var servico = new ServicoLogin(http, "chave", store, new Protetor());
            var sessao = await servico.EntrarComGoogleAsync(idToken);
            Assert.Equal("jarbas@x.com", sessao.Email);
            Assert.Equal("u1", store.Carregar()!.Uid);
            Assert.Contains(falso.Pedidos, p => p.Url.Contains("signInWithIdp") && p.Corpo.Contains("providerId=google.com"));
        }
        finally { Directory.Delete(pasta, true); }
    }

    [Fact]
    public async Task Sem_id_de_cliente_avisa_em_portugues()
    {
        var login = new LoginGoogleDesktop(new HttpClient(new Falso()), _ => { });
        var ex = await Assert.ThrowsAsync<FalhaLoginException>(() => login.ObterIdTokenAsync("", null));
        Assert.Contains("ID de cliente", ex.Message);
    }
}
