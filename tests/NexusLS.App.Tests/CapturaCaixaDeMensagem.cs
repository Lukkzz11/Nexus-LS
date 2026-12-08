using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>Capturas da caixa de mensagem do Nexus (8.9). Só desenham com NEXUSLS_PRINTS.</summary>
public sealed class CapturaCaixaDeMensagem
{
    [Fact]
    public void Gera_caixas()
    {
        var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(dir)) return;
        Directory.CreateDirectory(dir);
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeDesempenho.Aplicar(NexusLS.Core.Services.ModoDesempenho.Leve));
        void Tudo(string tema)
        {
            var casos = new (string Nome, string Texto, string Titulo, MessageBoxButton B, MessageBoxImage I)[]
            {
                ("info", "Crediário vencido: 3 cliente(s), R$ 4.392,00.", "Avisos do Nexus", MessageBoxButton.OK, MessageBoxImage.Information),
                ("pergunta", "Fazer 3 produto(s) inativos?", "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Question),
                ("alerta", "Devolver R$ 120,00 ao cliente (estorno total)?\nIsso não pode ser desfeito.", "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Warning),
                ("erro", "Não foi possível abrir a Gestão: arquivo em uso.", "Nexus", MessageBoxButton.OK, MessageBoxImage.Error),
            };
            foreach (var c in casos)
                Capturador.Rodar(() =>
                {
                    var j = new NexusLS.App.JanelaMensagem(c.Texto, c.Titulo, c.B, c.I, MessageBoxResult.None) { Left = -20000, Top = 0, ShowActivated = false };
                    j.Show();
                    j.UpdateLayout();
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
                    var alvo = (FrameworkElement)j.Content;
                    var w = (int)Math.Ceiling(j.ActualWidth); var h = (int)Math.Ceiling(j.ActualHeight);
                    var img = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                    img.Render(alvo);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(img));
                    using var f = File.Create(Path.Combine(dir, $"msg-{c.Nome}-{tema}.png"));
                    png.Save(f);
                    j.Close();
                });
        }
        Tudo("claro");
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { Tudo("escuro"); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
    }
}
