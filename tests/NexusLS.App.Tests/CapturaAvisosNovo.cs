using System.IO;
using System.Windows;
using System.Windows.Controls;
using NexusLS.App.Views;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>Os avisos animados do canto (seção 8.2, nº 7), no estado final, claro e escuro.</summary>
public sealed class CapturaAvisosNovo
{
    [Fact]
    public void Gera_avisos()
    {
        var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(dir)) return;
        Directory.CreateDirectory(dir);

        FrameworkElement Tela()
        {
            var pilha = new StackPanel { Width = 340, Margin = new Thickness(16), VerticalAlignment = VerticalAlignment.Bottom };
            pilha.Children.Add(new CartaoAviso(TipoAviso.Sucesso, "Produto salvo. Camiseta Surf Azul foi atualizada.", _ => { }));
            pilha.Children.Add(new CartaoAviso(TipoAviso.Erro, "Impressora não respondeu. Confira se ela está ligada e tente de novo.", _ => { }));
            pilha.Children.Add(new CartaoAviso(TipoAviso.Alerta, "Estoque baixo. Bermuda Tactel P: restam 2 peças.", _ => { }));
            pilha.Children.Add(new CartaoAviso(TipoAviso.Info, "Backup concluído", _ => { }));
            var fundo = new Border { Child = pilha };
            fundo.SetResourceReference(Border.BackgroundProperty, "CorFundo");
            return fundo;
        }

        Capturador.Desenhar(Tela, Path.Combine(dir, "avisos-claro.png"), 380, 360);
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { Capturador.Desenhar(Tela, Path.Combine(dir, "avisos-escuro.png"), 380, 360); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
    }
}
