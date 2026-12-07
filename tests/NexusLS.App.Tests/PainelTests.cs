using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media.Animation;
using CommunityToolkit.Mvvm.ComponentModel;
using NexusLS.App.Aparencia;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>Painel que conta (seção 8.2, nº 6): o número sobe até o valor e o texto ligado nunca é perdido.</summary>
public sealed partial class PainelTests
{
    private static string Ultimo(StringAnimationUsingKeyFrames a) => ((DiscreteStringKeyFrame)a.KeyFrames[^1]).Value;
    private static string Primeiro(StringAnimationUsingKeyFrames a) => ((DiscreteStringKeyFrame)a.KeyFrames[0]).Value;

    [Theory]
    [InlineData("R$ 1.234,56", "R$ 0,00")]
    [InlineData("R$ 980", "R$ 0")]
    [InlineData("37 peças", "0 peças")]
    [InlineData("12,5%", "0,0%")]
    [InlineData("-R$ 2.500,00", "-R$ 0,00")]
    public void Contagem_comeca_no_zero_e_termina_no_valor(string texto, string inicio)
    {
        var a = Painel.Quadros(texto)!;
        Assert.Equal(inicio, Primeiro(a));
        Assert.Equal(texto, Ultimo(a));
    }

    [Theory]
    [InlineData("Sem vendas")]
    [InlineData("R$ 0,00")]
    public void Sem_numero_ou_zero_nao_conta(string texto) => Assert.Null(Painel.Quadros(texto));

    private sealed partial class Dados : ObservableObject
    {
        [ObservableProperty] private string _valor = "R$ 1.234,56";
    }

    [Fact]
    public async Task Conta_por_cima_do_texto_ligado_e_recontar_quando_o_valor_muda()
    {
        Window? janela = null;
        TextBlock? tb = null;
        var dados = new Dados();
        Capturador.Rodar(() =>
        {
            tb = new TextBlock();
            tb.SetBinding(TextBlock.TextProperty, new Binding(nameof(Dados.Valor)) { Source = dados });
            Painel.SetEfeito(tb, "Conta");
            janela = new Window { Width = 300, Height = 120, Left = -20000, ShowActivated = false, ShowInTaskbar = false, Content = tb };
            janela.Show();
        });
        if (!Capturador.Rodar(() => GerenciadorDeDesempenho.AnimacoesAtivas)) { Capturador.Rodar(() => janela!.Close()); return; }

        await Task.Delay(250);
        Assert.NotEqual("R$ 1.234,56", Capturador.Rodar(() => tb!.Text)); // no meio da contagem
        await Task.Delay(1200);
        Assert.Equal("R$ 1.234,56", Capturador.Rodar(() => tb!.Text));

        Capturador.Rodar(() => dados.Valor = "R$ 300,00");
        await Task.Delay(1400);
        Assert.Equal("R$ 300,00", Capturador.Rodar(() => tb!.Text)); // o binding continua vivo
        Assert.NotNull(Capturador.Rodar(() => BindingOperations.GetBindingExpression(tb!, TextBlock.TextProperty)));
        Capturador.Rodar(() => janela!.Close());
    }
}
