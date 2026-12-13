using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>Desenha a ficha grande do cliente e o cadastro rápido em PNG. Só com NEXUSLS_PRINTS (banco de teste).</summary>
[Collection("OperadorAtual")]
public sealed class CapturaFichaGrande : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    public void Dispose() { OperadorAtual.Nome = null; _banco.Dispose(); }

    [Fact]
    public async Task Gera_a_ficha_grande_e_o_cadastro_rapido()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);
        OperadorAtual.Nome = "Lucas";

        var clientes = new ClienteService(_banco.Fabrica);
        var bone = (await new ProdutoService(_banco.Fabrica).CadastrarAsync(new DadosProduto("Bermuda Tactel Surf", null, 4800, 2000, 1), 500)).Id;
        var joao = await clientes.CadastrarAsync(new DadosCliente("João Lima Confecções", Telefone: "(21) 99120-4411", Email: "joao@limaconf.com.br", Cidade: "Niterói", Estado: "RJ",
            LimiteCreditoCentavos: 200000, CompraNoAtacado: true));
        var vendas = new VendaService(_banco.Fabrica);
        var v1 = await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(bone, 8) }, 0, FormaPagamento.APrazo, ClienteId: joao.Id));
        await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(bone, 12) }, 0, FormaPagamento.Pix, ClienteId: joao.Id));
        await clientes.AnotarAsync(joao.Id, "Pegou as peças", v1.Id);
        await clientes.AnotarAsync(joao.Id, "Combinou pagar o restante no dia 10 de janeiro");
        await clientes.AnotarAsync(joao.Id, "Prefere bermuda tamanho 44 a 48, sempre azul e preto");

        ClientesViewModel? vm = null;
        Capturador.Rodar(() => vm = new ClientesViewModel(clientes));
        for (var i = 0; i < 400 && vm!.Linhas.Count < 1; i++) await Task.Delay(10);
        Capturador.Rodar(() => vm!.LinhaSelecionada = vm.Linhas[0]);
        for (var i = 0; i < 400 && vm!.FichaContato.Length == 0; i++) await Task.Delay(10);
        Capturador.Rodar(() => vm!.AbrirFichaGrandeCommand.Execute(null));

        foreach (var (aba, nome) in new[] { (3, "anotacoes"), (0, "resumo"), (1, "compras"), (2, "financeiro") })
        {
            Capturador.Rodar(() => vm!.AbaGrande = aba);
            Capturador.SalvarClientes(vm!, Path.Combine(saida, $"ficha-grande-{nome}.png"));
        }
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { Capturador.Rodar(() => vm!.AbaGrande = 3); Capturador.SalvarClientes(vm!, Path.Combine(saida, "ficha-grande-escuro.png")); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }

        VendaClienteViewModel? vc = null;
        Capturador.Rodar(() => vc = new VendaClienteViewModel(clientes, _ => Task.CompletedTask));
        for (var i = 0; i < 400 && vc!.Clientes.Count < 1; i++) await Task.Delay(10);
        Capturador.Rodar(() => { vc!.AbrirRapidoCommand.Execute(null); vc.RapidoNome = "Carla Mendes"; vc.RapidoTelefone = "(11) 97766-5544"; });
        Capturador.SalvarVendaCliente(vc!, Path.Combine(saida, "venda-cliente-rapido.png"));
    }
}
