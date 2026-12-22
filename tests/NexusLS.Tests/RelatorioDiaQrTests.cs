using NexusLS.Core.Services;

namespace NexusLS.Tests;

public class RelatorioDiaQrTests
{
    [Fact]
    public void Codigo_vai_e_volta_e_recusa_o_resto()
    {
        var dia = new DateTime(2026, 12, 22);
        Assert.Equal("NEXUS-DIA:2026-12-22", RelatorioDiaQr.Codigo(dia));
        Assert.Equal(dia, RelatorioDiaQr.LerCodigo(" NEXUS-DIA:2026-12-22 "));
        Assert.Null(RelatorioDiaQr.LerCodigo("NEXUS-DIA:ontem"));
        Assert.Null(RelatorioDiaQr.LerCodigo("https://exemplo"));
        Assert.Null(RelatorioDiaQr.LerCodigo(null));
    }

    [Fact]
    public void Papel_nao_leva_valores_e_cabe_na_bobina()
    {
        var texto = RelatorioDiaQr.TextoDoPapel(new DateTime(2026, 12, 22), "Loja com um nome comprido demais para a bobina", 32,
            new DateTime(2026, 12, 22, 18, 30, 0));
        Assert.DoesNotContain("R$", texto);
        Assert.All(texto.Split('\n'), l => Assert.True(l.Length <= 32));
    }
}
