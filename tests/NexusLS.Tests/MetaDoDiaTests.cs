using NexusLS.Core.Metas;
using Xunit;

namespace NexusLS.Tests;

public sealed class MetaDoDiaTests
{
    private static readonly DateTime Hoje = new(2026, 12, 8); // terça

    [Fact]
    public void Media_do_mesmo_dia_da_semana_arredondada_em_50()
    {
        var totais = new Dictionary<DateTime, long>
        {
            [Hoje.AddDays(-7)] = 100_000, [Hoje.AddDays(-14)] = 120_000, [Hoje.AddDays(-21)] = 0, [Hoje.AddDays(-28)] = 131_000,
            [Hoje.AddDays(-1)] = 999_999, // outro dia da semana: não conta
        };
        // média de 100.000, 120.000 e 131.000 = 117.000 → R$ 1.170 → R$ 1.200
        Assert.Equal(120_000, MetaDoDia.Sugerir(totais, Hoje));
    }

    [Fact]
    public void Sem_o_mesmo_dia_usa_a_media_dos_dias_com_venda()
    {
        var totais = new Dictionary<DateTime, long> { [Hoje.AddDays(-1)] = 40_000, [Hoje.AddDays(-2)] = 60_000 };
        Assert.Equal(50_000, MetaDoDia.Sugerir(totais, Hoje));
    }

    [Fact]
    public void Sem_venda_nenhuma_nao_ha_meta() => Assert.Equal(0, MetaDoDia.Sugerir(new Dictionary<DateTime, long>(), Hoje));

    [Fact]
    public void Valor_fixo_vence_e_desligada_zera()
    {
        var totais = new Dictionary<DateTime, long> { [Hoje.AddDays(-7)] = 100_000 };
        Assert.Equal(250_000, MetaDoDia.Valendo(new ConfiguracaoMeta(true, 250_000), totais, Hoje));
        Assert.Equal(0, MetaDoDia.Valendo(new ConfiguracaoMeta(false), totais, Hoje));
        Assert.Equal(100_000, MetaDoDia.Valendo(new ConfiguracaoMeta(), totais, Hoje));
    }

    [Fact]
    public void Situacao_e_bateu_agora()
    {
        var antes = new SituacaoMeta(90_000, 100_000);
        var depois = new SituacaoMeta(105_000, 100_000);
        Assert.Equal(0.9, antes.Fracao, 3);
        Assert.Equal(10_000, antes.FaltaCentavos);
        Assert.True(MetaDoDia.BateuAgora(antes, depois));
        Assert.False(MetaDoDia.BateuAgora(depois, new SituacaoMeta(120_000, 100_000)));
        Assert.False(new SituacaoMeta(10, 0).Batida);
    }

    [Fact]
    public void Store_guarda_e_le()
    {
        var arq = Path.Combine(Path.GetTempPath(), "meta-" + Guid.NewGuid() + ".json");
        var s = new ConfiguracaoMetaStore(arq);
        Assert.True(s.Ler().Ligada);
        s.Salvar(new ConfiguracaoMeta(false, 300_000));
        Assert.Equal(new ConfiguracaoMeta(false, 300_000), s.Ler());
        File.Delete(arq);
    }

    [Fact]
    public void Onde_mostrar_e_metas_de_semana_e_mes_ficam_guardados()
    {
        var arq = Path.Combine(Path.GetTempPath(), "meta-" + Guid.NewGuid() + ".json");
        var s = new ConfiguracaoMetaStore(arq);
        var c = new ConfiguracaoMeta(true, 0, null, MostrarNoPdv: false, MostrarNoInicio: true, MostrarPulso: false, MostrarNoResumo: false,
            MetaSemanaCentavos: 800_000, MetaMesCentavos: 3_000_000);
        s.Salvar(c);
        var lida = s.Ler();
        Assert.False(lida.MostrarNoPdv);
        Assert.True(lida.MostrarNoInicio);
        Assert.False(lida.MostrarPulso);
        Assert.False(lida.MostrarNoResumo);
        Assert.Equal(800_000, lida.MetaSemanaCentavos);
        Assert.Equal(3_000_000, lida.MetaMesCentavos);
        File.Delete(arq);
    }

    [Fact]
    public void Arquivo_antigo_sem_os_campos_novos_mostra_tudo_e_sem_meta_de_periodo()
    {
        var arq = Path.Combine(Path.GetTempPath(), "meta-" + Guid.NewGuid() + ".json");
        File.WriteAllText(arq, "{\"Ligada\":true,\"ValorFixoCentavos\":150000,\"PorVendedor\":null}");
        var lida = new ConfiguracaoMetaStore(arq).Ler();
        Assert.True(lida.MostrarNoPdv && lida.MostrarNoInicio && lida.MostrarPulso && lida.MostrarNoResumo);
        Assert.Equal(0, lida.MetaSemanaCentavos);
        Assert.Equal(0, lida.MetaMesCentavos);
        Assert.Equal(150_000, lida.ValorFixoCentavos);
        File.Delete(arq);
    }

    [Fact]
    public void Semana_da_meta_comeca_na_segunda()
    {
        Assert.Equal(new DateTime(2026, 12, 7), MetaDoDia.InicioDaSemana(Hoje));                    // terça → segunda
        Assert.Equal(new DateTime(2026, 12, 7), MetaDoDia.InicioDaSemana(new DateTime(2026, 12, 13))); // domingo → segunda anterior
        Assert.Equal(new DateTime(2026, 12, 7), MetaDoDia.InicioDaSemana(new DateTime(2026, 12, 7)));  // segunda → ela mesma
    }
}

public class MetaPorVendedorTests
{
    [Fact]
    public void Le_e_escreve_a_meta_por_vendedor()
    {
        var d = NexusLS.Core.Metas.ConfiguracaoMeta.LerPorVendedor("Ana = 800,00\n\n  Bruno=1.250,50 ", out var erro);
        Assert.Null(erro);
        var c = new NexusLS.Core.Metas.ConfiguracaoMeta(true, 0, d);
        Assert.Equal(80_000, c.DoVendedor("ana"));
        Assert.Equal(125_050, c.DoVendedor(" Bruno "));
        Assert.Equal(0, c.DoVendedor("Carla"));
        Assert.Equal(0, c.DoVendedor(null));
        NexusLS.Core.Metas.ConfiguracaoMeta.LerPorVendedor("Ana 800", out var e1); Assert.NotNull(e1);
        NexusLS.Core.Metas.ConfiguracaoMeta.LerPorVendedor("Ana = abc", out var e2); Assert.NotNull(e2);
        var volta = NexusLS.Core.Metas.ConfiguracaoMeta.LerPorVendedor(NexusLS.Core.Metas.ConfiguracaoMeta.TextoPorVendedor(d), out var e3);
        Assert.Null(e3); Assert.Equal(d.Count, volta.Count);
    }

    [Fact]
    public void Arquivo_guarda_e_devolve_a_meta_por_vendedor()
    {
        var caminho = Path.Combine(Path.GetTempPath(), "meta-" + Guid.NewGuid() + ".json");
        try
        {
            var store = new NexusLS.Core.Metas.ConfiguracaoMetaStore(caminho);
            store.Salvar(new NexusLS.Core.Metas.ConfiguracaoMeta(true, 100_000, new() { ["Ana"] = 50_000 }));
            var lida = store.Ler();
            Assert.Equal(100_000, lida.ValorFixoCentavos);
            Assert.Equal(50_000, lida.DoVendedor("Ana"));
        }
        finally { File.Delete(caminho); }
    }
}

public class NovidadesTests
{
    [Fact]
    public void So_mostra_uma_vez_por_versao()
    {
        Assert.True(NexusLS.Core.Novidades.Novidades.DeveMostrar(null, "1.2.190"));
        Assert.True(NexusLS.Core.Novidades.Novidades.DeveMostrar("1.2.189", "1.2.190"));
        Assert.False(NexusLS.Core.Novidades.Novidades.DeveMostrar("1.2.190", "1.2.190"));
        Assert.All(NexusLS.Core.Novidades.Novidades.Paginas, p => { Assert.NotEmpty(p.Titulo); Assert.NotEmpty(p.Frase); });
    }

    [Fact]
    public void Arquivo_lembra_a_versao_vista()
    {
        var caminho = Path.Combine(Path.GetTempPath(), "nov-" + Guid.NewGuid() + ".json");
        try
        {
            var store = new NexusLS.Core.Novidades.NovidadesVistasStore(caminho);
            Assert.Null(store.Ler());
            store.Marcar("1.2.190");
            Assert.Equal("1.2.190", store.Ler());
        }
        finally { File.Delete(caminho); }
    }
}
