using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>
/// Desenha a Venda Cliente (cartões de clientes) em PNG, no tema claro e no escuro. Só roda com NEXUSLS_PRINTS
/// apontando para uma pasta (e só usa o banco de teste). Também confere os textos dos cartões.
/// </summary>
public sealed class CapturaVendaCliente : IDisposable
{
    private readonly BancoDeTeste _banco = new();

    public void Dispose() => _banco.Dispose();

    private async Task<VendaClienteViewModel> TelaComClientesAsync()
    {
        var clientes = new ClienteService(_banco.Fabrica);
        var vendas = new VendaService(_banco.Fabrica);
        var bone = (await new ProdutoService(_banco.Fabrica).CadastrarAsync(new DadosProduto("Boné", null, 10000, 4000, 1), 500)).Id;

        var maria = await clientes.CadastrarAsync(new DadosCliente("Maria Souza", Telefone: "(11) 99999-0000", Cidade: "Santos", LimiteCreditoCentavos: 100000));
        await clientes.CadastrarAsync(new DadosCliente("Marcos Lima", Telefone: "(13) 98888-7777", Cidade: "Guarujá"));
        var juliana = await clientes.CadastrarAsync(new DadosCliente("Juliana Costa", Telefone: "(11) 97456-1200", Cidade: "Santos", LimiteCreditoCentavos: 300000));
        await clientes.CadastrarAsync(new DadosCliente("Surf Shop Itanhaém Moda Praia e Acessórios", Telefone: "(13) 3426-1100", Cidade: "Itanhaém", LimiteCreditoCentavos: 500000));

        await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(bone, 7) }, 0, FormaPagamento.APrazo, ClienteId: maria.Id));
        await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(bone, 24) }, 0, FormaPagamento.APrazo, ClienteId: juliana.Id));
        // A loja baixou o limite depois da compra: agora ela passou do limite.
        await clientes.EditarAsync(juliana.Id, new DadosCliente("Juliana Costa", Telefone: "(11) 97456-1200", Cidade: "Santos", LimiteCreditoCentavos: 80000));

        VendaClienteViewModel? vm = null;
        Capturador.Rodar(() => vm = new VendaClienteViewModel(clientes, _ => Task.CompletedTask));
        for (var i = 0; i < 400 && vm!.Clientes.Count < 4; i++) await Task.Delay(10);
        return vm!;
    }

    [Fact]
    public async Task Cartoes_mostram_divida_limite_e_ultima_compra()
    {
        var vm = await TelaComClientesAsync();

        var maria = vm.Clientes.Single(c => c.Cliente.Nome == "Maria Souza");
        Assert.Equal("MS", maria.Iniciais);
        Assert.Equal("(11) 99999-0000 · Santos", maria.Local);
        Assert.Equal("R$ 700,00", maria.DeveTexto);
        Assert.Equal("R$ 1.000", maria.LimiteTexto);
        Assert.Equal(DateTime.Today.ToString("dd/MM/yyyy"), maria.UltimaCompraTexto);
        Assert.Equal("Pode comprar a prazo até R$ 300,00", maria.TextoLimite);
        Assert.False(maria.PassouLimite);

        var juliana = vm.Clientes.Single(c => c.Cliente.Nome == "Juliana Costa");
        Assert.True(juliana.PassouLimite);
        Assert.Equal("Passou do limite em R$ 1.600,00", juliana.TextoLimite);
        Assert.Equal(1, juliana.UsoLimite);

        var marcos = vm.Clientes.Single(c => c.Cliente.Nome == "Marcos Lima");
        Assert.Equal("—", marcos.DeveTexto);
        Assert.Equal("Sem limite", marcos.LimiteTexto);
        Assert.Equal("—", marcos.UltimaCompraTexto);
        Assert.False(marcos.TemLimite);
        Assert.Equal("", marcos.TextoLimite);
        Assert.Equal("ok", maria.NivelLimite);
        Assert.Equal("perigo", juliana.NivelLimite);
    }

    private static async Task EscolherAsync(VendaClienteViewModel vm, string nome)
    {
        Capturador.Rodar(() => vm.Selecionado = vm.Clientes.Single(c => c.Cliente.Nome == nome));
        for (var i = 0; i < 400 && vm.UltimasCompras.Count == 0; i++) await Task.Delay(10);
    }

    [Fact]
    public async Task Escolher_cliente_mostra_compras_e_crediario()
    {
        var vm = await TelaComClientesAsync();
        await EscolherAsync(vm, "Maria Souza");

        Assert.True(vm.TemSelecionado);
        Assert.Equal("Últimas compras de Maria", vm.TituloUltimasCompras);
        var compra = Assert.Single(vm.UltimasCompras);
        Assert.Equal(7, compra.Pecas);
        Assert.Equal("R$ 700,00", compra.Total);
        var titulo = Assert.Single(vm.CrediarioAberto);
        Assert.Equal("R$ 700,00", titulo.Falta);
        Assert.False(titulo.Vencido);
        Assert.False(vm.SemCompras);
        Assert.False(vm.SemCrediario);
    }

    [Theory]
    [InlineData("Maria Souza", "MS")]
    [InlineData("Ana Beatriz Rocha", "AR")]
    [InlineData("Surf", "SU")]
    [InlineData("  ", "?")]
    public void Iniciais_do_nome(string nome, string esperado) =>
        Assert.Equal(esperado, VendaClienteViewModel.IniciaisDe(nome));

    [Fact]
    public async Task Gera_a_venda_cliente_nos_dois_temas()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);
        var vm = await TelaComClientesAsync();
        await EscolherAsync(vm, "Maria Souza");

        Capturador.SalvarVendaCliente(vm, Path.Combine(saida, "venda-cliente-1400x820.png"));
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { Capturador.SalvarVendaCliente(vm, Path.Combine(saida, "venda-cliente-escuro-1400x820.png")); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
        Capturador.SalvarVendaCliente(vm, Path.Combine(saida, "venda-cliente-1100x700.png"), 1100, 700);
    }
}
