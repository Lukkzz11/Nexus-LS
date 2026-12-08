using NexusLS.Core.Metas;
using NexusLS.Core.Services;
using Xunit;

namespace NexusLS.Tests;

public sealed class ResumoDoDiaTests
{
    private static readonly DateTime Dia = new(2026, 12, 8);

    [Fact]
    public void Total_pico_comparacao_e_telas()
    {
        var vendas = new List<(DateTime, long)>
        {
            (Dia.AddHours(10.2), 10_000), (Dia.AddHours(17.1), 20_000), (Dia.AddHours(17.8), 15_000),
        };
        var campeao = new ProdutoMaisVendido(1, 7, "Bermuda tactel azul", null, 23, 103_500, 9);
        var r = ResumoDoDia.Montar(Dia, vendas, 30_000, campeao, new SituacaoMeta(45_000, 40_000));
        Assert.Equal(45_000, r.TotalCentavos);
        Assert.Equal(3, r.Vendas);
        Assert.Equal(15_000, r.TicketMedioCentavos);
        Assert.Equal(17, r.HoraDePico);
        Assert.Equal(50, r.VariacaoPercentual);
        Assert.True(r.MetaBatida);
        Assert.Equal(new[] { "total", "campeao", "pico", "comparacao" }, r.Telas());
    }

    [Fact]
    public void Dia_sem_venda_so_mostra_a_primeira_tela()
    {
        var r = ResumoDoDia.Montar(Dia, new List<(DateTime, long)>(), 0, null, null);
        Assert.Equal(0, r.TotalCentavos);
        Assert.Null(r.HoraDePico);
        Assert.Null(r.VariacaoPercentual);
        Assert.Equal(new[] { "total" }, r.Telas());
    }
}
