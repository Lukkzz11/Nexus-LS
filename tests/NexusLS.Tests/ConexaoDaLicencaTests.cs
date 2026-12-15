using NexusLS.Core.Licenciamento;

namespace NexusLS.Tests;

/// <summary>8.24: o Firebase da loja guardado cifrado dentro da licença.</summary>
public sealed class ConexaoDaLicencaTests
{
    private static readonly ConexaoDaLoja Dados = new("loja-teste-1a2b3", "AIzaFAKE", "licenca@loja.com", "senha-de-teste", "loja-teste-1a2b3.firebasestorage.app");

    [Fact]
    public void Cifra_e_decifra_com_a_chave_da_licenca()
    {
        var texto = ConexaoDaLicenca.Cifrar("NEXUS-AAAA-BBBB-CCCC", Dados);
        Assert.StartsWith("v1.", texto);
        Assert.DoesNotContain("senha-de-teste", texto);
        Assert.Equal(Dados, ConexaoDaLicenca.Decifrar("nexus-aaaa-bbbb-cccc", texto)); // maiúscula/minúscula não importa
    }

    [Fact]
    public void Outra_chave_ou_texto_estragado_nao_abre()
    {
        var texto = ConexaoDaLicenca.Cifrar("NEXUS-AAAA-BBBB-CCCC", Dados);
        Assert.Null(ConexaoDaLicenca.Decifrar("NEXUS-ZZZZ-BBBB-CCCC", texto));
        Assert.Null(ConexaoDaLicenca.Decifrar("NEXUS-AAAA-BBBB-CCCC", texto[..^4] + "AAAA"));
        Assert.Null(ConexaoDaLicenca.Decifrar("NEXUS-AAAA-BBBB-CCCC", "lixo"));
        Assert.Null(ConexaoDaLicenca.Decifrar("NEXUS-AAAA-BBBB-CCCC", null));
    }

    [Fact]
    public void Cada_cifragem_sai_diferente()
    {
        Assert.NotEqual(ConexaoDaLicenca.Cifrar("K", Dados), ConexaoDaLicenca.Cifrar("K", Dados));
    }

    [Fact]
    public void Abre_o_que_o_License_Manager_web_cifrou()
    {
        // gerado pelo mesmo código do License Manager (WebCrypto) com a chave NEXUS-TEST-0000-1111
        const string doLicenseManager = "v1.Tik2OIAjWWoOSxUR58gLIu5Vsz+HA1unpT+cUsqBQayp5JFVydSHuA6V01VobGT54QmdhgGdWw5WvGLYOHPHft7HvA78nOLSVg06ycAkAUhjlsilkY1sKTFH7o08utubs41mJVheFiQq2iebYNZ/9D1RC0/Uh9vZA5+4tadoqq5vB0JA3HuimGhHkDJS1RA=";
        var c = ConexaoDaLicenca.Decifrar("NEXUS-TEST-0000-1111", doLicenseManager);
        Assert.Equal(new ConexaoDaLoja("loja-js-1a2b3", "AIzaJS", "js@loja.com", "s3nh@", null), c);
    }
}
