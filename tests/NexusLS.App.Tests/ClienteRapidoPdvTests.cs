using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>Cadastro rápido de cliente no painel do PDV de balcão: nome (+ telefone) e já fica como cliente da venda.</summary>
[Collection("Sessao")]
public sealed class ClienteRapidoPdvTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "nexusls-cr-" + Guid.NewGuid().ToString("N"));
    private readonly PdvViewModel _vm;
    private readonly ClienteService _clientes;

    public ClienteRapidoPdvTests()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        var config = new ConfiguracaoService(_banco.Fabrica);
        _clientes = new ClienteService(_banco.Fabrica);
        _vm = new PdvViewModel(produtos, new VendaService(_banco.Fabrica),
            new RascunhoService(new RascunhoStore(Path.Combine(_pasta, "r.json")), _banco.Fabrica),
            _clientes, new CupomService(_banco.Fabrica, config, new ImpressoraDeMentira()), TimeSpan.Zero);
    }

    public void Dispose()
    {
        _banco.Dispose();
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, true);
    }

    [Fact]
    public async Task Cadastra_com_nome_e_telefone_e_ja_escolhe_para_a_venda()
    {
        _vm.EscolherClienteCommand.Execute(null);
        _vm.AbrirCadastroRapidoCommand.Execute(null);
        Assert.True(_vm.CadastroRapidoAberto);
        _vm.RapidoNome = "Joana";
        _vm.RapidoTelefone = "11 99999-0000";

        await _vm.CadastrarClienteRapidoCommand.ExecuteAsync(null);

        Assert.False(_vm.CadastroRapidoAberto);
        Assert.Equal("Joana", _vm.ClienteDaVenda?.Nome);
        Assert.Single(await _clientes.BuscarAsync("Joana"));
    }

    [Fact]
    public async Task Sem_nome_nao_cadastra()
    {
        _vm.AbrirCadastroRapidoCommand.Execute(null);
        _vm.RapidoNome = "  ";
        await _vm.CadastrarClienteRapidoCommand.ExecuteAsync(null);
        Assert.Null(_vm.ClienteDaVenda);
        Assert.True(_vm.CadastroRapidoAberto);
    }

    [Fact]
    public void Nome_digitado_na_busca_ja_vem_no_formulario()
    {
        _vm.EscolherClienteCommand.Execute(null);
        _vm.BuscaClientePainel = "Ana Souza";
        _vm.AbrirCadastroRapidoCommand.Execute(null);
        Assert.Equal("Ana Souza", _vm.RapidoNome);
    }
}
