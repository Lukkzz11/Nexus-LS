using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>Gera os quadros de uma venda atacadista simulada (só com NEXUSLS_VIDEO); o vídeo é montado fora do teste.</summary>
public class GravacaoAtacado : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task Gera_quadros_da_venda_simulada()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_VIDEO");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);
        var produtos = new ProdutoService(_banco.Fabrica);
        var estoque = new EstoqueService(_banco.Fabrica);
        foreach (var (nome, rf, v, a) in new[] { ("Bermuda Tactel Surf", "1025", 12990L, 5000L), ("Camiseta Onda Classic", "2001", 7990L, 3000L) })
        {
            var p = await produtos.CadastrarAsync(new DadosProduto(nome, null, v, 2000, 0, rf, a));
            await produtos.AdicionarGradeAsync(p.Id, new[] { "P", "M", "G", "GG" });
            foreach (var t in new[] { "P", "M", "G", "GG" }) await estoque.AjustarAsync(p.Id, TipoMovimentacao.Entrada, 40, null, t);
        }
        var clientes = new ClienteService(_banco.Fabrica);
        var maria = await clientes.CadastrarAsync(new DadosCliente("Maria Souza", Telefone: "(11) 99999-0000", CompraNoAtacado: true));

        var passos = new List<(string Legenda, Func<VendaAtacadoViewModel, Task> Acao)>
        {
            ("1. Tela em branco: o cursor já está na busca (o leitor funciona sem clicar)", _ => Task.CompletedTask),
            ("2. Passa o leitor / digita a referência do modelo", vm => { vm.Busca = "1025"; return Task.CompletedTask; }),
            ("3. Enter abre a grade de tamanhos do modelo", async vm => await vm.BuscarCommand.ExecuteAsync(null)),
            ("4. Digita as quantidades: P = 5", vm => { vm.Grade[0].QuantidadeTexto = "5"; return Task.CompletedTask; }),
            ("5. M = 10, G = 15 (as 30 peças em segundos)", vm => { vm.Grade[1].QuantidadeTexto = "10"; vm.Grade[2].QuantidadeTexto = "15"; return Task.CompletedTask; }),
            ("6. Adiciona ao pedido: o estoque ainda NÃO baixou", vm => { vm.ConfirmarGradeCommand.Execute(null); return Task.CompletedTask; }),
            ("7. Segundo modelo: digita a referência", vm => { vm.Busca = "2001"; return Task.CompletedTask; }),
            ("8. Grade da camiseta: 4 + 8 + 8 + 4", async vm => { await vm.BuscarCommand.ExecuteAsync(null); vm.Grade[0].QuantidadeTexto = "4"; vm.Grade[1].QuantidadeTexto = "8"; vm.Grade[2].QuantidadeTexto = "8"; vm.Grade[3].QuantidadeTexto = "4"; }),
            ("9. Os dois modelos no pedido, uma coluna por tamanho", vm => { vm.ConfirmarGradeCommand.Execute(null); return Task.CompletedTask; }),
            ("10. Escolhe o cliente (opcional)", vm => { vm.EscolherClienteCommand.Execute(maria); return Task.CompletedTask; }),
            ("11. Desconto de 10%", vm => { vm.DescontoTexto = "10%"; return Task.CompletedTask; }),
            ("12. Conferir: cliente, peças, total e forma de pagamento", vm => { vm.IrParaConferenciaCommand.Execute(null); return Task.CompletedTask; }),
            ("13. Finalizar: venda gravada e estoque baixado de uma vez", async vm => await vm.FinalizarCommand.ExecuteAsync(null)),
        };

        for (var i = 0; i < passos.Count; i++)
        {
            var vm = new VendaAtacadoViewModel(new AtacadoRapidoService(produtos), new VendaService(_banco.Fabrica), clientes, new RelatorioAtacado(_banco.Fabrica));
            for (var k = 0; k <= i; k++) await passos[k].Acao(vm);
            if (i == passos.Count - 1) Assert.True(vm.Concluida, vm.Mensagem);
            Capturador.Desenhar(() => new VendaAtacadoView { DataContext = vm }, Path.Combine(saida, $"q{i:00}.png"), 1400, 820);
            File.WriteAllText(Path.Combine(saida, $"q{i:00}.txt"), passos[i].Legenda);
        }
    }
}
