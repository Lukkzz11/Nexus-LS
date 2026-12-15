using NexusLS.Core.Sincronizacao.Operacional;
using Xunit;

namespace NexusLS.Tests;

public class PareamentoComLoginTests
{
    [Fact]
    public void QrComLoginTrazEmailESenhaEMantemOEnderecoDaNuvem()
    {
        var qr = DadosDePareamento.AcrescentarLogin(DadosDePareamento.Montar("proj-teste", "chave", "loja"), " dono@loja.com ", "s3nh\"a");

        var login = DadosDePareamento.LerLogin(qr);
        Assert.Equal(("dono@loja.com", "s3nh\"a"), login);
        Assert.Equal(new DadosDePareamento("proj-teste", "chave", "loja"), DadosDePareamento.Ler(qr));
    }

    [Fact]
    public void QrSemLoginNaoTrazLogin()
    {
        Assert.Null(DadosDePareamento.LerLogin(DadosDePareamento.Montar("proj-teste", "chave", "loja")));
        Assert.Null(DadosDePareamento.LerLogin("qualquer coisa"));
    }
}
