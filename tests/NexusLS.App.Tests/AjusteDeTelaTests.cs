using System.Windows;
using Xunit;

namespace NexusLS.App.Tests;

public class AjusteDeTelaTests
{
    private static readonly Rect Tela1366 = new(0, 0, 1366, 728);   // 1366x768 sem a barra de tarefas

    [Fact]
    public void Janela_que_cabe_nao_muda()
    {
        var (escala, x, y) = NexusLS.Aparencia.AjusteDeTela.Calcular(900, 600, 100, 50, Tela1366);
        Assert.Equal(1.0, escala); Assert.Equal(100, x); Assert.Equal(50, y);
    }

    [Fact]
    public void Janela_alta_demais_encolhe_para_caber_na_altura()
    {
        var (escala, x, y) = NexusLS.Aparencia.AjusteDeTela.Calcular(1000, 1000, 0, 0, Tela1366);
        Assert.Equal(0.728, escala, 3);
        Assert.True(1000 * escala <= 728.001);
    }

    [Fact]
    public void Janela_fora_do_lugar_volta_para_dentro()
    {
        var (_, x, y) = NexusLS.Aparencia.AjusteDeTela.Calcular(800, 600, 900, 500, Tela1366);
        Assert.Equal(566, x); Assert.Equal(128, y);
    }
}
