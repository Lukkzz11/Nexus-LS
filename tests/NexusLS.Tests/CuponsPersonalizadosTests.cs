using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>Os ajustes que a loja faz nos documentos impressos (título, mensagens, linhas e aviso de troca).</summary>
public class CuponsPersonalizadosTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();

    public void Dispose() => _banco.Dispose();

    private static ConfiguracaoLoja Loja(Action<PersonalizacaoCupons>? ajusta = null)
    {
        var p = new PersonalizacaoCupons();
        ajusta?.Invoke(p);
        return new ConfiguracaoLoja { NomeLoja = "Loja", LarguraCupom = 42, CuponsPersonalizadosJson = p.Gravar() };
    }

    [Fact]
    public void Sem_ajustes_os_documentos_saem_como_sempre()
    {
        var loja = Loja();
        Assert.Equal("", loja.CuponsPersonalizadosJson);
        Assert.Contains("COMPROVANTE DE TROCA", MontadorCupom.MontarComprovanteTroca(MontadorCupom.TrocaDeExemplo(), null, null, loja));
        Assert.Contains("PARA TROCAR, APRESENTE ESTE", MontadorCupom.MontarPresente(MontadorCupom.VendaDeExemplo(), loja));
        Assert.Equal(MontadorCupom.AvisoDeTroca, MontadorCupom.AvisoSobBarras(loja, "TROCA9"));
        Assert.Null(MontadorCupom.AvisoSobBarras(loja, "DEF9"));
    }

    [Fact]
    public void Titulo_mensagens_e_linhas_de_cada_documento_valem()
    {
        var loja = Loja(p =>
        {
            p.Documentos[PersonalizacaoCupons.Troca] = new PersonalizacaoDocumento { Titulo = "TROCA REGISTRADA", Topo = "Guarde este papel", Rodape = "Obrigado!", LinhasFinais = 4 };
            p.Documentos[PersonalizacaoCupons.Vale] = new PersonalizacaoDocumento { Rodape = "Vale só nesta loja." };
            p.Documentos[PersonalizacaoCupons.Presente] = new PersonalizacaoDocumento { Rodape = "Trocas de segunda a sábado." };
        });

        var troca = MontadorCupom.MontarComprovanteTroca(MontadorCupom.TrocaDeExemplo(), null, null, loja);
        Assert.Contains("TROCA REGISTRADA", troca);
        Assert.DoesNotContain("COMPROVANTE DE TROCA", troca);
        Assert.Contains("Guarde este papel", troca);
        Assert.Contains("Obrigado!", troca);
        Assert.EndsWith("\n\n\n\n", troca);

        var (vale, itens) = MontadorCupom.ValeDeExemplo();
        var valeTexto = MontadorCupom.MontarValeTroca(vale, itens, loja);
        Assert.Contains("Vale só nesta loja.", valeTexto);
        Assert.DoesNotContain("Não é trocado por dinheiro", valeTexto);

        var presente = MontadorCupom.MontarPresente(MontadorCupom.VendaDeExemplo(), loja);
        Assert.Contains("Trocas de segunda a sábado.", presente);
        Assert.DoesNotContain("APRESENTE ESTE", presente);
    }

    [Fact]
    public void Aviso_de_troca_pode_mudar_ou_ser_desligado()
    {
        Assert.Equal("Sem prazo!", MontadorCupom.AvisoSobBarras(Loja(p => p.AvisoTroca = "  Sem prazo! "), "TROCA1"));
        Assert.Null(MontadorCupom.AvisoSobBarras(Loja(p => p.AvisoTrocaLigado = false), "TROCA1"));
    }

    [Fact]
    public void Json_estragado_volta_ao_padrao()
    {
        var loja = new ConfiguracaoLoja { NomeLoja = "Loja", CuponsPersonalizadosJson = "{isto não é json" };
        Assert.Contains("COMPROVANTE DE TROCA", MontadorCupom.MontarComprovanteTroca(MontadorCupom.TrocaDeExemplo(), null, null, loja));
    }

    [Fact]
    public async Task Salvar_guarda_e_nulo_nao_apaga()
    {
        var config = new ConfiguracaoService(_banco.Fabrica);
        var json = Loja(p => p.Documentos[PersonalizacaoCupons.Defeito] = new PersonalizacaoDocumento { Rodape = "Mandar ao conserto" }).CuponsPersonalizadosJson;

        await config.SalvarAsync(new DadosLoja("Loja", CuponsPersonalizadosJson: json));
        Assert.Equal(json, (await config.ObterAsync()).CuponsPersonalizadosJson);

        await config.SalvarAsync(new DadosLoja("Loja Nova")); // sem mexer nos cupons
        Assert.Equal(json, (await config.ObterAsync()).CuponsPersonalizadosJson);

        await config.SalvarAsync(new DadosLoja("Loja Nova", CuponsPersonalizadosJson: "")); // voltar ao padrão
        Assert.Null((await config.ObterAsync()).CuponsPersonalizadosJson);
    }
}
