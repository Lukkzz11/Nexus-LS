using NexusLS.Core.Importacao.Erp;

namespace NexusLS.Tests;

public class LigarEnvioAoConectarTests
{
    private static ConfiguracaoErp Conectado() => new() { ProjectId = "loja-teste", ApiKey = "k", EmpresaId = "loja" };

    [Fact]
    public void Conectar_liga_o_envio_e_inclui_as_vendas_do_dia_16()
    {
        var c = Conectado();
        Assert.True(c.LigarEnvioAoConectar());
        Assert.True(c.GravacaoAtivada);
        Assert.True(c.Recebe);
        Assert.True(c.DeveEnviar(new DateTime(2026, 12, 16, 9, 0, 0)));
        Assert.False(c.DeveEnviar(new DateTime(2026, 12, 15, 23, 0, 0)));
    }

    [Fact]
    public void Quem_desligou_de_proposito_continua_desligado()
    {
        var c = Conectado();
        c.EnvioDesligado = true;
        Assert.False(c.LigarEnvioAoConectar());
        Assert.False(c.GravacaoAtivada);
    }

    [Fact]
    public void Modo_teste_continua_nao_enviando()
    {
        var c = Conectado();
        c.ModoTeste = true;
        c.ModoTesteDesde = new DateTime(2026, 12, 16);
        c.LigarEnvioAoConectar();
        Assert.False(c.DeveEnviar(new DateTime(2026, 12, 16, 9, 0, 0)));
    }
}
