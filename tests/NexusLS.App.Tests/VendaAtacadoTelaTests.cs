using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>Venda atacadista rápida: a tela abre (XAML válido) e o fluxo busca → grade → pedido → conferência funciona de ponta a ponta.</summary>
public class VendaAtacadoTelaTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task Tela_abre_e_o_fluxo_completo_grava_a_venda()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        var estoque = new EstoqueService(_banco.Fabrica);
        var prod = await produtos.CadastrarAsync(new DadosProduto("Bermuda Tactel", null, 8000, 3000, 0, "1025", 5000));
        await produtos.AdicionarGradeAsync(prod.Id, new[] { "P", "M", "G" });
        foreach (var t in new[] { "P", "M", "G" }) await estoque.AjustarAsync(prod.Id, TipoMovimentacao.Entrada, 30, null, t);

        var vm = new VendaAtacadoViewModel(new AtacadoRapidoService(produtos), new VendaService(_banco.Fabrica),
            new ClienteService(_banco.Fabrica), new RelatorioAtacado(_banco.Fabrica));
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        void Foto(string nome) { if (!string.IsNullOrWhiteSpace(saida)) { Directory.CreateDirectory(saida); Capturador.Desenhar(() => new VendaAtacadoView { DataContext = vm }, Path.Combine(saida, nome), 1400, 820); } }

        // O XAML carrega sem erro (com outro VM: a tela fica presa à thread dela).
        Capturador.Rodar(() => _ = new VendaAtacadoView { DataContext = new VendaAtacadoViewModel(new AtacadoRapidoService(produtos),
            new VendaService(_banco.Fabrica), new ClienteService(_banco.Fabrica), new RelatorioAtacado(_banco.Fabrica)) });

        vm.Busca = "1025";
        await vm.BuscarCommand.ExecuteAsync(null);
        Assert.True(vm.GradeAberta, vm.Mensagem);
        Assert.Equal(new[] { "P", "M", "G" }, vm.Grade.Where(g => g.Pode).Select(g => g.Tamanho).ToArray()); // a linha "Sem tamanho" do atacado vem sem estoque
        vm.Grade[0].QuantidadeTexto = "5"; vm.Grade[1].QuantidadeTexto = "10"; vm.Grade[2].QuantidadeTexto = "15";
        vm.ConfirmarGradeCommand.Execute(null);
        Assert.False(vm.GradeAberta);
        Assert.Equal("30 peças", vm.TotalPecasTexto);
        Assert.Single(vm.Produtos);

        vm.IrParaConferenciaCommand.Execute(null);
        Assert.True(vm.EmConferencia);
        await vm.FinalizarCommand.ExecuteAsync(null);
        Assert.True(vm.Concluida);

        var grade = await produtos.ListarTamanhosAsync(prod.Id);
        Assert.Equal(25, grade.Single(t => t.Tamanho == "P").Estoque);
        Assert.Equal(20, grade.Single(t => t.Tamanho == "M").Estoque);
        Assert.Equal(15, grade.Single(t => t.Tamanho == "G").Estoque);
        await vm.CarregarResumoCommand.ExecuteAsync(null);
        Assert.Equal("30", vm.ResumoPecas);
        Foto("atacado-concluida.png");
        if (!string.IsNullOrWhiteSpace(saida))
        {
            var vm2 = new VendaAtacadoViewModel(new AtacadoRapidoService(produtos), new VendaService(_banco.Fabrica), new ClienteService(_banco.Fabrica), new RelatorioAtacado(_banco.Fabrica));
            vm2.Busca = "1025"; await vm2.BuscarCommand.ExecuteAsync(null);
            vm2.Grade[0].QuantidadeTexto = "4"; vm2.Grade[1].QuantidadeTexto = "6"; vm2.ConfirmarGradeCommand.Execute(null);
            vm2.Busca = "1025"; await vm2.BuscarCommand.ExecuteAsync(null);
            vm2.Grade[1].QuantidadeTexto = "3"; vm2.Grade[2].QuantidadeTexto = "8";
            Capturador.Desenhar(() => new VendaAtacadoView { DataContext = vm2 }, Path.Combine(saida, "atacado-grade.png"), 1400, 820);
        } // por último: a tela fica presa à thread dela
    }

    [Fact]
    public async Task Limpar_e_remover_pedem_confirmacao_e_o_pedido_sobrevive_ao_nao()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        var p = await produtos.CadastrarAsync(new DadosProduto("Bermuda", null, 8000, 3000, 0, "1025", 5000));
        await produtos.AdicionarGradeAsync(p.Id, new[] { "P", "M" });
        foreach (var t in new[] { "P", "M" }) await new EstoqueService(_banco.Fabrica).AjustarAsync(p.Id, TipoMovimentacao.Entrada, 40, null, t);
        var vm = new VendaAtacadoViewModel(new AtacadoRapidoService(produtos), new VendaService(_banco.Fabrica), new ClienteService(_banco.Fabrica),
            new RelatorioAtacado(_banco.Fabrica)) { Confirmar = _ => false };
        vm.Busca = "1025"; await vm.BuscarCommand.ExecuteAsync(null);
        vm.Grade[0].QuantidadeTexto = "20"; vm.ConfirmarGradeCommand.Execute(null);

        vm.LimparPedidoCommand.Execute(null);
        vm.RemoverProdutoCommand.Execute(vm.Produtos[0]);
        Assert.Equal("20 peças", vm.TotalPecasTexto); // respondeu "não": nada se perdeu

        vm.Confirmar = _ => true;
        vm.LimparPedidoCommand.Execute(null);
        Assert.Equal("0 peças", vm.TotalPecasTexto);
    }

    [Fact]
    public async Task Pedido_volta_do_disco_depois_de_fechar_o_programa_e_some_depois_de_finalizar()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        var p = await produtos.CadastrarAsync(new DadosProduto("Bermuda", null, 8000, 3000, 0, "1025", 5000));
        await produtos.AdicionarGradeAsync(p.Id, new[] { "P", "M" });
        foreach (var t in new[] { "P", "M" }) await new EstoqueService(_banco.Fabrica).AjustarAsync(p.Id, TipoMovimentacao.Entrada, 40, null, t);
        var arquivo = Path.Combine(Path.GetTempPath(), "rasc-atacado-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            VendaAtacadoViewModel Novo() => new(new AtacadoRapidoService(produtos), new VendaService(_banco.Fabrica), new ClienteService(_banco.Fabrica),
                new RelatorioAtacado(_banco.Fabrica), rascunho: new RascunhoService(new RascunhoStore(arquivo), _banco.Fabrica));

            var antes = Novo();
            antes.Busca = "1025"; await antes.BuscarCommand.ExecuteAsync(null);
            antes.Grade[0].QuantidadeTexto = "7"; antes.Grade[1].QuantidadeTexto = "9"; antes.ConfirmarGradeCommand.Execute(null);
            antes.DescontoTexto = "5%";
            Assert.True(File.Exists(arquivo));

            var depois = Novo(); // "abriu o programa de novo"
            await depois.RestaurarRascunhoAsync();
            Assert.Equal("16 peças", depois.TotalPecasTexto);
            Assert.Equal("5%", depois.DescontoTexto);

            await depois.FinalizarCommand.ExecuteAsync(null);
            Assert.True(depois.Concluida);
            Assert.False(File.Exists(arquivo)); // vendido: não volta no dia seguinte
        }
        finally { File.Delete(arquivo); }
    }

    [Fact]
    public async Task Ler_outro_modelo_com_quantidades_digitadas_pergunta_antes_de_descartar()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        foreach (var rf in new[] { "1025", "2001" })
        {
            var p = await produtos.CadastrarAsync(new DadosProduto("Modelo " + rf, null, 8000, 3000, 0, rf, 5000));
            await produtos.AdicionarGradeAsync(p.Id, new[] { "P" });
            await new EstoqueService(_banco.Fabrica).AjustarAsync(p.Id, TipoMovimentacao.Entrada, 40, null, "P");
        }
        var vm = new VendaAtacadoViewModel(new AtacadoRapidoService(produtos), new VendaService(_banco.Fabrica), new ClienteService(_banco.Fabrica),
            new RelatorioAtacado(_banco.Fabrica)) { Confirmar = _ => false };
        vm.Busca = "1025"; await vm.BuscarCommand.ExecuteAsync(null);
        vm.Grade[0].QuantidadeTexto = "12";

        vm.Busca = "2001"; await vm.BuscarCommand.ExecuteAsync(null);
        Assert.Equal("Modelo 1025", vm.GradeNome);       // disse "não": continua na grade, com as 12 peças
        Assert.Equal(12, vm.Grade[0].Quantidade);

        vm.Confirmar = _ => true;
        vm.Busca = "2001"; await vm.BuscarCommand.ExecuteAsync(null);
        Assert.Equal("Modelo 2001", vm.GradeNome);
    }
}
