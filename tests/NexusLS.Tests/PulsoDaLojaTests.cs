using NexusLS.Core.Metas;
using Xunit;

namespace NexusLS.Tests;

public sealed class PulsoDaLojaTests
{
    private static readonly DateTime Agora = new(2026, 12, 8, 15, 0, 0); // terça

    private static (DateTime, long) V(DateTime dia, double hora, long c) => (dia.Date.AddHours(hora), c);

    [Fact]
    public void Acumulado_de_hoje_e_faixa_do_mesmo_dia_da_semana()
    {
        var vendas = new List<(DateTime, long)>
        {
            V(Agora, 10, 10_000), V(Agora, 14.5, 5_000),
            V(Agora.AddDays(-7), 11, 20_000), V(Agora.AddDays(-7), 16, 10_000),
            V(Agora.AddDays(-14), 12, 40_000),
            V(Agora.AddDays(-1), 9, 99_999), // outro dia da semana não entra na faixa
        };
        var p = PulsoDaLoja.Montar(vendas, Agora);
        Assert.Equal(2, p.Pontos.Count);
        Assert.Equal(10_000, p.Acumulado[12]);
        Assert.Equal(15_000, p.Acumulado[15]);
        Assert.Equal(15_000, p.Acumulado[24]); // depois de agora não sobe
        // faixa: semanas -7 (20k às 11h, 30k às 16h) e -14 (40k às 12h)
        Assert.Equal(20_000, p.NormalMinimo[12]);
        Assert.Equal(40_000, p.NormalMaximo[12]);
        Assert.Equal(30_000, p.NormalMedia[12]);
    }

    [Fact]
    public void Aviso_so_quando_parada_num_horario_que_costuma_vender()
    {
        var historico = new List<(DateTime, long)>
        {
            V(Agora.AddDays(-7), 15, 5_000), V(Agora.AddDays(-14), 14.5, 5_000), V(Agora, 11, 8_000),
        };
        Assert.NotNull(PulsoDaLoja.AvisoDeParada(historico, Agora)); // 4h sem vender e costuma vender às 15h

        var recente = historico.Append(V(Agora, 14.5, 3_000)).ToList();
        Assert.Null(PulsoDaLoja.AvisoDeParada(recente, Agora)); // vendeu há 30 min

        var semHistorico = new List<(DateTime, long)> { V(Agora, 11, 8_000) };
        Assert.Null(PulsoDaLoja.AvisoDeParada(semHistorico, Agora)); // não costuma vender nesse horário
    }
}
