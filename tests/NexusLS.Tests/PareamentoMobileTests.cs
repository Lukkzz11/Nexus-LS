using NexusLS.Core.Sincronizacao.Operacional;

namespace NexusLS.Tests;

public class PareamentoMobileTests
{
    private static ConfiguracaoOperacional Config() => new() { ProjectId = "minha-loja-1a2b3", ApiKey = "AIzaChavePublica", LojaId = "loja-1" };

    [Fact]
    public void Ida_e_volta_mantem_os_tres_dados()
    {
        var lido = DadosDePareamento.Ler(DadosDePareamento.Montar(Config()));
        Assert.Equal(new DadosDePareamento("minha-loja-1a2b3", "AIzaChavePublica", "loja-1"), lido);
    }

    [Fact]
    public void Pareamento_com_o_erp_leva_projeto_chave_e_empresa()
    {
        var c = new NexusLS.Core.Importacao.Erp.ConfiguracaoErp { ProjectId = "meu-erp-1a2b3", ApiKey = "AIzaChaveDoErp", EmpresaId = "minha-empresa" };
        Assert.Equal(new DadosDePareamento("meu-erp-1a2b3", "AIzaChaveDoErp", "minha-empresa"), DadosDePareamento.Ler(DadosDePareamento.Montar(c)));
        Assert.Throws<InvalidOperationException>(() => DadosDePareamento.Montar(new NexusLS.Core.Importacao.Erp.ConfiguracaoErp()));
    }

    [Fact]
    public void O_codigo_nunca_leva_senha_nem_email()
    {
        var texto = DadosDePareamento.Montar(Config());
        Assert.DoesNotContain("senha", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("@", texto);
    }

    [Fact]
    public void Configuracao_incompleta_nao_gera_codigo()
    {
        Assert.Throws<InvalidOperationException>(() => DadosDePareamento.Montar(new ConfiguracaoOperacional { ProjectId = "minha-loja-1a2b3" }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("7891234567890")]
    [InlineData("nexus-mobile:1:nao-e-json")]
    [InlineData("nexus-mobile:1:{\"p\":\"x\"}")]
    public void Texto_que_nao_e_do_nexus_mobile_e_recusado(string? texto) => Assert.Null(DadosDePareamento.Ler(texto));
}
