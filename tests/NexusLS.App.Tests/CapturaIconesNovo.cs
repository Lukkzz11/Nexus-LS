using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using NexusLS.App.Views;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>Os ícones próprios do Nexus (seção 8.7) numa folha, para conferir com a web.</summary>
public sealed class CapturaIconesNovo
{
    public static readonly string[] Nomes =
    [
        "inicio", "pdv", "caixa", "trocas", "orcamentos", "maisvendidos", "desempenho", "resumo", "estoqueloja",
        "estoquefabrica", "configuracoes", "clientes", "relatorios", "gestao", "vendacliente", "pedidos", "estoque", "nuvemsalva", "nuvemcortada", "nuvemsincronizando",
    ];

    [Fact]
    public void Gera_folha_de_icones()
    {
        var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(dir)) return;
        Directory.CreateDirectory(dir);
        Capturador.Desenhar(() =>
        {
            var grade = new WrapPanel { Margin = new Thickness(12), Background = new SolidColorBrush(Color.FromRgb(0x0D, 0x15, 0x26)) };
            foreach (var n in Nomes)
            {
                var celula = new StackPanel { Width = 110, Margin = new Thickness(8) };
                var icone = new IconeNexus { Nome = n, Width = 48, Height = 48, Margin = new Thickness(0, 6, 0, 4) };
                TextElement.SetForeground(celula, Brushes.White);
                celula.Children.Add(icone);
                celula.Children.Add(new TextBlock { Text = n, Foreground = Brushes.White, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center });
                grade.Children.Add(celula);
            }
            return grade;
        }, Path.Combine(dir, "icones-nexus.png"), 760, 440);
    }

    [Fact]
    public async Task Gesto_de_cada_icone_toca_e_volta_ao_lugar()
    {
        Window? janela = null;
        var icones = new List<IconeNexus>();
        Capturador.Rodar(() =>
        {
            var grade = new WrapPanel();
            foreach (var n in Nomes)
            {
                var i = new IconeNexus { Nome = n, Width = 24, Height = 24 };
                icones.Add(i);
                grade.Children.Add(new Button { Content = i });
            }
            janela = new Window { Width = 600, Height = 200, Left = -20000, ShowActivated = false, ShowInTaskbar = false, Content = grade };
            janela.Show();
            foreach (var i in icones) i.Tocar();
        });
        await Task.Delay(300);
        Capturador.Rodar(() => { foreach (var i in icones) i.Soltar(); }); // os do menu ficam enquanto o mouse está em cima
        await Task.Delay(1300);
        Capturador.Rodar(() =>
        {
            // Terminado o gesto, toda parte volta à posição de partida (nada fica torto no menu).
            foreach (var i in icones)
                foreach (var parte in ((Canvas)i.Child).Children.OfType<Canvas>())
                {
                    var g = (TransformGroup)parte.RenderTransform;
                    var giro = ((RotateTransform)g.Children[1]).Angle;
                    if (i.Nome == "nuvemsincronizando") continue; // gira sem parar enquanto sincroniza
                    Assert.Equal(1, ((ScaleTransform)g.Children[0]).ScaleX, 3);
                    Assert.Equal(1, ((ScaleTransform)g.Children[0]).ScaleY, 3);
                    Assert.Equal(0, ((TranslateTransform)g.Children[2]).X, 3);
                    Assert.Equal(0, ((TranslateTransform)g.Children[2]).Y, 3);
                    Assert.True(giro % 90 == 0, $"{i.Nome}: {giro}");
                }
            janela!.Close();
        });
    }

    [Fact]
    public void Todo_icone_desenha_algo() => Capturador.Rodar(() =>
    {
        foreach (var n in Nomes)
        {
            var i = new IconeNexus { Nome = n };
            Assert.True(((Canvas)i.Child).Children.Count > 0, n);
        }
    });
}
