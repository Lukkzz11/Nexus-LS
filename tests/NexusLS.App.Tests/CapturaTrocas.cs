using System.IO;
using NexusLS.App.Aparencia;
using NexusLS.App.ViewModels;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>
/// Desenha a tela Trocas (as quatro abas) em PNG, no tema claro e no escuro. Só roda com NEXUSLS_PRINTS
/// apontando para uma pasta (e só usa o banco de teste). Também confere os números das abas e a situação das vendas.
/// </summary>
public sealed class CapturaTrocas : IDisposable
{
    private readonly BancoDeTeste _banco = new();

    public void Dispose() => _banco.Dispose();

    private async Task<TrocasViewModel> TelaComTrocasAsync()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        var vendas = new VendaService(_banco.Fabrica);
        var clientes = new ClienteService(_banco.Fabrica);
        var trocas = new TrocaService(_banco.Fabrica);
        var camiseta = (await produtos.CadastrarAsync(new DadosProduto("Camiseta Onda Classic", null, 7990, 3000, 1), 100)).Id;
        var bermuda = (await produtos.CadastrarAsync(new DadosProduto("Bermuda Maré Alta", null, 8990, 3500, 1), 100)).Id;
        var moletom = (await produtos.CadastrarAsync(new DadosProduto("Moletom Brisa", null, 18990, 7000, 1), 100)).Id;
        var maria = await clientes.CadastrarAsync(new DadosCliente("Maria Souza"));

        var comTroca = await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(camiseta, 2), new ItemCarrinho(bermuda, 1) }, 0, FormaPagamento.Pix));
        await trocas.DevolverAsync(comTroca.Id, new[] { new ItemADevolver(comTroca.Itens.First().Id, 1) }, "Tamanho errado");
        var defeito = await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(moletom, 1) }, 0, FormaPagamento.Dinheiro, 20000));
        await trocas.DevolverAsync(defeito.Id, new[] { new ItemADevolver(defeito.Itens.Single().Id, 1, Defeito: "Costura aberta na manga") }, "Defeito: Costura aberta na manga");
        await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(bermuda, 1) }, 0, FormaPagamento.CartaoCredito, ClienteId: maria.Id));
        await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(camiseta, 2), new ItemCarrinho(bermuda, 1), new ItemCarrinho(moletom, 2) }, 0, FormaPagamento.CartaoDebito));

        var vm = new TrocasViewModel(trocas, null);
        await vm.Carregamento;
        return vm;
    }

    [Fact]
    public async Task Abas_mostram_os_numeros_e_a_situacao_das_vendas()
    {
        var vm = await TelaComTrocasAsync();

        Assert.Equal(2, vm.QtdValesComSaldo);
        Assert.Equal(2, vm.QtdTrocas);
        Assert.Equal(1, vm.QtdDefeitos);
        Assert.Equal(4, vm.Vendas.Count);
        Assert.Equal(2, vm.Vendas.Count(v => v.SituacaoTexto == "Teve troca"));
        Assert.Equal(2, vm.Vendas.Count(v => v.SituacaoTexto == "Concluída"));
    }

    [Fact]
    public async Task Gera_as_trocas_nos_dois_temas()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);
        var vm = await TelaComTrocasAsync();

        // A tela desenhada continua ligada ao vm na thread da interface: as mudanças vão por lá.
        async Task Todas(string tema)
        {
            Capturador.Rodar(() => { vm.Aba = 0; vm.VendaSelecionada = null; vm.FecharTrocaAbertaCommand.Execute(null); });
            Capturador.Desenhar(() => new NexusLS.App.Views.TrocasView { DataContext = vm }, Path.Combine(saida, $"trocas-{tema}-vazia.png"), 1400, 820);
            await Capturador.RodarAsync(async () =>
            {
                vm.VendaSelecionada = vm.Vendas[0];
                vm.MostrarDetalhe = _ => true;
                await vm.AbrirVendaCommand.ExecuteAsync(null);
                vm.Linhas[0].QuantidadeTexto = "1";
                vm.Motivo = "Tamanho errado";
            });
            Capturador.Desenhar(() => new NexusLS.App.Views.TrocasView { DataContext = vm }, Path.Combine(saida, $"trocas-{tema}-nova.png"), 1400, 820);
            Capturador.Desenhar(() => new NexusLS.App.Views.TrocasView { DataContext = vm }, Path.Combine(saida, $"trocas-{tema}-1100.png"), 1100, 700);
            foreach (var (aba, nome) in new[] { (1, "vales"), (2, "lista"), (3, "defeitos") })
            {
                Capturador.Rodar(() => vm.Aba = aba);
                Capturador.Desenhar(() => new NexusLS.App.Views.TrocasView { DataContext = vm }, Path.Combine(saida, $"trocas-{tema}-{nome}.png"), 1400, 820);
            }
        }

        await Todas("claro");
        Capturador.Rodar(() => GerenciadorDeTema.Aplicar(true));
        try { await Todas("escuro"); }
        finally { Capturador.Rodar(() => GerenciadorDeTema.Aplicar(false)); }
    }
}
