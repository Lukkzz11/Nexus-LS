using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusLS.BarTender.Views;
using NexusLS.Core.Data;

namespace NexusLS.App.Tests;

/// <summary>Captura os popups do Nexus Etiquetas (8.9) claro e escuro. Só roda com NEXUSLS_CAPTURAS_BARTENDER.</summary>
public sealed class CapturaPopupsEtiquetas
{
    [Fact]
    public void Captura_os_popups_claro_e_escuro()
    {
        var pasta = Environment.GetEnvironmentVariable("NEXUSLS_CAPTURAS_BARTENDER");
        if (string.IsNullOrWhiteSpace(pasta)) return;
        Directory.CreateDirectory(pasta);

        Exception? falha = null;
        var thread = new Thread(() =>
        {
            var raiz = Path.Combine(Path.GetTempPath(), "nexus_cap_" + Guid.NewGuid().ToString("N"));
            try
            {
                PastasDoUsuario.RaizSubstituta = raiz;
                var app = new NexusLS.BarTender.App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.DispatcherUnhandledException += (_, e) => e.Handled = true;
                app.InitializeComponent();

                void Tudo(bool escuro)
                {
                    NexusLS.BarTender.Aparencia.GerenciadorDeTema.Aplicar(escuro);
                    var tema = escuro ? "escuro" : "claro";
                    var casos = new (string Nome, string Msg, string Titulo, TipoDialogoFluent Tipo, string Ok, string Cancela)[]
                    {
                        ("limpar-fila", "Limpar todos os itens da fila de impressão?", "Limpar fila", TipoDialogoFluent.Confirmacao, "Limpar", "Cancelar"),
                        ("padronizar", "Aplicar o modelo Tag Loja 1402 em até 12 produtos? Dá para desfazer depois.", "Padronizar etiquetas", TipoDialogoFluent.Confirmacao, "Padronizar", "Cancelar"),
                        ("erro", "Não consegui falar com a impressora. Confira se ela está ligada e tente de novo.", "Impressão", TipoDialogoFluent.Erro, "OK", "Cancelar"),
                        ("info", "Nenhum produto com tamanho zerado.", "Revisão", TipoDialogoFluent.Informacao, "OK", "Cancelar"),
                    };
                    foreach (var c in casos)
                    {
                        var j = new JanelaDialogoFluent(c.Msg, c.Titulo, c.Tipo, c.Ok, c.Cancela) { Left = -20000, Top = 0, ShowActivated = false };
                        j.Show();
                        j.UpdateLayout();
                        Esperar();
                        var alvo = (FrameworkElement)j.Content;
                        var w = (int)Math.Ceiling(j.ActualWidth); var h = (int)Math.Ceiling(j.ActualHeight);
                        var img = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                        img.Render(alvo);
                        var png = new PngBitmapEncoder();
                        png.Frames.Add(BitmapFrame.Create(img));
                        using (var f = File.Create(Path.Combine(pasta, $"popup-{c.Nome}-{tema}.png"))) png.Save(f);
                        j.Close();
                    }
                }
                Tudo(false);
                Tudo(true);
                NexusLS.BarTender.Aparencia.GerenciadorDeTema.Aplicar(false);
                app.Shutdown();
            }
            catch (Exception ex) { falha = ex; }
            finally { PastasDoUsuario.RaizSubstituta = null; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        Assert.Null(falha);
    }

    private static void Esperar()
    {
        var quadro = new System.Windows.Threading.DispatcherFrame();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => quadro.Continue = false));
        System.Windows.Threading.Dispatcher.PushFrame(quadro);
    }
}
