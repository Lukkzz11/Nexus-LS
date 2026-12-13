using System.Windows;
using NexusLS.BarTender.Services;
using NexusLS.BarTender.Views;

namespace NexusLS.App.Tests;

/// <summary>Aviso de sucesso do Nexus Etiquetas: nunca trava a tela e vem sem "!".</summary>
public sealed class AvisoFlutuanteTests
{
    [Theory]
    [InlineData("Padronização concluída!", "Padronização concluída")]
    [InlineData("Feito!!! ", "Feito")]
    [InlineData("Sem exclamação.", "Sem exclamação.")]
    [InlineData(null, "")]
    public void Limpa_o_ponto_de_exclamacao_do_fim(string? entrada, string esperado) =>
        Assert.Equal(esperado, AvisoFlutuante.Limpar(entrada));

    [Fact]
    public void Sucesso_mostra_o_aviso_e_volta_na_hora_sem_esperar_clique()
    {
        Capturador.Rodar(() =>
        {
            var antes = Application.Current.Windows.OfType<AvisoFlutuante>().Count();
            var tempo = System.Diagnostics.Stopwatch.StartNew();
            new DialogoService().Sucesso("Tudo certo!", "Sucesso");
            tempo.Stop();

            var avisos = Application.Current.Windows.OfType<AvisoFlutuante>().ToList();
            Assert.Equal(antes + 1, avisos.Count);
            Assert.True(tempo.ElapsedMilliseconds < 1500, "o aviso não pode esperar clique");
            Assert.Equal("Tudo certo", avisos.Last().Texto);
            foreach (var a in avisos) a.Close();
        });
    }
}
