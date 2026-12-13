using NexusLS.Core.Services;

namespace NexusLS.Tests;

/// <summary>Editor de tema: de três cores saem todas as outras, legíveis no claro e no escuro.</summary>
public class TemaDaEmpresaTests
{
    [Theory]
    [InlineData("#db2777", "#DB2777")]
    [InlineData("db2777", "#DB2777")]
    [InlineData("#abc", "#AABBCC")]
    [InlineData("  #0b1f3f ", "#0B1F3F")]
    public void Normaliza_cores_validas(string entrada, string esperado) => Assert.Equal(esperado, TemaDaEmpresa.Normalizar(entrada));

    [Theory]
    [InlineData("")] [InlineData(null)] [InlineData("#12")] [InlineData("#GGGGGG")] [InlineData("rosa")] [InlineData("#1234567")]
    public void Recusa_o_que_nao_e_cor(string? entrada) => Assert.Null(TemaDaEmpresa.Normalizar(entrada));

    [Fact]
    public void Sem_escolha_nada_e_trocado()
    {
        Assert.Empty(TemaDaEmpresa.Derivar(CoresDaEmpresa.Padrao, false));
        Assert.Empty(TemaDaEmpresa.Derivar(CoresDaEmpresa.Padrao, true));
        Assert.True(CoresDaEmpresa.Padrao.EhPadrao);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cores_derivadas_trocam_os_pinceis_certos_e_o_texto_do_botao_le_bem(bool escuro)
    {
        foreach (var t in TemaDaEmpresa.Prontos)
        {
            var r = TemaDaEmpresa.Derivar(new CoresDaEmpresa(t.Principal, t.Menu, ""), escuro);
            foreach (var chave in new[] { "CorPrimaria", "CorPrimariaHover", "CorSelecao", "CorSelecaoSuave", "CorSobrePrimaria", "CorMenu", "CorMenuTexto", "CorMenuBorda", "CorMenuPilar" })
                Assert.True(r.ContainsKey(chave), $"{t.Id}: falta {chave}");
            Assert.All(r.Values, v => Assert.NotNull(TemaDaEmpresa.Normalizar(v)));
            Assert.True(TemaDaEmpresa.Contraste(r["CorPrimaria"], r["CorSobrePrimaria"]) >= 3.0, $"{t.Id}: texto do botão ilegível");
            Assert.Equal(t.Menu, r["CorMenu"]); // o menu é o mesmo no claro e no escuro
            Assert.True(TemaDaEmpresa.Contraste(r["CorMenu"], r["CorMenuTexto"]) >= 4.5, $"{t.Id}: texto do menu ilegível");
        }
    }

    [Fact]
    public void Fundo_so_muda_no_claro()
    {
        var c = new CoresDaEmpresa("#DB2777", "#0B1F3F", "#FBEFF4");
        Assert.Equal("#FBEFF4", TemaDaEmpresa.Derivar(c, false)["CorFundo"]);
        Assert.False(TemaDaEmpresa.Derivar(c, true).ContainsKey("CorFundo"));
    }

    [Fact]
    public void No_escuro_a_cor_principal_sobe_para_ler_bem()
    {
        var c = new CoresDaEmpresa("#A21D3C", "#2A0F18", "");
        var claro = TemaDaEmpresa.Derivar(c, false)["CorPrimaria"];
        var escuro = TemaDaEmpresa.Derivar(c, true)["CorPrimaria"];
        Assert.Equal("#A21D3C", claro);
        Assert.True(TemaDaEmpresa.Contraste(escuro, "#161C25") > TemaDaEmpresa.Contraste(claro, "#161C25"));
    }

    [Fact]
    public void Avisos_pegam_cor_fraca_menu_claro_e_cores_parecidas()
    {
        Assert.True(TemaDaEmpresa.Conferir(new CoresDaEmpresa("#DB2777", "#0B1F3F", "")).Single().Ok);
        Assert.Contains(TemaDaEmpresa.Conferir(new CoresDaEmpresa("#2563EB", "#F1F5F9", "")), a => !a.Ok && a.Texto.Contains("menu lateral está claro"));
        Assert.Contains(TemaDaEmpresa.Conferir(new CoresDaEmpresa("#F8F8F8", "#0D1526", "")), a => !a.Ok && a.Texto.Contains("quase branca"));
        Assert.Contains(TemaDaEmpresa.Conferir(new CoresDaEmpresa("#1B2A4A", "#1C2B4B", "")), a => !a.Ok && a.Texto.Contains("parecida"));
    }

    [Fact]
    public void Codigo_do_tema_vai_e_volta_e_recusa_lixo()
    {
        var c = new CoresDaEmpresa("#DB2777", "#0B1F3F", "#FBEFF4");
        Assert.True(TemaDaEmpresa.TentarLerCodigo(TemaDaEmpresa.Codigo(c), out var volta));
        Assert.Equal(c, volta);
        Assert.True(TemaDaEmpresa.TentarLerCodigo("nexus-tema:#db2777:#0b1f3f:-", out var semFundo));
        Assert.Equal("", semFundo.Fundo);
        foreach (var ruim in new[] { "", "oi", "NEXUS-TEMA:#DB2777", "NEXUS-TEMA:rosa:azul:-", "OUTRA:#DB2777:#0B1F3F:-" })
            Assert.False(TemaDaEmpresa.TentarLerCodigo(ruim, out _), ruim);
    }

    [Theory]
    [InlineData("#DB2777")] [InlineData("#0B1F3F")] [InlineData("#FFFFFF")] [InlineData("#000000")] [InlineData("#808080")]
    public void Hsv_vai_e_volta_na_mesma_cor(string hex)
    {
        var (h, s, v) = TemaDaEmpresa.ParaHsv(hex);
        Assert.Equal(hex, TemaDaEmpresa.DeHsv(h, s, v));
    }

    [Fact]
    public void Preferencias_guardam_as_cores_e_o_que_nao_e_cor_vira_padrao()
    {
        var p = new Preferencias { CorPrincipal = "db2777", CorMenu = "lixo", CorFundoTela = "" };
        Assert.Equal(new CoresDaEmpresa("#DB2777", "", ""), p.Cores);
        Assert.True(new Preferencias().Cores.EhPadrao);
    }
}
