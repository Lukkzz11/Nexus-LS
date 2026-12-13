using NexusLS.App.ViewModels;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>A ficha grande do cliente (anotações, compras, números) e o cadastro rápido da Venda Cliente.</summary>
[Collection("OperadorAtual")]
public sealed class FichaGrandeClienteTests : IDisposable
{
    private static readonly DateTime Agora = new(2026, 12, 13, 10, 0, 0);
    private readonly BancoDeTeste _banco = new();
    private readonly ClienteService _clientes;

    public FichaGrandeClienteTests()
    {
        OperadorAtual.Nome = "Lucas";
        _clientes = new ClienteService(_banco.Fabrica, () => Agora);
    }

    public void Dispose() { OperadorAtual.Nome = null; _banco.Dispose(); }

    private static async Task Ate(Func<bool> c, string quando)
    {
        for (var i = 0; i < 300 && !c(); i++) await Task.Delay(10);
        Assert.True(c(), "Tempo esgotado esperando: " + quando);
    }

    [Fact]
    public async Task Anotacao_guarda_texto_quem_anotou_e_vem_da_mais_nova_para_a_mais_antiga()
    {
        var c = await _clientes.CadastrarAsync(new DadosCliente("Maria"));
        await _clientes.AnotarAsync(c.Id, "  Pegou as peças  ");
        await _clientes.AnotarAsync(c.Id, "Ficou de buscar sexta", vendaId: 7);

        var notas = await _clientes.AnotacoesAsync(c.Id);
        Assert.Equal(2, notas.Count);
        Assert.Equal("Ficou de buscar sexta", notas[0].Texto);
        Assert.Equal(7, notas[0].VendaId);
        Assert.Equal("Pegou as peças", notas[1].Texto);
        Assert.Equal("Lucas", notas[1].Operador);
    }

    [Fact]
    public async Task Anotacao_vazia_ou_muito_longa_e_recusada()
    {
        var c = await _clientes.CadastrarAsync(new DadosCliente("Maria"));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => _clientes.AnotarAsync(c.Id, "   "));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => _clientes.AnotarAsync(c.Id, new string('a', 501)));
    }

    [Fact]
    public async Task Ficha_grande_abre_para_o_cliente_e_anota_pelo_botao()
    {
        var c = await _clientes.CadastrarAsync(new DadosCliente("João Lima", Telefone: "(21) 99120-4411"));
        var vm = new ClientesViewModel(_clientes, hoje: () => Agora);
        await Ate(() => vm.Linhas.Count == 1, "lista");

        vm.AbrirFichaGrandeCommand.Execute(null);
        Assert.False(vm.FichaGrandeAberta);   // sem cliente aberto não abre

        vm.LinhaSelecionada = vm.Linhas[0];
        await Ate(() => vm.EstaEditando && vm.FichaContato.Contains("99120"), "ficha carregada");
        vm.AbrirFichaGrandeCommand.Execute(null);
        Assert.True(vm.FichaGrandeAberta);
        Assert.Equal(3, vm.AbaGrande);
        Assert.True(vm.SemAnotacoes);

        vm.UsarAtalhoAnotacaoCommand.Execute("Pegou as peças");
        Assert.Equal("Pegou as peças", vm.NovaAnotacao);
        await vm.AnotarCommand.ExecuteAsync(null);
        Assert.Single(vm.Anotacoes);
        Assert.Equal("", vm.NovaAnotacao);
        Assert.Contains("Lucas", vm.Anotacoes[0].Meta);
        Assert.Equal(1, vm.FichaAnotacoesQtd);

        vm.FecharFichaGrandeCommand.Execute(null);
        Assert.False(vm.FichaGrandeAberta);
    }

    [Fact]
    public async Task Cadastro_rapido_so_com_nome_e_telefone_ja_escolhe_o_cliente()
    {
        Cliente? escolhido = null;
        var vm = new VendaClienteViewModel(_clientes, c => { escolhido = c; return Task.CompletedTask; });
        vm.AbrirRapidoCommand.Execute(null);
        Assert.True(vm.RapidoAberto);
        vm.RapidoNome = "Carla Mendes";
        vm.RapidoTelefone = "(11) 97766-5544";
        await vm.CadastrarRapidoCommand.ExecuteAsync(null);

        Assert.False(vm.RapidoAberto);
        Assert.NotNull(escolhido);
        Assert.Equal("Carla Mendes", escolhido!.Nome);
        Assert.Equal("(11) 97766-5544", escolhido.Telefone);
        Assert.Single(await _clientes.BuscarAsync("Carla"));
    }

    [Fact]
    public async Task Cadastro_rapido_sem_nome_nao_cadastra()
    {
        Cliente? escolhido = null;
        var vm = new VendaClienteViewModel(_clientes, c => { escolhido = c; return Task.CompletedTask; });
        vm.AbrirRapidoCommand.Execute(null);
        vm.RapidoNome = "";
        await vm.CadastrarRapidoCommand.ExecuteAsync(null);
        Assert.Null(escolhido);
        Assert.True(vm.RapidoAberto);
    }
}
