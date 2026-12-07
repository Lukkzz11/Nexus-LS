using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusLS.App.Views;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>Os avisos do canto aparecem por cima da janela e somem sozinhos; o de erro fica até fechar.</summary>
public sealed class AvisosTests
{
    [Fact]
    public async Task Aviso_aparece_no_canto_e_some_sozinho_mas_erro_fica()
    {
        Window? janela = null;
        Grid? raiz = null;
        Capturador.Rodar(() =>
        {
            raiz = new Grid();
            raiz.SetResourceReference(Panel.BackgroundProperty, "CorFundo");
            janela = new Window { Width = 900, Height = 560, Left = -20000, Top = 0, ShowActivated = false, ShowInTaskbar = false, Content = raiz };
            janela.Show();
            Avisos.Mostrar(TipoAviso.Sucesso, "Cliente salvo. Maria Souza já pode comprar a prazo.", janela);
            Avisos.Mostrar(TipoAviso.Erro, "Não deu para salvar. Confira o telefone.", janela);
        });

        int Cartoes() => Capturador.Rodar(() =>
        {
            var camada = AdornerLayer.GetAdornerLayer(raiz!)!.GetAdorners(raiz!);
            Assert.NotNull(camada);
            var pilha = (StackPanel)VisualTreeHelper.GetChild(camada!.Single(), 0);
            return pilha.Children.Count;
        });

        await Task.Delay(700);
        Assert.Equal(2, Cartoes());

        var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Capturador.Rodar(() =>
            {
                var alvo = (Visual)VisualTreeHelper.GetChild(janela!, 0);
                var bmp = new RenderTargetBitmap((int)janela!.ActualWidth, (int)janela.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(alvo);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bmp));
                using var f = File.Create(Path.Combine(dir, "avisos-janela.png"));
                png.Save(f);
            });
        }

        await Task.Delay(3600);
        Assert.Equal(1, Cartoes()); // o de sucesso saiu sozinho; o de erro continua
        Capturador.Rodar(() => janela!.Close());
    }
}
