using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusLS.App.Aparencia;
using NexusLS.App.ViewModels;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>Troca de telas: o esqueleto aparece só se a tela demora a carregar e sai quando os dados chegam.</summary>
public sealed class TransicoesTests
{
    private sealed class TelaDeTeste : ViewModelBase
    {
        public Task Carregar(Task dados) => CarregarTelaAsync(() => dados);
    }

    private static int Esqueletos(ContentControl cc) =>
        AdornerLayer.GetAdornerLayer(cc)?.GetAdorners(cc)?.Length ?? 0;

    private static void Salvar(Window janela, string nome)
    {
        var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(dir)) return;
        var bmp = new RenderTargetBitmap((int)janela.ActualWidth, (int)janela.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render((Visual)VisualTreeHelper.GetChild(janela, 0));
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var f = File.Create(Path.Combine(dir, nome));
        png.Save(f);
    }

    [Fact]
    public async Task Esqueleto_aparece_na_carga_demorada_e_sai_quando_os_dados_chegam()
    {
        Window? janela = null;
        ContentControl? cc = null;
        var dados = new TaskCompletionSource();
        TelaDeTeste? tela = null;
        Capturador.Rodar(() =>
        {
            cc = new ContentControl();
            Transicoes.SetTrocaDeTela(cc, true);
            var fundo = new Grid { Children = { cc } };
            fundo.SetResourceReference(Panel.BackgroundProperty, "CorFundo");
            janela = new Window { Width = 1100, Height = 620, Left = -20000, ShowActivated = false, ShowInTaskbar = false, Content = fundo };
            janela.Show();
            tela = new TelaDeTeste();
            _ = tela.Carregar(dados.Task);
            cc.Content = tela;
        });

        // Espera o esqueleto aparecer (até 5 s): com o computador ocupado, 400 ms fixos às vezes não bastavam.
        for (var i = 0; i < 100 && Capturador.Rodar(() => Esqueletos(cc!)) != 1; i++) await Task.Delay(50);
        Assert.Equal(1, Capturador.Rodar(() => Esqueletos(cc!)));
        Assert.True(Capturador.Rodar(() => cc!.Opacity) < 0.01); // a tela vazia não aparece por baixo
        Capturador.Rodar(() => Salvar(janela!, "esqueleto-claro.png"));
        Capturador.Rodar(() => GerenciadorDeTema.Aplicar(true));
        try
        {
            Capturador.Rodar(() => { Transicoes.SetTrocaDeTela(cc!, true); });
            await Task.Delay(100);
        }
        finally { Capturador.Rodar(() => GerenciadorDeTema.Aplicar(false)); }

        Capturador.Rodar(() => dados.SetResult());
        await Task.Delay(500);
        Assert.Equal(0, Capturador.Rodar(() => Esqueletos(cc!)));
        Assert.Equal(1.0, Capturador.Rodar(() => cc!.Opacity));

        // Carga rápida: nem chega a mostrar o esqueleto.
        Capturador.Rodar(() =>
        {
            var rapida = new TelaDeTeste();
            _ = rapida.Carregar(Task.CompletedTask);
            cc!.Content = rapida;
        });
        await Task.Delay(300);
        Assert.Equal(0, Capturador.Rodar(() => Esqueletos(cc!)));
        Capturador.Rodar(() => janela!.Close());
    }
}
