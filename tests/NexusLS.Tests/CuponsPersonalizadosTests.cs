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

    [Fact]
    public void Nome_rotulos_separador_e_extras_do_cupom_de_venda()
    {
        var loja = Loja(p => p.Layout = new LayoutCupom
        {
            NomeTexto = "Minha Marca", Separador = "=", TituloTexto = "Comprovante da loja", Instagram = "@minhamarca", Horario = "9h às 18h",
            LinhasLivres = "Trocas em 30 dias", Rotulos = { ["subtotal"] = "Soma:", ["total"] = "PAGUE:" }
        });
        var texto = MontadorCupom.Montar(MontadorCupom.VendaDeExemplo(), loja);
        Assert.Contains("MINHA MARCA", texto);
        Assert.DoesNotContain("LOJA", texto.Split((char)10)[0]);
        Assert.Contains("COMPROVANTE DA LOJA", texto);
        Assert.Contains("Instagram: @minhamarca", texto);
        Assert.Contains("Horário: 9h às 18h", texto);
        Assert.Contains("Trocas em 30 dias", texto);
        Assert.Contains("Soma:", texto);
        Assert.Contains("PAGUE:", texto);
        Assert.DoesNotContain("TOTAL A PAGAR", texto);
        Assert.Contains(new string('=', 42), texto);
        Assert.DoesNotContain(new string('-', 42), texto);
    }

    [Fact]
    public void Nome_pode_ser_escondido_e_o_tamanho_vai_para_a_impressao()
    {
        var oculto = Loja(p => p.Layout = new LayoutCupom { NomeMostrar = false });
        var texto = MontadorCupom.Montar(MontadorCupom.VendaDeExemplo(), oculto);
        Assert.DoesNotContain("LOJA", texto);
        // Sem o nome, a primeira linha (o título) não pode virar o "nome grande".
        Assert.DoesNotContain(MontadorCupom.Estilizar(texto, oculto), l => l.Any(s => s.Grande));

        var extra = Loja(p => p.Layout = new LayoutCupom { NomeTamanho = 2 });
        var grande = MontadorCupom.Estilizar(MontadorCupom.Montar(MontadorCupom.VendaDeExemplo(), extra), extra).First().First(s => s.Grande);
        Assert.Equal(1.8, grande.Escala);
        var normal = Loja(p => p.Layout = new LayoutCupom { NomeTamanho = 0 });
        Assert.DoesNotContain(MontadorCupom.Estilizar(MontadorCupom.Montar(MontadorCupom.VendaDeExemplo(), normal), normal), l => l.Any(s => s.Grande));
    }

    [Fact]
    public void Rotulo_trocado_continua_em_negrito()
    {
        var loja = Loja(p => p.Layout = new LayoutCupom { Rotulos = { ["subtotal"] = "Soma:", ["total"] = "PAGUE:" } });
        var linhas = MontadorCupom.Estilizar(MontadorCupom.Montar(MontadorCupom.VendaDeExemplo(), loja), loja);
        Assert.Contains(linhas, l => l.Any(s => s.Negrito && s.Texto.StartsWith("Soma:")));
        Assert.Contains(linhas, l => l.Any(s => s.Negrito && s.Texto.StartsWith("PAGUE:")));

        var semNegrito = Loja(p => p.Layout = new LayoutCupom { RotulosNegrito = false });
        var l2 = MontadorCupom.Estilizar(MontadorCupom.Montar(MontadorCupom.VendaDeExemplo(), semNegrito), semNegrito);
        Assert.DoesNotContain(l2, l => l.Any(s => s.Negrito && s.Texto.StartsWith("Subtotal:")));
    }

    [Fact]
    public void Codigo_de_barras_legenda_altura_e_liga_desliga()
    {
        Assert.True(MontadorCupom.CodigoDoCupomLigado(Loja()));
        Assert.Equal("TROCA9", MontadorCupom.LegendaDoCodigo(Loja(), "TROCA9"));
        Assert.Equal(44, MontadorCupom.AlturaDoCodigo(Loja()));

        var loja = Loja(p => p.Layout = new LayoutCupom { CodigoMostrar = false, CodigoLegenda = "Troca nº {codigo}", CodigoAltura = 500 });
        Assert.False(MontadorCupom.CodigoDoCupomLigado(loja));
        Assert.Equal("Troca nº TROCA9", MontadorCupom.LegendaDoCodigo(loja, "TROCA9"));
        Assert.Equal(LayoutCupom.CodigoAlturaMax, MontadorCupom.AlturaDoCodigo(loja));
    }

    [Fact]
    public void Presente_pode_esconder_endereco_e_telefone()
    {
        var comContato = new ConfiguracaoLoja { NomeLoja = "Loja", Endereco = "Rua A", Telefone = "(11) 3333-4444", LarguraCupom = 42 };
        Assert.Contains("(11) 3333-4444", MontadorCupom.MontarPresente(MontadorCupom.VendaDeExemplo(), comContato));

        var p = new PersonalizacaoCupons();
        p.Documentos[PersonalizacaoCupons.Presente] = new PersonalizacaoDocumento { SemContato = true };
        comContato.CuponsPersonalizadosJson = p.Gravar();
        var texto = MontadorCupom.MontarPresente(MontadorCupom.VendaDeExemplo(), comContato);
        Assert.DoesNotContain("(11) 3333-4444", texto);
        Assert.DoesNotContain("Rua A", texto);
    }

    [Fact]
    public void Cada_documento_mostra_so_o_que_a_loja_marcou()
    {
        var loja = new ConfiguracaoLoja
        {
            NomeLoja = "Loja X", RazaoSocial = "Loja X LTDA", Documento = "12.345.678/0001-90", Email = "a@b.com",
            Telefone = "(11) 3333-4444", LarguraCupom = 42, MensagemCupom = "VOLTE SEMPRE"
        };
        var (vale, itens) = MontadorCupom.ValeDeExemplo();
        var padrao = MontadorCupom.MontarValeTroca(vale, itens, loja);
        Assert.Contains("Loja X", padrao);
        Assert.DoesNotContain("LTDA", padrao);
        Assert.True(MontadorCupom.ComCodigo(loja, PersonalizacaoCupons.Vale));

        var p = new PersonalizacaoCupons();
        p.Documentos[PersonalizacaoCupons.Vale] = new PersonalizacaoDocumento
        {
            Mostrar = new() { ItensDoCupom.Razao, ItensDoCupom.Cnpj, ItensDoCupom.Email }
        };
        loja.CuponsPersonalizadosJson = p.Gravar();
        var texto = MontadorCupom.MontarValeTroca(vale, itens, loja);
        Assert.Contains("Loja X LTDA", texto);
        Assert.Contains("CNPJ/CPF: 12.345.678/0001-90", texto);
        Assert.Contains("a@b.com", texto);
        Assert.DoesNotContain("(11) 3333-4444", texto);
        Assert.DoesNotContain("Apresente este vale", texto);
        Assert.False(MontadorCupom.ComCodigo(loja, PersonalizacaoCupons.Vale));
        Assert.False(MontadorCupom.ComLogo(loja, PersonalizacaoCupons.Vale));
        // A razão social não vira o "nome grande" quando o nome está escondido.
        Assert.DoesNotContain(MontadorCupom.Estilizar(texto, loja), l => l.Any(s => s.Grande));
    }

    [Fact]
    public void Cupom_de_venda_pode_esconder_a_mensagem_do_fim()
    {
        var loja = new ConfiguracaoLoja { NomeLoja = "Loja", LarguraCupom = 42 };
        Assert.Contains(MontadorCupom.MensagemPadrao, MontadorCupom.Montar(MontadorCupom.VendaDeExemplo(), loja));
        loja.CuponsPersonalizadosJson = new PersonalizacaoCupons { Layout = new LayoutCupom { RodapeMostrar = false } }.Gravar();
        Assert.DoesNotContain(MontadorCupom.MensagemPadrao, MontadorCupom.Montar(MontadorCupom.VendaDeExemplo(), loja));
    }

    [Fact]
    public void Layout_no_padrao_nao_gera_json_e_o_resto_volta_igual()
    {
        Assert.Equal("", new PersonalizacaoCupons { Layout = new LayoutCupom() }.Gravar());
        var json = new PersonalizacaoCupons { Layout = new LayoutCupom { NomeTexto = "X", Rotulos = { ["troco"] = "VOLTA:" } } }.Gravar();
        var volta = PersonalizacaoCupons.Ler(json).Lay;
        Assert.Equal("X", volta.NomeTexto);
        Assert.Equal("VOLTA:", volta.Rotulo("troco", "TROCO:"));
        Assert.Equal("TROCO:", volta.Rotulo("itens", "TROCO:"));
    }

    [Fact]
    public void Textos_fixos_de_cada_documento_podem_ser_trocados()
    {
        var loja = Loja(p =>
        {
            p.Documentos[PersonalizacaoCupons.Troca] = new PersonalizacaoDocumento
            {
                Rotulos = { ["devolvido"] = "VOLTOU:", ["assinatura"] = "Assinatura", ["total"] = "Soma devolvida:", ["motivo"] = "Por quê:" }
            };
            p.Documentos[PersonalizacaoCupons.Vale] = new PersonalizacaoDocumento { Rotulos = { ["valor"] = "Crédito:", ["origem"] = "Veio da venda" } };
            p.Documentos[PersonalizacaoCupons.Defeito] = new PersonalizacaoDocumento { Rotulos = { ["naovender"] = "SEPARAR DO ESTOQUE", ["defeito"] = "PROBLEMA:" } };
            p.Documentos[PersonalizacaoCupons.Separacao] = new PersonalizacaoDocumento { Rotulos = { ["total"] = "Peças:", ["separado"] = "Conferido por:" } };
            p.Documentos[PersonalizacaoCupons.Presente] = new PersonalizacaoDocumento { Rotulos = { ["troca"] = "Código" } };
        });

        var troca = MontadorCupom.MontarComprovanteTroca(MontadorCupom.TrocaDeExemplo(), null, "Ana", loja);
        Assert.Contains("VOLTOU:", troca);
        Assert.DoesNotContain("DEVOLVIDO:", troca);
        Assert.Contains("Soma devolvida:", troca);
        Assert.Contains("Por quê:", troca);
        Assert.Contains("Assinatura", troca);
        Assert.Contains("Cliente: Ana", troca); // o que não foi trocado continua

        var (vale, itens) = MontadorCupom.ValeDeExemplo();
        var valeTexto = MontadorCupom.MontarValeTroca(vale, itens, loja);
        Assert.Contains("Crédito:", valeTexto);
        Assert.DoesNotContain("Valor:", valeTexto);

        var defeito = MontadorCupom.MontarDefeito(MontadorCupom.DefeitoDeExemplo(), loja);
        Assert.Contains("SEPARAR DO ESTOQUE", defeito);
        Assert.Contains("PROBLEMA:", defeito);

        var sep = MontadorCupom.MontarListaSeparacao(MontadorCupom.PedidoDeExemplo(), loja);
        Assert.Contains("Peças:", sep);
        Assert.Contains("Conferido por: ____", sep);

        Assert.Contains("Código ", MontadorCupom.MontarPresente(MontadorCupom.VendaDeExemplo(), loja));
    }

    [Fact]
    public void Todo_rotulo_tem_padrao_e_aparece_no_documento_de_exemplo()
    {
        // Sem ajustes cada texto padrão do catálogo tem de estar no documento (senão a tela mostraria um campo que não faz nada).
        var loja = Loja();
        var (vale, itens) = MontadorCupom.ValeDeExemplo();
        var textos = new Dictionary<string, string>
        {
            [PersonalizacaoCupons.Presente] = MontadorCupom.MontarPresente(MontadorCupom.VendaDeExemplo(), loja),
            [PersonalizacaoCupons.Troca] = MontadorCupom.MontarComprovanteTroca(MontadorCupom.TrocaDeExemplo(), "VALE1", "Ana", loja),
            [PersonalizacaoCupons.Vale] = MontadorCupom.MontarValeTroca(vale with { UsadoCentavos = 100 }, itens, loja),
            [PersonalizacaoCupons.Defeito] = MontadorCupom.MontarDefeito(MontadorCupom.DefeitoDeExemplo(), loja),
            [PersonalizacaoCupons.Separacao] = MontadorCupom.MontarListaSeparacao(MontadorCupom.PedidoDeExemplo(), loja)
        };
        foreach (var (doc, lista) in RotulosDosDocumentos.Por)
            foreach (var r in lista)
            {
                if (doc == PersonalizacaoCupons.Troca && r.Chave is "mesmo" or "levou") continue; // só na troca pelo mesmo modelo
                Assert.True(textos[doc].Contains(r.Padrao), $"{doc}/{r.Chave}: \"{r.Padrao}\" não aparece");
            }
    }
}
