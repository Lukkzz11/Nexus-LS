using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>
/// Desenha as telas novas (Estoque com Sobras, Mais vendidos com pizzas, Fechamento com o relatório por período) em PNG
/// e grava o CSV do estoque e o PDF do caixa de demonstração. Só roda com NEXUSLS_PRINTS apontando para uma pasta
/// (e só usa o banco de teste, nunca o banco real). Rode UM teste por vez (--filter).
/// </summary>
public sealed class CapturaEstoqueCaixaNovo : IDisposable
{
    private readonly BancoDeTeste _banco = new();

    public void Dispose() => _banco.Dispose();

    private static string? Saida()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return null;
        Directory.CreateDirectory(saida);
        return saida;
    }

    private static async Task AteAsync(Func<bool> condicao)
    {
        for (var i = 0; i < 400 && !condicao(); i++) await Task.Delay(10);
    }

    private async Task<List<int>> CadastrarLojaAsync()
    {
        var p = new ProdutoService(_banco.Fabrica);
        var ids = new List<int>();
        async Task<int> Novo(string nome, string cat, long preco, long custo, int min, int est, bool sobra = false, string? tam = null)
        {
            var prod = await p.CadastrarAsync(new DadosProduto(nome, null, preco, custo, min, "R-" + (ids.Count + 1), preco - 1000, cat, Sobra: sobra), est);
            if (tam is not null) foreach (var t in tam.Split(',')) await p.AdicionarTamanhoAsync(prod.Id, t);
            ids.Add(prod.Id);
            return prod.Id;
        }
        await Novo("Camiseta Básica Algodão", "Camisetas", 5990, 2000, 5, 30);
        await Novo("Camiseta Estampada Verão", "Camisetas", 6990, 2400, 5, 18);
        await Novo("Boné Aba Reta", "Acessórios", 2990, 800, 3, 25);
        await Novo("Cinto Couro Legítimo", "Acessórios", 7990, 2500, 2, 30);
        await Novo("Calça Jeans Slim", "Calças", 14990, 5000, 4, 12);
        await Novo("Vestido Midi Floral", "Vestidos", 12990, 4200, 3, 9);
        await Novo("Bermuda Sarja", "Bermudas", 8990, 3000, 3, 14);
        await Novo("Meia Esportiva (par)", "Acessórios", 1500, 400, 6, 40);
        await Novo("Jaqueta Corta-Vento (sobra de coleção)", "Jaquetas", 17990, 6000, 0, 3, sobra: true);
        await Novo("Blusa Tricô Inverno (sobra)", "Blusas", 9990, 3200, 0, 5, sobra: true);
        await Novo("Saia Plissada (sobra)", "Saias", 7990, 2600, 0, 4, sobra: true);
        return ids;
    }

    // ---------------- Estoque da loja ----------------

    [Fact]
    public async Task Gera_o_estoque_com_sobras()
    {
        var saida = Saida();
        if (saida is null) return;
        await CadastrarLojaAsync();

        var vm = new EstoqueLojaViewModel(new ProdutoService(_banco.Fabrica), new EstoqueService(_banco.Fabrica));
        await AteAsync(() => vm.Produtos.Count == 11);

        Capturador.SalvarEstoque(vm, Path.Combine(saida, "estoque-todos.png"), 0);

        Capturador.Rodar(() => vm.VisaoSobras = true);
        await AteAsync(() => vm.Produtos.Count == 3);
        Capturador.Rodar(() => vm.Selecionado = vm.Produtos[0]);
        await AteAsync(() => vm.IdEditando is not null);
        Capturador.SalvarEstoque(vm, Path.Combine(saida, "estoque-sobras.png"), 0);

        Capturador.Rodar(() => vm.AdicionarSobraCommand.Execute(null));
        Capturador.SalvarEstoque(vm, Path.Combine(saida, "estoque-adicionar-sobra.png"), 0);

        // sobras vazio (nenhuma marcada)
        Capturador.Rodar(() => vm.VisaoEstoqueNormal = true);
        await AteAsync(() => vm.Produtos.Count == 8);
        Capturador.SalvarEstoque(vm, Path.Combine(saida, "estoque-so-estoque.png"), 0, largura: 1100, altura: 700);
    }

    [Fact]
    public async Task Gera_o_estoque_abertura_rapida()
    {
        var saida = Saida();
        if (saida is null) return;
        await CadastrarLojaAsync();
        var vm = new EstoqueLojaViewModel(new ProdutoService(_banco.Fabrica), new EstoqueService(_banco.Fabrica), carregarAoAbrir: false);
        Capturador.SalvarEstoque(vm, Path.Combine(saida, "estoque-abertura-escondido.png"), 0, largura: 1100, altura: 700);
        Capturador.Rodar(() => vm.MostrarEstoqueCommand.Execute(null));
        await AteAsync(() => vm.Produtos.Count == 11);
        Capturador.SalvarEstoque(vm, Path.Combine(saida, "estoque-abertura-carregado.png"), 0, largura: 1100, altura: 700);
    }

    [Fact]
    public async Task Gera_o_csv_do_estoque()
    {
        var saida = Saida();
        if (saida is null) return;
        await CadastrarLojaAsync();
        var csv = ExportadorCsv.Estoque(await new ProdutoService(_banco.Fabrica).ListarComTamanhosAsync());
        ExportadorCsv.Salvar(Path.Combine(saida, "estoque.csv"), csv);
    }

    // ---------------- Mais vendidos ----------------

    private async Task VenderAsync(IReadOnlyList<int> ids)
    {
        var vendas = new VendaService(_banco.Fabrica);
        var formas = new[] { FormaPagamento.Pix, FormaPagamento.Dinheiro, FormaPagamento.CartaoCredito, FormaPagamento.CartaoDebito, FormaPagamento.Pix };
        var n = 0;
        for (var i = 0; i < ids.Count - 3; i++)               // não vende as 3 sobras
            for (var k = 0; k <= i % 4; k++)
            {
                var forma = formas[n++ % formas.Length];
                await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(ids[i], 1 + (i + k) % 3) }, 0, forma,
                    forma == FormaPagamento.Dinheiro ? 100000 : null, Parcelas: forma == FormaPagamento.CartaoCredito ? 2 : 1));
            }
    }

    [Fact]
    public async Task Gera_o_mais_vendidos_com_muitos_produtos()
    {
        var saida = Saida();
        if (saida is null) return;
        await VenderAsync(await CadastrarLojaAsync());

        var vm = new MaisVendidosViewModel(new RelatorioService(_banco.Fabrica));
        await AteAsync(() => vm.TemPizzas);
        Capturador.Desenhar(() => new NexusLS.App.Views.MaisVendidosView { DataContext = vm }, Path.Combine(saida, "mais-vendidos-muitos.png"), 1400, 1000);
        Capturador.Desenhar(() => new NexusLS.App.Views.MaisVendidosView { DataContext = vm }, Path.Combine(saida, "mais-vendidos-estreito.png"), 950, 900);
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { Capturador.Desenhar(() => new NexusLS.App.Views.MaisVendidosView { DataContext = vm }, Path.Combine(saida, "mais-vendidos-escuro.png"), 1400, 1000); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
    }

    [Fact]
    public async Task Gera_o_resumo_do_estoque()
    {
        var saida = Saida();
        if (saida is null) return;
        await VenderAsync(await CadastrarLojaAsync());
        var p = new ProdutoService(_banco.Fabrica);
        await p.CadastrarAsync(new DadosProduto("Lycra Proteção UV", null, 8990, 3000, 3, "LYC-001", 7990, "Lycras"), 0);
        await p.CadastrarAsync(new DadosProduto("Bermuda Moletom Praia", null, 9990, 3500, 4, "BER-002", 8990, "Bermudas"), 3);

        var vm = new ResumoEstoqueViewModel(p, new RelatorioService(_banco.Fabrica), estoque: new EstoqueService(_banco.Fabrica));
        await AteAsync(() => vm.EntradasSaidas.Count == 8 && vm.MaisSaem.Count > 0);
        Capturador.Desenhar(() => new NexusLS.App.Views.ResumoEstoqueView { DataContext = vm }, Path.Combine(saida, "resumo-estoque.png"), 1500, 1500);
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { Capturador.Desenhar(() => new NexusLS.App.Views.ResumoEstoqueView { DataContext = vm }, Path.Combine(saida, "resumo-estoque-escuro.png"), 1500, 1500); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
    }

    [Fact]
    public async Task Gera_o_estoque_fabrica()
    {
        var saida = Saida();
        if (saida is null) return;
        var hoje = new DateTime(2026, 12, 7, 9, 0, 0);
        var servico = new ProducaoService(_banco.Fabrica, new ProdutoService(_banco.Fabrica), () => hoje);
        async Task<OrdemProducao> Ordem(string modelo, string refe, string cat, Dictionary<string, int> grade, int dias, long custo, int avancos, string? resp)
        {
            var o = await servico.CriarOrdemAsync(new DadosOrdemProducao(modelo, grade, refe, cat, dias == 0 ? null : hoje.Date.AddDays(dias), "Moletom flanelado", resp, custo));
            for (var i = 0; i < avancos; i++) await servico.AvancarEtapaAsync(o.Id);
            if (resp is not null) await servico.ReprogramarAsync(o.Id, dias == 0 ? null : hoje.Date.AddDays(dias), resp);
            return o;
        }
        await Ordem("Moletom Brisa", "MOL-001", "Moletons", new() { ["M"] = 10, ["G"] = 10 }, -1, 6400, 4, "Ana");
        await Ordem("Bermuda Surf", "BER-001", "Bermudas", new() { ["38"] = 10, ["40"] = 20, ["42"] = 15 }, 5, 3900, 4, null);
        await Ordem("Camiseta Logo Life Surf", "CAM-010", "Camisetas", new() { ["P"] = 20, ["M"] = 30, ["G"] = 30, ["GG"] = 10 }, 12, 2100, 1, "Costura 2");
        await Ordem("Shorts Infantil Onda", "SHO-INF", "Infantil", new() { ["2"] = 10, ["4"] = 15, ["6"] = 15, ["8"] = 10 }, 0, 1800, 0, null);
        var cancelada = await Ordem("Boné Aba Reta", "BON-001", "Bonés", new() { ["U"] = 30 }, 3, 1200, 0, null);
        await servico.CancelarOrdemAsync(cancelada.Id);
        await servico.CadastrarMateriaAsync(new DadosMateriaPrima("Malha PV azul", "Tecido / Malha", "m", 50, 1890, "Têxtil Sul", "Prateleira A"), 32.5m);
        await servico.CadastrarMateriaAsync(new DadosMateriaPrima("Moletom flanelado", "Tecido / Malha", "m", 40, 2450, "Têxtil Sul"), 85);
        await servico.CadastrarMateriaAsync(new DadosMateriaPrima("Zíper 15 cm", "Zíper", "un", 100, 90), 240);
        await servico.CadastrarMateriaAsync(new DadosMateriaPrima("Elástico 3 cm", "Elástico / Cós", "m", 30, 120), 12);
        var materias = await servico.ListarMateriasAsync();
        await servico.RegistrarPerdaAsync(new DadosPerda(MotivoPerda.DefeitoNoTecido, 2.5m, MateriaPrimaId: materias[1].Id));
        await servico.RegistrarPerdaAsync(new DadosPerda(MotivoPerda.FalhaNoCorte, 1.2m, MateriaPrimaId: materias[2].Id));
        await servico.RegistrarPerdaAsync(new DadosPerda(MotivoPerda.ErroNaCostura, 4, "Linha preta"));

        var vm = new FabricaViewModel(servico);
        await AteAsync(() => vm.Ordens.Count == 5 && vm.Perdas.Count == 3);
        NexusLS.App.Views.FabricaView Tela() => new() { DataContext = vm };
        Capturador.Rodar(() => vm.OrdemSelecionada = vm.OrdensLista.First(o => o.Modelo.StartsWith("Camiseta")));
        Capturador.Desenhar(Tela, Path.Combine(saida, "fabrica-ordens.png"), 1500, 860);
        Capturador.Rodar(() => vm.OrdemSelecionada = vm.OrdensLista.First(o => o.Modelo.StartsWith("Moletom")));
        Capturador.Desenhar(Tela, Path.Combine(saida, "fabrica-transferir.png"), 1500, 860);
        Capturador.Rodar(() => { vm.OrdemSelecionada = null; vm.Filtro = "todas"; });
        Capturador.Desenhar(Tela, Path.Combine(saida, "fabrica-todas.png"), 1500, 860);
        Capturador.Rodar(() => { vm.Aba = 1; vm.AgendaSelecionada = vm.Agenda[0]; });
        Capturador.Desenhar(Tela, Path.Combine(saida, "fabrica-agenda.png"), 1500, 860);
        Capturador.Rodar(() => { vm.Aba = 2; vm.MateriaSelecionada = vm.Materias.First(m => m.Abaixo); });
        Capturador.Desenhar(Tela, Path.Combine(saida, "fabrica-materias.png"), 1500, 860);
        Capturador.Rodar(() => vm.NovaMateriaCommand.Execute(null));
        Capturador.Desenhar(Tela, Path.Combine(saida, "fabrica-materias-nova.png"), 1500, 860);
        Capturador.Rodar(() => vm.Aba = 3);
        Capturador.Desenhar(Tela, Path.Combine(saida, "fabrica-perdas.png"), 1500, 860);
        Capturador.Rodar(() => vm.AbrirPerdaCommand.Execute(null));
        Capturador.Desenhar(Tela, Path.Combine(saida, "fabrica-perda-janela.png"), 1500, 860);
        Capturador.Rodar(() => { vm.PerdaAberta = false; vm.Aba = 0; vm.Filtro = "abertas"; vm.AbrirNovaOrdemCommand.Execute(null); });
        Capturador.Desenhar(Tela, Path.Combine(saida, "fabrica-nova-ordem.png"), 1500, 860);
        Capturador.Rodar(() => { vm.NovaOrdemAberta = false; vm.OrdemSelecionada = vm.OrdensLista.First(o => o.Modelo.StartsWith("Camiseta")); });
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { Capturador.Desenhar(Tela, Path.Combine(saida, "fabrica-escuro.png"), 1500, 860); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
    }

    [Fact]
    public async Task Gera_os_clientes()
    {
        var saida = Saida();
        if (saida is null) return;
        var hoje = new DateTime(2026, 12, 7, 9, 0, 0);
        var clientes = new ClienteService(_banco.Fabrica, () => hoje);
        var produtos = new ProdutoService(_banco.Fabrica);
        var camiseta = await produtos.CadastrarAsync(new DadosProduto("Camiseta Logo Life Surf", null, 8990, 3000, 2), 80);
        var maria = await clientes.CadastrarAsync(new DadosCliente("Maria Souza", "52998224725", "(11) 99999-0000", Email: "maria@email.com", LimiteCreditoCentavos: 100000,
            Cidade: "Santos", DataNascimento: new DateTime(1990, 12, 14), CompraNoAtacado: true));
        var marcos = await clientes.CadastrarAsync(new DadosCliente("Marcos Lima", null, "(11) 98888-7777", Cidade: "Guarujá"));
        var ana = await clientes.CadastrarAsync(new DadosCliente("Ana Beatriz Rocha", "39053344705", "(13) 99712-4410", Cidade: "Santos", CompraNoAtacado: true));
        await clientes.CadastrarAsync(new DadosCliente("Pedro Henrique Alves", null, "(13) 98123-5566", Cidade: "São Vicente"));
        var surf = await clientes.CadastrarAsync(new DadosCliente("Surf Shop Itanhaém", "11222333000181", "(13) 3426-1100", Cidade: "Itanhaém", CompraNoAtacado: true));
        var antigo = await clientes.CadastrarAsync(new DadosCliente("Carlos Antigo", null, "(13) 96666-0000", Cidade: "Santos"));
        await clientes.DesativarAsync(antigo.Id);
        await clientes.AjustarCreditoAsync(marcos.Id, 1500, "Troca por crédito");
        async Task Venda(int cliente, int pecas, FormaPagamento forma, int diasAtras) =>
            await new VendaService(_banco.Fabrica, () => hoje.AddDays(-diasAtras))
                .FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(camiseta.Id, pecas) }, 0, forma, ClienteId: cliente));
        await Venda(maria.Id, 3, FormaPagamento.APrazo, 45);
        await Venda(maria.Id, 2, FormaPagamento.APrazo, 10);
        await Venda(maria.Id, 4, FormaPagamento.Pix, 20);
        await Venda(maria.Id, 1, FormaPagamento.CartaoDebito, 3);
        await Venda(ana.Id, 5, FormaPagamento.APrazo, 12);
        await Venda(surf.Id, 4, FormaPagamento.APrazo, 50);

        ClientesViewModel? vm = null;
        Capturador.Rodar(() => vm = new ClientesViewModel(clientes, new TituloPrazoService(_banco.Fabrica, () => hoje), () => hoje)
            { VenderPara = _ => { }, ImprimirTexto = _ => Task.CompletedTask });
        await AteAsync(() => vm!.Linhas.Count == 6);
        var pastaMsg = Path.Combine(Path.GetTempPath(), "nexus-cap-msg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pastaMsg);
        MensagensClientesViewModel? msg = null;
        var tela = new ClientesTelaViewModel(vm!, () => msg = new MensagensClientesViewModel(
            new MensagensClientesService(_banco.Fabrica, () => hoje),
            new ModelosMensagensStore(Path.Combine(pastaMsg, "mensagens.json")),
            new NexusLS.Core.Seguranca.ConfiguracaoSegurancaStore(Path.Combine(pastaMsg, "seg.json")),
            () => Task.FromResult("Life Surf")));
        NexusLS.App.Views.ClientesTelaView Tela() => new() { DataContext = tela };
        Capturador.Desenhar(Tela, Path.Combine(saida, "clientes-lista.png"), 1500, 860);
        Capturador.Rodar(() => vm!.LinhaSelecionada = vm.Linhas.First(l => l.Nome.StartsWith("Maria")));
        await AteAsync(() => vm!.LinhasCompras.Count == 4);
        Capturador.Desenhar(Tela, Path.Combine(saida, "clientes-ficha.png"), 1500, 860);
        Capturador.Rodar(() => vm!.AbaFicha = "compras");
        Capturador.Desenhar(Tela, Path.Combine(saida, "clientes-compras.png"), 1500, 860);
        Capturador.Rodar(() => vm!.AbaFicha = "crediario");
        Capturador.Desenhar(Tela, Path.Combine(saida, "clientes-crediario.png"), 1500, 860);
        Capturador.Rodar(() => vm!.AbrirReceberCommand.Execute(null));
        Capturador.Desenhar(Tela, Path.Combine(saida, "clientes-receber.png"), 1500, 860);
        Capturador.Rodar(() => { vm!.ReceberAberto = false; vm.Filtro = "devem"; });
        await Task.Delay(300);
        Capturador.Desenhar(Tela, Path.Combine(saida, "clientes-devem.png"), 1500, 860);
        Capturador.Rodar(() => { vm!.Filtro = "todos"; vm.AbrirNovoClienteCommand.Execute(null); });
        await Task.Delay(300);
        Capturador.Desenhar(Tela, Path.Combine(saida, "clientes-novo.png"), 1500, 860);
        Capturador.Rodar(() => { vm!.NovoClienteAberto = false; vm.LinhaSelecionada = vm.Linhas.First(l => l.Nome.StartsWith("Maria")); vm.AbaFicha = "dados"; });
        await Task.Delay(300);
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { Capturador.Desenhar(Tela, Path.Combine(saida, "clientes-escuro.png"), 1500, 860); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }

        // Aba Mensagens (WhatsApp)
        Capturador.Rodar(() => tela.Aba = 1);
        await AteAsync(() => msg is not null && msg.TotalNovidade > 0);
        Capturador.Desenhar(Tela, Path.Combine(saida, "clientes-msg-cobranca.png"), 1500, 860);
        Capturador.Rodar(() => msg!.IrAniversarioCommand.Execute(null));
        Capturador.Desenhar(Tela, Path.Combine(saida, "clientes-msg-aniversario.png"), 1500, 860);
        Capturador.Rodar(() => msg!.IrNovidadeCommand.Execute(null));
        Capturador.Desenhar(Tela, Path.Combine(saida, "clientes-msg-novidades.png"), 1500, 860);
        Capturador.Rodar(() => msg!.IrSumidoCommand.Execute(null));
        Capturador.Desenhar(Tela, Path.Combine(saida, "clientes-msg-sumidos.png"), 1500, 860);
        Capturador.Rodar(() => { msg!.IrCobrancaCommand.Execute(null); NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true); });
        try { Capturador.Desenhar(Tela, Path.Combine(saida, "clientes-msg-escuro.png"), 1500, 860); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
    }

    [Fact]
    public async Task Gera_o_mais_vendidos_com_um_so_produto()
    {
        var saida = Saida();
        if (saida is null) return;
        var ids = await CadastrarLojaAsync();
        await new VendaService(_banco.Fabrica).FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(ids[0], 3) }, 0, FormaPagamento.Pix));

        var vm = new MaisVendidosViewModel(new RelatorioService(_banco.Fabrica));
        await AteAsync(() => vm.TemPizzas);
        Capturador.Desenhar(() => new NexusLS.App.Views.MaisVendidosView { DataContext = vm }, Path.Combine(saida, "mais-vendidos-um.png"), 1400, 1000);
    }

    [Fact]
    public async Task Gera_o_mais_vendidos_vazio()
    {
        var saida = Saida();
        if (saida is null) return;
        await CadastrarLojaAsync();

        var vm = new MaisVendidosViewModel(new RelatorioService(_banco.Fabrica));
        await AteAsync(() => vm.Resumo.Length > 0);
        Capturador.Desenhar(() => new NexusLS.App.Views.MaisVendidosView { DataContext = vm }, Path.Combine(saida, "mais-vendidos-vazio.png"), 1400, 800);
    }

    // ---------------- Fechamento e PDF do caixa ----------------

    private async Task<DateTime> CenarioCaixaAsync(IReadOnlyList<int> ids, int turnos)
    {
        var hoje = DateTime.Today;
        var agora = hoje.AddDays(-turnos).AddHours(8);
        var caixa = new CaixaService(_banco.Fabrica, () => agora);
        var vendas = new VendaService(_banco.Fabrica, () => agora);
        var formas = new[] { FormaPagamento.Dinheiro, FormaPagamento.Pix, FormaPagamento.CartaoCredito, FormaPagamento.CartaoDebito };
        for (var d = 0; d < turnos; d++)
        {
            agora = hoje.AddDays(-turnos + d).AddHours(8);
            var t = await caixa.AbrirAsync(10000 + d * 500);
            for (var v = 0; v < 4; v++)
            {
                agora = agora.AddMinutes(37);
                var forma = formas[(v + d) % formas.Length];
                var venda = await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(ids[(d + v) % 7], 1 + v % 2) }, 0, forma,
                    forma == FormaPagamento.Dinheiro ? 100000 : null));
                if (v == 3 && d % 3 == 0) await vendas.CancelarAsync(venda.Id, "Cliente desistiu da compra");
            }
            agora = agora.AddMinutes(10);
            await caixa.RegistrarMovimentoAsync(TipoMovimentoCaixa.Reforco, 5000, "Troco para o caixa");
            await caixa.RegistrarMovimentoAsync(TipoMovimentoCaixa.Sangria, 8000, "Levou ao banco");
            if (d % 2 == 0) await caixa.RegistrarMovimentoAsync(TipoMovimentoCaixa.Despesa, 1850, "Café e açúcar para a loja");
            var r = await caixa.ResumoAsync(t.Id);
            agora = agora.AddHours(8);
            var falta = d % 3 == 1 ? 700 : 0;
            await caixa.FecharAsync(t.Id, new ConferenciaCaixa(r.EsperadoDinheiroCentavos - falta, r.EsperadoCartaoCentavos, r.EsperadoPixCentavos,
                falta > 0 ? "Faltou troco, conferir com a funcionária da tarde" : null));
        }
        return hoje;
    }

    [Fact]
    public async Task Gera_o_fechamento_com_o_painel_do_relatorio()
    {
        var saida = Saida();
        if (saida is null) return;
        var ids = await CadastrarLojaAsync();
        await CenarioCaixaAsync(ids, 3);

        var vm = new FechamentoViewModel(new CaixaService(_banco.Fabrica), new ConfiguracaoService(_banco.Fabrica),
            new RelatorioCaixaPeriodoService(_banco.Fabrica));
        await AteAsync(() => vm.Historico.Count > 0);
        Capturador.Desenhar(() => new NexusLS.App.Views.FechamentoView { DataContext = vm }, Path.Combine(saida, "fechamento.png"), 1500, 860);
    }

    [Fact]
    public async Task Gera_o_pdf_do_caixa()
    {
        var saida = Saida();
        if (saida is null) return;
        var ids = await CadastrarLojaAsync();
        var hoje = await CenarioCaixaAsync(ids, 12);
        await new CaixaService(_banco.Fabrica).AbrirAsync(5000);   // um turno aberto para ver o aviso

        var r = await new RelatorioCaixaPeriodoService(_banco.Fabrica).GerarAsync(hoje.AddDays(-12), hoje);
        File.WriteAllBytes(Path.Combine(saida, "caixa-periodo.pdf"), RelatorioCaixaPdf.Gerar(r, "Loja da Maria — Moda & Acessórios"));
        File.WriteAllLines(Path.Combine(saida, "caixa-periodo.txt"), RelatorioCaixaPdf.Linhas(r, "Loja da Maria — Moda & Acessórios"));
    }
}
