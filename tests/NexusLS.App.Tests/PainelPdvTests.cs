using System.IO;
using Microsoft.EntityFrameworkCore;
using NexusLS.App.ViewModels;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>
/// Painel da direita do PDV (web aprovada): o total com subtotal e desconto, o cartão Cliente e o cartão Desconto na venda.
/// O desconto do painel chega preenchido no F10 e o cliente vai na venda mesmo sem ser a prazo.
/// </summary>
[Collection("Sessao")]
public sealed class PainelPdvTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "nexusls-painel-" + Guid.NewGuid().ToString("N"));
    private readonly PdvViewModel _vm;
    private readonly ClienteService _clientes;

    public PainelPdvTests()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        var config = new ConfiguracaoService(_banco.Fabrica);
        _clientes = new ClienteService(_banco.Fabrica);
        _vm = new PdvViewModel(produtos, new VendaService(_banco.Fabrica),
            new RascunhoService(new RascunhoStore(Path.Combine(_pasta, "r.json")), _banco.Fabrica),
            _clientes, new CupomService(_banco.Fabrica, config, new ImpressoraDeMentira()), TimeSpan.Zero);
        produtos.CadastrarAsync(new DadosProduto("Boné", "555", 2000, 800, 1), 10).GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        _banco.Dispose();
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, true);
    }

    private async Task UmBoneAsync()
    {
        _vm.Busca = "555";
        _vm.ProcessarTecla(ComandoTecla.Enter);
        for (var i = 0; i < 300 && _vm.Etapa != EtapaPdv.Tamanho; i++) await Task.Delay(10);
        _vm.ProcessarTecla(ComandoTecla.Enter);   // tamanho
        _vm.ProcessarTecla(ComandoTecla.Enter);   // quantidade 1
    }

    [Fact]
    public async Task Total_mostra_subtotal_desconto_e_centavos_separados()
    {
        Assert.Equal("Nenhuma peça", _vm.PecasPainelTexto);
        Assert.Equal("Pode ficar vazio (sem desconto).", _vm.DescontoPainelNota);
        await UmBoneAsync();

        Assert.Equal("—", _vm.DescontoLinhaTexto);
        Assert.Equal(",00", _vm.TotalPainelCentavosTexto);
        Assert.Equal("1 peça(s) em 1 linha(s)", _vm.PecasPainelTexto);

        _vm.DescontoPainelTexto = "10";                       // % é o padrão
        Assert.Equal(1800, _vm.TotalPainelCentavos);
        Assert.StartsWith("− R$", _vm.DescontoLinhaTexto.Replace(' ', ' '));
        Assert.StartsWith("R$", _vm.TotalPainelInteiro);

        _vm.DescontoPainelReaisCommand.Execute(null);         // agora 10 reais
        Assert.Equal(1000, _vm.TotalPainelCentavos);
        Assert.Contains("(50%)", _vm.DescontoPainelNota);

        _vm.DescontoPainelTexto = "99";                       // mais que o subtotal
        Assert.True(_vm.DescontoPainelInvalido);
        Assert.Equal(2000, _vm.TotalPainelCentavos);
    }

    [Fact]
    public async Task Cliente_e_desconto_do_painel_vao_na_venda_e_somem_depois()
    {
        var maria = await _clientes.CadastrarAsync(new DadosCliente("Maria Souza", Telefone: "(11) 99999-0000"));
        await UmBoneAsync();

        _vm.EscolherClienteCommand.Execute(null);
        Assert.True(_vm.EscolhendoCliente);
        _vm.BuscaClientePainel = "maria";
        for (var i = 0; i < 300 && _vm.ClientesPainel.Count == 0; i++) await Task.Delay(10);
        _vm.UsarClienteCommand.Execute(null);                 // Enter: o primeiro da lista
        Assert.Equal(maria.Id, _vm.ClienteDaVenda!.Id);
        Assert.Equal("MS", _vm.ClienteDaVendaIniciais);
        Assert.False(_vm.EscolhendoCliente);

        _vm.DescontoPainelTexto = "10";
        _vm.ProcessarTecla(ComandoTecla.Enter);               // busca vazia: abre o desconto
        Assert.Equal(EtapaPdv.Desconto, _vm.Etapa);
        Assert.Equal("10", _vm.DescontoTexto);                // veio do painel, em %
        _vm.ProcessarTecla(ComandoTecla.Enter);
        Assert.Equal(EtapaPdv.Pagamento, _vm.Etapa);
        Assert.Equal("R$ 18,00", _vm.TotalFinalTexto.Replace(' ', ' '));

        _vm.ValorRecebidoTexto = "20";                        // dinheiro, não é a prazo
        _vm.ProcessarTecla(ComandoTecla.Enter);
        for (var i = 0; i < 300 && _vm.Etapa != EtapaPdv.Sucesso; i++) await Task.Delay(10);
        Assert.Equal(EtapaPdv.Sucesso, _vm.Etapa);

        await using var db = _banco.Fabrica.CreateDbContext();
        var venda = await db.Vendas.SingleAsync();
        Assert.Equal(maria.Id, venda.ClienteId);
        Assert.Equal(1800, venda.TotalCentavos);

        Assert.Null(_vm.ClienteDaVenda);                      // a próxima venda começa como consumidor final
        Assert.Equal("", _vm.DescontoPainelTexto);
    }
}
