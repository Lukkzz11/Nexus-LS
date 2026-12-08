using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusLS.App.Views;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class BolinhasDoCampoTests
{
    private static (Window, PasswordBox) Janela(string nome)
    {
        var campo = new PasswordBox { Width = 260, Height = 40, VerticalContentAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(campo, nome);
        var janela = new Window { Content = new AdornerDecorator { Child = new Grid { Margin = new Thickness(20), Children = { campo } } }, Width = 320, Height = 100, Left = -20000, Top = 0, ShowInTaskbar = false, ShowActivated = false };
        return (janela, campo);
    }

    [Fact]
    public void Campo_de_senha_vira_bolinhas_que_crescem_com_o_que_foi_digitado()
    {
        Capturador.Rodar(() =>
        {
            NexusLS.App.Aparencia.GerenciadorDeDesempenho.Aplicar(NexusLS.Core.Services.ModoDesempenho.Leve);
            var (janela, campo) = Janela("Senha");
            janela.Show();
            BolinhasDoCampo.Ligar(campo);
            Assert.Equal(' ', campo.PasswordChar);
            var camada = AdornerLayer.GetAdornerLayer(campo)!;
            var pontos = FilhosVisuais<PontosDoPin>(camada).Single();
            Assert.Empty(pontos.Children); // senha: nada à mostra sem digitar
            campo.Password = "abcde";
            Assert.Equal(5, pontos.Children.Count);
            Assert.Equal(5, pontos.Cheios);
            campo.Password = "ab";
            Assert.Equal(2, pontos.Children.Count);
            var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
                campo.Password = "abcdef";
                janela.UpdateLayout();
                var alvo = (FrameworkElement)janela.Content;
                var img = new RenderTargetBitmap((int)alvo.ActualWidth, (int)alvo.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                img.Render(alvo);
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(img));
                using var f = File.Create(Path.Combine(dir, "bolinhas-campo.png")); png.Save(f);
            }
            janela.Close();
        });
    }

    [Fact]
    public void Campo_de_PIN_mostra_quatro_bolinhas_desde_o_comeco_e_o_do_login_fica_de_fora()
    {
        Capturador.Rodar(() =>
        {
            var (janela, campo) = Janela("PIN");
            janela.Show();
            BolinhasDoCampo.Ligar(campo);
            Assert.Equal(4, FilhosVisuais<PontosDoPin>(AdornerLayer.GetAdornerLayer(campo)!).Single().Children.Count);
            janela.Close();

            var (j2, proprio) = Janela("PIN");
            proprio.Tag = BolinhasDoCampo.Proprias;
            j2.Show();
            BolinhasDoCampo.Ligar(proprio);
            Assert.NotEqual(' ', proprio.PasswordChar);
            j2.Close();
        });
    }

    private static IEnumerable<T> FilhosVisuais<T>(DependencyObject raiz) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var f = VisualTreeHelper.GetChild(raiz, i);
            if (f is T t) yield return t;
            foreach (var n in FilhosVisuais<T>(f)) yield return n;
        }
    }
}
