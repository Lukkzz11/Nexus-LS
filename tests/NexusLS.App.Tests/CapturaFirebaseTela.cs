using System.Net.Http;
using System.IO;
using System.Windows;
using NexusLS.App.Views;
using NexusLS.Core.Importacao.Erp;
using NexusLS.Core.Sincronizacao.Firebase;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class CapturaFirebaseTela : IDisposable
{
    private sealed class ProtetorFalso : IProtetorSegredo
    {
        public string Proteger(string t) => t;
        public string? Desproteger(string t) => t;
    }
    private sealed class SemRede : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) => throw new HttpRequestException("sem rede");
    }
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "fb-tela-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_pasta)) Directory.Delete(_pasta, true); }

    [Fact]
    public void Gera_a_tela_do_firebase_e_mais_opcoes()
    {
        var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(dir)) return;
        Directory.CreateDirectory(dir); Directory.CreateDirectory(_pasta);
        var firebase = new ConfiguracaoFirebaseStore(Path.Combine(_pasta, "f.json"), new ProtetorFalso());
        var operacional = new NexusLS.Core.Sincronizacao.Operacional.ConfiguracaoOperacionalStore(Path.Combine(_pasta, "o.json"));
        var erp = new ConfiguracaoErpStore(Path.Combine(_pasta, "erp.json"));
        erp.Salvar(new ConfiguracaoErp { ProjectId = "pdv-loja", ApiKey = "k", EmpresaId = "loja-principal", GravacaoAtivada = true, ReceberDoErp = true });
        var conta = new ContaErp(erp, new HttpClient(new SemRede()), new ProtetorFalso(), Path.Combine(_pasta, "s.json"));

        foreach (var escuro in new[] { false, true })
        {
            var tema = escuro ? "escuro" : "claro";
            Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(escuro));
            try
            {
                if (!escuro)
                    Capturador.Desenhar(() =>
                    {
                        var w = new ConexaoBancoWindow(firebase, operacional, erp, conta);
                        var m = w.GetType().GetMethod("MontarFirebase", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                        var conteudo = (FrameworkElement)m.Invoke(w, new object[] { new Window() })!;
                        return new System.Windows.Controls.Viewbox { Stretch = System.Windows.Media.Stretch.Uniform, StretchDirection = System.Windows.Controls.StretchDirection.DownOnly, Child = conteudo };
                    }, Path.Combine(dir, "firebase-notebook-pequeno.png"), 1280, 640);
                foreach (var (metodo, nome, larg) in new[] { ("MontarFirebase", "firebase", 1040) })
                {
                    Capturador.Desenhar(() =>
                    {
                        var w = new ConexaoBancoWindow(firebase, operacional, erp, conta);
                        var m = w.GetType().GetMethod(metodo, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                        return (FrameworkElement)m.Invoke(w, metodo == "MontarFirebase" ? new object[] { new Window() } : null)!;
                    }, Path.Combine(dir, $"{nome}-{tema}.png"), larg, 830);
                }
            }
            finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
        }
    }
}
