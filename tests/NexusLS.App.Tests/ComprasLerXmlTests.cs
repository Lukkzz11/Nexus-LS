using System.IO;
using NexusLS.App.Aparencia;
using NexusLS.App.ViewModels;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>O botão "Ler XML da nota" da tela de Compras preenche fornecedor, nota, produtos e parcelas, sem gravar nada.</summary>
public sealed class ComprasLerXmlTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly string _arquivo = Path.Combine(Path.GetTempPath(), "nota-" + Guid.NewGuid().ToString("N") + ".xml");

    public void Dispose()
    {
        _banco.Dispose();
        if (File.Exists(_arquivo)) File.Delete(_arquivo);
    }

    private const string Xml = """
        <nfeProc xmlns="http://www.portalfiscal.inf.br/nfe"><NFe><infNFe Id="NFe1" versao="4.00">
          <ide><nNF>987</nNF></ide>
          <emit><CNPJ>12345678000190</CNPJ><xNome>Malharia Sol</xNome></emit>
          <det nItem="1"><prod><cProd>A1</cProd><cEAN>7891234567895</cEAN><xProd>Camiseta</xProd><uCom>UN</uCom><qCom>6.0000</qCom><vUnCom>20.0000</vUnCom><vProd>120.00</vProd></prod></det>
          <det nItem="2"><prod><cProd>Z9</cProd><cEAN>SEM GTIN</cEAN><xProd>Peça desconhecida</xProd><uCom>UN</uCom><qCom>1.0000</qCom><vUnCom>5.0000</vUnCom><vProd>5.00</vProd></prod></det>
          <total><ICMSTot><vNF>125.00</vNF></ICMSTot></total>
          <cobr><dup><nDup>1</nDup><dVenc>2027-01-15</dVenc><vDup>62.50</vDup></dup><dup><nDup>2</nDup><dVenc>2027-02-15</dVenc><vDup>62.50</vDup></dup></cobr>
        </infNFe></NFe></nfeProc>
        """;

    private static async Task AteAsync(Func<bool> condicao)
    {
        for (var i = 0; i < 300 && !condicao(); i++) await Task.Delay(10);
    }

    [Fact]
    public async Task Preenche_a_compra_com_o_que_o_nexus_conhece_e_avisa_do_resto()
    {
        File.WriteAllText(_arquivo, Xml);
        var produtos = new ProdutoService(_banco.Fabrica);
        var fornecedores = new FornecedorService(_banco.Fabrica);
        var compras = new CompraService(_banco.Fabrica);
        var sol = await fornecedores.CadastrarAsync(new DadosFornecedor("Sol", "12.345.678/0001-90"));
        await produtos.CadastrarAsync(new DadosProduto("Camiseta Preta", "7891234567895", 5000, 1000, 1), 0);

        ComprasViewModel? vm = null;
        Capturador.Rodar(() => vm = new ComprasViewModel(compras, produtos, fornecedores, () => new DateTime(2026, 12, 13)));
        await vm!.Carregamento;
        vm.EscolherXmlDaNota = () => _arquivo;

        await vm.LerXmlDaNotaCommand.ExecuteAsync(null);

        var item = Assert.Single(vm.Itens);
        Assert.Equal("6", item.QuantidadeTexto);
        Assert.Equal(12000, item.TotalCentavos);
        Assert.Equal(sol.Id, vm.Fornecedor?.Id);
        Assert.Equal("987", vm.NumeroNota);
        Assert.Equal("2", vm.ParcelasTexto);
        Assert.Equal(new DateTime(2027, 1, 15), vm.PrimeiroVencimento);
        Assert.Contains("Peça desconhecida", vm.Mensagem);
        Assert.Empty(await compras.ListarAsync(new DateTime(2020, 1, 1), new DateTime(2030, 1, 1))); // nada foi gravado
    }

    [Fact]
    public async Task Arquivo_que_nao_e_nota_mostra_erro_e_nao_mexe_na_compra()
    {
        File.WriteAllText(_arquivo, "isto não é xml");
        var produtos = new ProdutoService(_banco.Fabrica);
        var fornecedores = new FornecedorService(_banco.Fabrica);
        ComprasViewModel? vm = null;
        Capturador.Rodar(() => vm = new ComprasViewModel(new CompraService(_banco.Fabrica), produtos, fornecedores));
        await vm!.Carregamento;
        vm.EscolherXmlDaNota = () => _arquivo;

        await vm.LerXmlDaNotaCommand.ExecuteAsync(null);

        Assert.Empty(vm.Itens);
        Assert.True(vm.MensagemEhErro);
    }
}
