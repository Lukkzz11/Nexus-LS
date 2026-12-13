using NexusLS.Core.Fiscal;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>Ler o XML da nota do fornecedor, validade do vale-troca, local do produto e pedido mínimo do fornecedor.</summary>
public sealed class LeituraXmlEValidadeTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    public void Dispose() => _banco.Dispose();

    private const string Xml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <nfeProc xmlns="http://www.portalfiscal.inf.br/nfe" versao="4.00">
          <NFe>
            <infNFe Id="NFe35261212345678000190550010000012341000012345" versao="4.00">
              <ide><serie>1</serie><nNF>1234</nNF><dhEmi>2026-12-10T10:30:00-03:00</dhEmi></ide>
              <emit><CNPJ>12345678000190</CNPJ><xNome>Malharia Sol Ltda</xNome><enderEmit><fone>8133334444</fone></enderEmit></emit>
              <det nItem="1"><prod><cProd>CAM-01</cProd><cEAN>7891234567895</cEAN><xProd>Camiseta Preta</xProd><NCM>61091000</NCM><uCom>UN</uCom><qCom>10.0000</qCom><vUnCom>25.5000000000</vUnCom><vProd>255.00</vProd></prod></det>
              <det nItem="2"><prod><cProd>BON-09</cProd><cEAN>SEM GTIN</cEAN><xProd>Boné Aba Reta</xProd><NCM>65050090</NCM><uCom>UN</uCom><qCom>4.0000</qCom><vUnCom>12.3350000000</vUnCom><vProd>49.34</vProd></prod></det>
              <total><ICMSTot><vNF>304.34</vNF></ICMSTot></total>
              <cobr><dup><nDup>001</nDup><dVenc>2027-01-10</dVenc><vDup>152.17</vDup></dup><dup><nDup>002</nDup><dVenc>2027-02-10</dVenc><vDup>152.17</vDup></dup></cobr>
            </infNFe>
          </NFe>
        </nfeProc>
        """;

    [Fact]
    public void Le_fornecedor_numero_itens_e_parcelas_da_nota()
    {
        var n = LeitorXmlNfe.Ler(Xml);

        Assert.Equal("1234", n.Numero);
        Assert.Equal("Malharia Sol Ltda", n.FornecedorNome);
        Assert.Equal("12345678000190", n.FornecedorDocumento);
        Assert.Equal(30434, n.TotalCentavos);
        Assert.Equal(2, n.Itens.Count);
        Assert.Equal(("CAM-01", "7891234567895", 10m, 2550L), (n.Itens[0].Codigo, n.Itens[0].CodigoBarras, n.Itens[0].Quantidade, n.Itens[0].CustoUnitarioCentavos));
        Assert.Null(n.Itens[1].CodigoBarras); // "SEM GTIN" não é código de barras
        Assert.Equal(1234L, n.Itens[1].CustoUnitarioCentavos); // 12,335 arredonda para 12,34
        Assert.Equal(new[] { new DateTime(2027, 1, 10), new DateTime(2027, 2, 10) }, n.Parcelas.Select(p => p.Vencimento));
        Assert.All(n.Parcelas, p => Assert.Equal(15217, p.ValorCentavos));
    }

    [Fact]
    public void Arquivo_que_nao_e_nota_da_erro_claro()
    {
        Assert.Throws<RegraDeNegocioException>(() => LeitorXmlNfe.Ler("isto não é xml"));
        Assert.Throws<RegraDeNegocioException>(() => LeitorXmlNfe.Ler("<a><b/></a>"));
    }

    [Fact]
    public async Task Casa_o_fornecedor_pelo_cnpj_e_os_produtos_pelo_codigo_de_barras_ou_referencia()
    {
        var fornecedores = new FornecedorService(_banco.Fabrica);
        var produtos = new ProdutoService(_banco.Fabrica);
        var f = await fornecedores.CadastrarAsync(new DadosFornecedor("Sol", "12.345.678/0001-90"));
        var camiseta = await produtos.CadastrarAsync(new DadosProduto("Camiseta preta", "7891234567895", 5000, 2550, 1), 0);
        var bone = await produtos.CadastrarAsync(new DadosProduto("Boné", null, 2000, 900, 1, Referencia: "bon-09"), 0);

        var conferida = await ConferenciaDeNotaDeCompra.ConferirAsync(_banco.Fabrica, LeitorXmlNfe.Ler(Xml));

        Assert.Equal(f.Id, conferida.FornecedorId);
        Assert.Equal(camiseta.Id, conferida.Itens[0].ProdutoId);
        Assert.Equal("código de barras", conferida.Itens[0].Como);
        Assert.Equal(bone.Id, conferida.Itens[1].ProdutoId);
        Assert.Equal("referência", conferida.Itens[1].Como);
    }

    [Fact]
    public async Task Produto_sem_cadastro_na_nota_fica_sem_casar()
    {
        var conferida = await ConferenciaDeNotaDeCompra.ConferirAsync(_banco.Fabrica, LeitorXmlNfe.Ler(Xml));

        Assert.Null(conferida.FornecedorId);
        Assert.All(conferida.Itens, i => Assert.Null(i.ProdutoId));
    }

    [Fact]
    public void Vale_vence_depois_do_ultimo_dia_e_zero_dias_nunca_vence()
    {
        var emitido = new DateTime(2026, 12, 1, 15, 0, 0);

        Assert.Equal(new DateTime(2026, 12, 31), TrocaService.VencimentoDoVale(emitido, 30));
        Assert.False(TrocaService.ValeVencido(emitido, 30, new DateTime(2026, 12, 31, 23, 59, 0)));
        Assert.True(TrocaService.ValeVencido(emitido, 30, new DateTime(2027, 1, 1, 0, 0, 1)));
        Assert.Null(TrocaService.VencimentoDoVale(emitido, 0));
        Assert.False(TrocaService.ValeVencido(emitido, 0, new DateTime(2030, 1, 1)));
    }

    [Fact]
    public async Task Local_do_produto_e_pedido_minimo_do_fornecedor_ficam_gravados()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        var p = await produtos.CadastrarAsync(new DadosProduto("Camiseta", "1", 5000, 2000, 1, Local: "  Prateleira B3 "), 0);
        var f = await new FornecedorService(_banco.Fabrica).CadastrarAsync(new DadosFornecedor("Sol", PedidoMinimoCentavos: 50000));

        await using var db = _banco.CriarContexto();
        Assert.Equal("Prateleira B3", db.Produtos.Single(x => x.Id == p.Id).Local);
        Assert.Equal(50000, db.Fornecedores.Single(x => x.Id == f.Id).PedidoMinimoCentavos);
        Assert.Null(ProdutoService.LimparLocal("   "));
        Assert.Equal(60, ProdutoService.LimparLocal(new string('x', 90))!.Length);
    }
}
