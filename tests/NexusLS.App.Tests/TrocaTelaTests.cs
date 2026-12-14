using System.IO;
using Microsoft.EntityFrameworkCore;
using NexusLS.App.ViewModels;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>A tela Trocas (marcar peças, gerar e imprimir o vale) e o vale no pagamento do PDV (F6), tecla por tecla.</summary>
public sealed class TrocaTelaTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "nexusls-troca-" + Guid.NewGuid().ToString("N"));
    private readonly ProdutoService _produtos;
    private readonly VendaService _vendas;
    private readonly TrocaService _trocas;
    private readonly ImpressoraDeMentira _impressora = new();
    private readonly CupomService _cupons;
    private readonly PdvViewModel _pdv;
    private int _boneId;

    public TrocaTelaTests()
    {
        _produtos = new ProdutoService(_banco.Fabrica);
        _vendas = new VendaService(_banco.Fabrica);
        _trocas = new TrocaService(_banco.Fabrica);
        var configuracao = new ConfiguracaoService(_banco.Fabrica);
        _cupons = new CupomService(_banco.Fabrica, configuracao, _impressora);
        var rascunho = new RascunhoService(new RascunhoStore(Path.Combine(_pasta, "rascunho.json")), _banco.Fabrica);
        _pdv = new PdvViewModel(_produtos, _vendas, rascunho, new ClienteService(_banco.Fabrica), _cupons, TimeSpan.Zero) { Trocas = _trocas };
    }

    public void Dispose()
    {
        _banco.Dispose();
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, recursive: true);
    }

    private async Task<Venda> VendaDeDoisBonesAsync()
    {
        _boneId = (await _produtos.CadastrarAsync(new DadosProduto("Boné", "555", 2000, 800, 1), 10)).Id;
        return await _vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(_boneId, 2) }, 0, FormaPagamento.Pix));
    }

    private static async Task AteAsync(Func<bool> condicao, string quando)
    {
        for (var i = 0; i < 300 && !condicao(); i++) await Task.Delay(10);
        Assert.True(condicao(), "Tempo esgotado esperando: " + quando);
    }

    [Fact]
    public async Task Ler_o_cupom_no_PDV_abre_a_troca_e_o_vale_abate_no_produto_novo()
    {
        var venda = await VendaDeDoisBonesAsync();

        _pdv.Busca = $"TROCA{venda.Id}";
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Troca, "janela de troca");

        _pdv.DevolverUmaCommand.Execute(_pdv.LinhasTroca[0]);
        _pdv.MotivosTroca[0].Marcado = true;
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Busca && _pdv.TemValeDaTroca, "vale aguardando");

        _pdv.Busca = "555";
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Tamanho, "tamanho");
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Quantidade, "quantidade");
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Busca, "carrinho");
        _pdv.ProcessarTecla(ComandoTecla.F10);
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        Assert.Contains("Vale-troca", _pdv.ValeTexto);
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Sucesso && !_pdv.TemValeDaTroca, "venda com o vale");

        Assert.Equal(0, Assert.Single(await _trocas.ListarValesAsync()).SaldoCentavos);
    }

    [Fact]
    public async Task F7_depois_da_venda_prepara_o_comprovante_em_PDF_no_WhatsApp()
    {
        var configuracao = new ConfiguracaoService(_banco.Fabrica);
        var gaveta = new NexusLS.Core.Gaveta.GavetaService(Path.Combine(_pasta, "gaveta"));
        var cupons = new CupomService(_banco.Fabrica, configuracao, _impressora, gaveta);
        var rascunho = new RascunhoService(new RascunhoStore(Path.Combine(_pasta, "r7.json")), _banco.Fabrica);
        var pdv = new PdvViewModel(_produtos, _vendas, rascunho, new ClienteService(_banco.Fabrica), cupons, TimeSpan.Zero);
        (string Telefone, string Mensagem, string Anexo)? aberto = null;
        pdv.AbrirWhatsApp = (t, m, a) => aberto = (t, m, a);
        await _produtos.CadastrarAsync(new DadosProduto("Boné", "555", 2000, 800, 1), 10);

        pdv.Busca = "555";
        pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => pdv.Etapa == EtapaPdv.Tamanho, "tamanho");
        pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => pdv.Etapa == EtapaPdv.Quantidade, "quantidade");
        pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => pdv.Etapa == EtapaPdv.Busca, "carrinho");
        pdv.ProcessarTecla(ComandoTecla.F10);
        pdv.ProcessarTecla(ComandoTecla.Enter); pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => pdv.Etapa == EtapaPdv.Sucesso, "venda");

        pdv.ProcessarTecla(ComandoTecla.F7);
        await AteAsync(() => aberto is not null, "WhatsApp");

        Assert.EndsWith(".pdf", aberto!.Value.Anexo);
        Assert.True(File.Exists(aberto.Value.Anexo));
        Assert.Contains("comprovante", aberto.Value.Mensagem);
    }

    [Fact]
    public async Task F9_no_pagamento_divide_em_dinheiro_e_Pix_e_so_finaliza_quando_nao_falta_nada()
    {
        await _produtos.CadastrarAsync(new DadosProduto("Boné", "555", 2000, 800, 1), 10);
        _pdv.Busca = "555";
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Tamanho, "tamanho");
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Quantidade, "quantidade");
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Busca, "carrinho");
        _pdv.ProcessarTecla(ComandoTecla.F10);
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        Assert.Equal(EtapaPdv.Pagamento, _pdv.Etapa);

        _pdv.ProcessarTecla(ComandoTecla.F9);
        Assert.Equal(EtapaPdv.PagamentoDividido, _pdv.Etapa);
        Assert.Equal("R$ 20,00", _pdv.DivididoFaltaTexto);

        _pdv.DivididoValorTexto = "5,00";
        _pdv.ProcessarTecla(ComandoTecla.Enter);                 // lança R$ 5,00 em dinheiro
        Assert.Equal("R$ 15,00", _pdv.DivididoFaltaTexto);
        Assert.Single(_pdv.PartesLancadas);

        _pdv.ProcessarTecla(ComandoTecla.Enter);                 // Pix com o que falta (R$ 15,00)
        Assert.Equal("R$ 0,00", _pdv.DivididoFaltaTexto);
        Assert.True(_pdv.DivididoCompleto);
        Assert.Equal(EtapaPdv.PagamentoDividido, _pdv.Etapa);

        _pdv.ProcessarTecla(ComandoTecla.Enter);                 // finaliza
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Sucesso, "venda");

        var venda = (await _vendas.ListarDoDiaAsync()).Single();
        Assert.True(venda.Dividida);
        Assert.Equal(2, venda.Pagamentos.Count);
        Assert.Contains(venda.Pagamentos, p => p.Forma == FormaPagamento.Dinheiro && p.ValorCentavos == 500);
        Assert.Contains(venda.Pagamentos, p => p.Forma == FormaPagamento.Pix && p.ValorCentavos == 1500);
    }

    private async Task AteOPagamentoComUmBoneAsync()
    {
        await _produtos.CadastrarAsync(new DadosProduto("Boné", "555", 2000, 800, 1), 10);
        _pdv.Busca = "555";
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Tamanho, "tamanho");
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Quantidade, "quantidade");
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Busca, "carrinho");
        _pdv.ProcessarTecla(ComandoTecla.F10);
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        Assert.Equal(EtapaPdv.Pagamento, _pdv.Etapa);
    }

    [Fact]
    public async Task Pix_automatico_no_pagamento_dividido_cobra_so_o_valor_da_parte_Pix()
    {
        await AteOPagamentoComUmBoneAsync();
        var cobrancas = new List<long>();
        var repo = new NexusLS.Core.Pagamentos.RepositorioPixSqlite(_banco.Fabrica);
        _pdv.Pix = new NexusLS.Core.Pagamentos.ServicoPix(Array.Empty<NexusLS.Core.Pagamentos.IGatewayPix>(), repo);
        _pdv.PixAutomaticoAtivo = () => true;
        _pdv.CobrarPix = (chave, valor) => { cobrancas.Add(valor); return Task.FromResult(true); };

        _pdv.ProcessarTecla(ComandoTecla.F9);
        _pdv.DivididoValorTexto = "5,00";
        _pdv.ProcessarTecla(ComandoTecla.Enter);                 // R$ 5,00 em dinheiro
        _pdv.ProcessarTecla(ComandoTecla.Enter);                 // Pix com o que falta (R$ 15,00)
        _pdv.ProcessarTecla(ComandoTecla.Enter);                 // finaliza
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Sucesso, "venda");

        Assert.Equal(new long[] { 1500 }, cobrancas);            // o gateway cobrou só a parte Pix
        Assert.True((await _vendas.ListarDoDiaAsync()).Single().Dividida);
    }

    [Fact]
    public async Task Vale_aplicado_antes_do_F9_paga_a_parte_dele_e_so_o_resto_e_dividido()
    {
        var original = await VendaDeDoisBonesAsync();            // 2 bonés de 20,00 pagos no Pix
        var vale = (await _trocas.DevolverAsync(original.Id, new[] { new ItemADevolver(original.Itens[0].Id, 1) }, "Troca")).Vale!;
        await _produtos.CadastrarAsync(new DadosProduto("Camisa", "777", 5000, 2000, 1), 10);   // 50,00: o vale de 20,00 paga uma parte

        _pdv.Busca = "777";
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Tamanho, "tamanho");
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Quantidade, "quantidade");
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Busca, "carrinho");
        _pdv.ProcessarTecla(ComandoTecla.F10);
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        _pdv.PedirCodigoVale = () => vale.Codigo;
        _pdv.ProcessarTecla(ComandoTecla.F6);
        await AteAsync(() => _pdv.ValeTexto.Contains("Vale-troca"), "vale aplicado");

        _pdv.ProcessarTecla(ComandoTecla.F9);
        Assert.Equal(EtapaPdv.PagamentoDividido, _pdv.Etapa);
        Assert.Equal("R$ 30,00", _pdv.DivididoFaltaTexto);       // 50,00 menos os 20,00 do vale
        Assert.Contains("já paga", _pdv.DivididoValeTexto);
        if (Environment.GetEnvironmentVariable("NEXUSLS_PRINTS") is { Length: > 0 } pasta)   // só desenha quando pedido
        {
            Directory.CreateDirectory(pasta);
            Capturador.Salvar(_pdv, Path.Combine(pasta, "dividido-com-vale.png"));
        }

        _pdv.DivididoValorTexto = "10,00";
        _pdv.ProcessarTecla(ComandoTecla.Enter);                 // R$ 10,00 em dinheiro
        _pdv.ProcessarTecla(ComandoTecla.Enter);                 // Pix com o que falta (R$ 20,00)
        Assert.True(_pdv.DivididoCompleto);
        _pdv.ProcessarTecla(ComandoTecla.Enter);                 // finaliza
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Sucesso, "venda");

        var nova = (await _vendas.ListarDoDiaAsync()).Single(v => v.Id != original.Id);
        Assert.True(nova.Dividida);
        Assert.Equal(5000, nova.TotalCentavos);
        Assert.Equal(2000, nova.ValeTrocaCentavos);
        Assert.Equal(3000, nova.Pagamentos.Sum(x => x.ValorCentavos));
        Assert.Equal(0, Assert.Single(await _trocas.ListarValesAsync()).SaldoCentavos);
    }

    [Fact]
    public async Task Pix_automatico_no_dividido_que_nao_confirma_nao_grava_a_venda()
    {
        await AteOPagamentoComUmBoneAsync();
        var repo = new NexusLS.Core.Pagamentos.RepositorioPixSqlite(_banco.Fabrica);
        _pdv.Pix = new NexusLS.Core.Pagamentos.ServicoPix(Array.Empty<NexusLS.Core.Pagamentos.IGatewayPix>(), repo);
        _pdv.PixAutomaticoAtivo = () => true;
        _pdv.CobrarPix = (chave, valor) => Task.FromResult(false);

        _pdv.ProcessarTecla(ComandoTecla.F9);
        _pdv.DivididoValorTexto = "5,00";
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Mensagem.Contains("Pix não confirmado"), "aviso de Pix não confirmado");

        Assert.Equal(EtapaPdv.PagamentoDividido, _pdv.Etapa);
        Assert.Empty(await _vendas.ListarDoDiaAsync());
    }

    [Fact]
    public async Task F9_com_a_prazo_sem_cliente_nao_deixa_lancar_e_Esc_volta_ao_pagamento()
    {
        await _produtos.CadastrarAsync(new DadosProduto("Boné", "555", 2000, 800, 1), 10);
        _pdv.Busca = "555";
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Tamanho, "tamanho");
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Quantidade, "quantidade");
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Busca, "carrinho");
        _pdv.ProcessarTecla(ComandoTecla.F10);
        _pdv.ProcessarTecla(ComandoTecla.Enter);

        _pdv.ProcessarTecla(ComandoTecla.F9);
        // dinheiro → Pix → débito → crédito → a prazo
        for (var i = 0; i < 4; i++) _pdv.ProcessarTecla(ComandoTecla.Direita);
        _pdv.DivididoValorTexto = "5,00";
        _pdv.ProcessarTecla(ComandoTecla.Enter);

        Assert.Contains("cliente", _pdv.Mensagem, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_pdv.PartesLancadas);

        _pdv.ProcessarTecla(ComandoTecla.Esc);
        Assert.Equal(EtapaPdv.Pagamento, _pdv.Etapa);
    }

    [Fact]
    public async Task Peca_com_defeito_nao_volta_ao_estoque_ganha_etiqueta_e_pode_ser_consertada()
    {
        var venda = await VendaDeDoisBonesAsync();
        var antes = (await _produtos.BuscarAsync("555")).Single().EstoqueAtual;

        _pdv.Busca = $"TROCA{venda.Id}";
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Troca, "janela de troca");
        _pdv.DevolverUmaCommand.Execute(_pdv.LinhasTroca[0]);
        _pdv.MotivosTroca.Single(m => m.EhDefeito).Marcado = true;
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        Assert.Contains("qual é o defeito", _pdv.Mensagem);       // sem descrição não registra

        _pdv.TrocaDetalhe = "costura aberta na aba";
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _impressora.Impressos.Any(x => x.Contains("PEÇA COM DEFEITO")), "etiqueta");

        Assert.Equal(antes, (await _produtos.BuscarAsync("555")).Single().EstoqueAtual);
        var peca = Assert.Single(await _trocas.ListarDefeitosAsync(soAguardando: true));
        Assert.Equal("costura aberta na aba", peca.Defeito);
        Assert.Contains("costura aberta na aba", _impressora.Impressos.Last());

        var vm = new TrocasViewModel(_trocas, _cupons);
        await vm.Carregamento;
        Assert.Equal("Com defeito (1)", vm.TituloDefeitos);
        vm.FiltroCupom = TrocaService.CodigoDeDefeito(peca.Id);      // o leitor lê a etiqueta
        await vm.PesquisarVendasCommand.ExecuteAsync(null);
        Assert.Equal(3, vm.Aba);
        Assert.Equal(peca.Id, vm.DefeitoSelecionado!.Peca.Id);

        await vm.DefeitoConsertadoCommand.ExecuteAsync(null);
        Assert.Equal(antes + 1, (await _produtos.BuscarAsync("555")).Single().EstoqueAtual);
        Assert.Empty(await _trocas.ListarDefeitosAsync(soAguardando: true));

        var troca = Assert.Single(await _trocas.ListarDevolucoesAsync(DateTime.Today.AddDays(-1), DateTime.Today));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => _trocas.CancelarDevolucaoAsync(troca.Id, "engano"));
    }

    [Fact]
    public async Task Troca_imprime_o_comprovante_e_ele_pode_ser_reimpresso_ou_dispensado()
    {
        var venda = await VendaDeDoisBonesAsync();

        _pdv.Busca = $"TROCA{venda.Id}";
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Troca, "janela de troca");
        _pdv.DevolverUmaCommand.Execute(_pdv.LinhasTroca[0]);
        _pdv.MotivosTroca[0].Marcado = true;
        _pdv.ProcessarTecla(ComandoTecla.Enter);     // leva outro produto: não sai vale, mas sai o comprovante
        await AteAsync(() => _impressora.Impressos.Any(x => x.Contains("COMPROVANTE DE TROCA")), "comprovante");

        var papel = _impressora.Impressos.Last();
        Assert.Contains($"Venda / Pedido: #{venda.Id}", papel);
        Assert.Contains("1 x Boné", papel);
        Assert.Contains("Motivo: Tamanho", papel);
        Assert.Contains("Assinatura do cliente", papel);

        var vm = new TrocasViewModel(_trocas, _cupons);
        await vm.Carregamento;
        vm.DevolucaoSelecionada = vm.Devolucoes.Single();
        await vm.ReimprimirComprovanteCommand.ExecuteAsync(null);
        Assert.Equal(papel, _impressora.Impressos.Last());

        var antes = _impressora.Impressos.Count(x => x.Contains("COMPROVANTE DE TROCA"));
        vm.NumeroVendaTexto = venda.Id.ToString();
        await vm.BuscarVendaCommand.ExecuteAsync(null);
        vm.Linhas[0].QuantidadeTexto = "1";
        vm.Motivo = "não gostou";
        vm.ImprimirComprovante = false;
        await vm.GerarValeCommand.ExecuteAsync(null);
        Assert.Equal(2, (await _trocas.ListarDevolucoesAsync(DateTime.Today.AddDays(-1), DateTime.Today)).Count);
        Assert.Equal(antes, _impressora.Impressos.Count(x => x.Contains("COMPROVANTE DE TROCA")));
    }

    [Fact]
    public async Task Busca_por_palavras_ignora_ordem_e_acentos()
    {
        await _produtos.CadastrarAsync(new DadosProduto("CALÇA SKINNY JEANS", "900", 2000, 800, 1), 1);

        Assert.Single(await _produtos.BuscarAsync("jeans calca"));
        Assert.Empty(await _produtos.BuscarAsync("jeans bermuda"));
    }

    [Fact]
    public async Task Tela_de_troca_marca_a_peca_gera_e_imprime_o_vale()
    {
        var venda = await VendaDeDoisBonesAsync();
        var vm = new TrocasViewModel(_trocas, _cupons);
        await vm.Carregamento;

        Assert.Equal(venda.Id, Assert.Single(vm.Vendas).VendaId); // a lista já nasce com as vendas feitas
        vm.VendaSelecionada = vm.Vendas[0];
        DetalheVenda? visto = null;
        vm.MostrarDetalhe = d => { visto = d; return true; }; // o operador abre a venda e clica em "Fazer a troca"
        await vm.AbrirVendaCommand.ExecuteAsync(null);
        Assert.Equal(venda.Id, visto!.VendaId);
        var linha = Assert.Single(vm.Linhas);
        linha.QuantidadeTexto = "1";
        Assert.Contains("R$ 20,00", vm.TotalTrocaTexto.Replace(' ', ' '));

        linha.QuantidadeTexto = "3"; // mais do que foi vendido
        await vm.GerarValeCommand.ExecuteAsync(null);
        Assert.True(vm.MensagemEhErro);

        linha.QuantidadeTexto = "1";
        vm.Motivo = "Cor errada";
        await vm.GerarValeCommand.ExecuteAsync(null);

        Assert.False(vm.MensagemEhErro, vm.Mensagem);
        Assert.NotNull(vm.UltimoValeCodigo);
        Assert.Contains(_impressora.Impressos, x => x.Contains("VALE-TROCA") && x.Contains(vm.UltimoValeCodigo!));
        Assert.Contains(vm.UltimoValeCodigo!, _impressora.Impressos.Last()); // o comprovante também cita o vale
        Assert.Single(vm.Devolucoes);
        Assert.Equal(2000, Assert.Single(vm.Vales).SaldoCentavos);
    }

    /// <summary>Como na web: clicar na venda já abre a troca, e o seletor de tamanho troca pelo mesmo modelo sem vale.</summary>
    [Fact]
    public async Task Clicar_na_venda_abre_a_troca_e_trocar_o_tamanho_sai_sem_vale()
    {
        var camisa = await _produtos.CadastrarAsync(new DadosProduto("Camisa", "CAM", 5000, 2000, 0));
        await _produtos.AdicionarGradeAsync(camisa.Id, new[] { "P", "M" });
        var estoque = new EstoqueService(_banco.Fabrica);
        await estoque.AjustarAsync(camisa.Id, TipoMovimentacao.Entrada, 5, "Inicial", "P");
        await estoque.AjustarAsync(camisa.Id, TipoMovimentacao.Entrada, 5, "Inicial", "M");
        var venda = await _vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(camisa.Id, 1, "P") }, 0, FormaPagamento.Pix));

        var vm = new TrocasViewModel(_trocas, _cupons);
        await vm.Carregamento;
        Assert.Equal("—", vm.Vendas[0].ClienteTexto);
        vm.VendaSelecionada = vm.Vendas[0];
        for (var i = 0; i < 300 && vm.Linhas.Count == 0; i++) await Task.Delay(10);

        Assert.Equal(venda.Id, vm.Venda!.VendaId);
        Assert.StartsWith(venda.DataHora.ToString("dd/MM/yyyy") + " · Consumidor final · ", vm.VendaResumo);
        var linha = Assert.Single(vm.Linhas);
        Assert.True(linha.TemTamanhos);
        Assert.Equal("Camisa", linha.NomePeca);
        Assert.Equal("—", linha.ValorTexto);

        linha.QuantidadeTexto = "1";
        Assert.Equal("Vale: R$ 50,00", vm.TotalTrocaTexto.Replace(' ', ' '));
        linha.TamanhoNovo = "M";
        Assert.True(linha.TrocaDeTamanho);
        Assert.Equal("Troca de tamanho: sem vale", vm.TotalTrocaTexto);
        Assert.Equal("Registrar troca de tamanho", vm.BotaoRegistrarTexto);

        vm.Motivo = "Ficou pequena";
        await vm.GerarValeCommand.ExecuteAsync(null);
        Assert.False(vm.MensagemEhErro, vm.Mensagem);
        Assert.Null(vm.UltimoValeCodigo);
        Assert.Equal("M", (await _trocas.VendaParaTrocaAsync(venda.Id)).Itens.Single().Tamanho);
    }

    /// <summary>Desenha a tela Trocas (só com NEXUSLS_PRINTS): pega erro de XAML que só aparece ao abrir a tela.</summary>
    [Fact]
    public async Task Gera_a_tela_de_trocas()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);

        var venda = await VendaDeDoisBonesAsync();
        await _trocas.DevolverAsync(venda.Id, new[] { new ItemADevolver(venda.Itens.Single().Id, 1) }, "Cor errada");
        var vm = new TrocasViewModel(_trocas, _cupons);
        await vm.Carregamento;
        vm.VendaSelecionada = vm.Vendas[0];
        vm.MostrarDetalhe = _ => true;
        await vm.AbrirVendaCommand.ExecuteAsync(null);
        vm.Linhas.Single().QuantidadeTexto = "1";
        vm.Motivo = "Tamanho errado";
        Capturador.Desenhar(() => new NexusLS.App.Views.TrocasView { DataContext = vm }, Path.Combine(saida, "trocas.png"), 1400, 820);
        Assert.True(File.Exists(Path.Combine(saida, "trocas.png")));

        var detalhe = await _trocas.DetalharVendaAsync(venda.Id);
        Capturador.DesenharJanela(() => new NexusLS.App.Views.VendaDetalheWindow(detalhe), Path.Combine(saida, "venda-detalhe.png"), 860, 640);
    }

    [Fact]
    public async Task Filtros_da_lista_e_venda_cancelada_nao_inicia_troca()
    {
        var venda = await VendaDeDoisBonesAsync();
        var outra = await _vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(_boneId, 1) }, 0, FormaPagamento.Dinheiro, ValorRecebidoCentavos: 5000));
        await _vendas.CancelarAsync(outra.Id, "Desistiu");
        var vm = new TrocasViewModel(_trocas, _cupons);
        await vm.Carregamento;
        Assert.Equal(new[] { outra.Id, venda.Id }, vm.Vendas.Select(v => v.VendaId));
        Assert.Equal("Cancelada", vm.Vendas[0].SituacaoTexto);

        vm.FiltroForma = vm.FormasFiltro.Single(f => f.Forma == FormaPagamento.Pix);
        await vm.PesquisarVendasCommand.ExecuteAsync(null);
        Assert.Equal(venda.Id, Assert.Single(vm.Vendas).VendaId);

        await vm.LimparFiltrosCommand.ExecuteAsync(null);
        vm.FiltroCupom = "#" + outra.Id;
        await vm.PesquisarVendasCommand.ExecuteAsync(null);
        Assert.Equal(outra.Id, Assert.Single(vm.Vendas).VendaId);

        vm.VendaSelecionada = vm.Vendas[0];
        DetalheVenda? visto = null;
        vm.MostrarDetalhe = d => { visto = d; return d.PodeTrocar; }; // o botão "Fazer a troca" fica desligado
        await vm.AbrirVendaCommand.ExecuteAsync(null);
        Assert.False(visto!.PodeTrocar);
        Assert.False(vm.TemVenda);

        vm.FiltroCupom = "abc";
        await vm.PesquisarVendasCommand.ExecuteAsync(null);
        Assert.True(vm.MensagemEhErro);
    }

    [Fact]
    public async Task F6_no_pagamento_aplica_o_vale_e_a_venda_sai_paga_com_ele()
    {
        var venda = await VendaDeDoisBonesAsync();
        var vale = (await _trocas.DevolverAsync(venda.Id, new[] { new ItemADevolver(venda.Itens.Single().Id, 1) }, "Troca")).Vale!;
        _pdv.PedirCodigoVale = () => vale.Codigo;

        // um boné (20,00) pago com o vale de 20,00
        _pdv.Busca = "Boné";
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Tamanho, "tamanho");
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        Assert.Equal(EtapaPdv.Busca, _pdv.Etapa);
        _pdv.ProcessarTecla(ComandoTecla.Enter); // desconto
        _pdv.ProcessarTecla(ComandoTecla.Enter); // pagamento
        Assert.Equal(EtapaPdv.Pagamento, _pdv.Etapa);
        Assert.True(_pdv.AceitaVale);

        _pdv.ProcessarTecla(ComandoTecla.F6);
        await AteAsync(() => _pdv.ValeTexto.Length > 0, "vale aplicado");
        Assert.Equal("R$ 0,00", _pdv.TotalFinalTexto.Replace(' ', ' '));

        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Sucesso, "sucesso");

        await using var db = _banco.CriarContexto();
        var nova = db.Vendas.OrderBy(v => v.Id).Last();
        Assert.Equal(FormaPagamento.ValeTroca, nova.FormaPagamento);
        Assert.Equal(2000, nova.ValeTrocaCentavos);
        Assert.Equal(0, (await _trocas.ConsultarValeAsync(vale.Codigo))!.SaldoCentavos);
    }

    [Fact]
    public async Task F6_de_novo_tira_o_vale_e_vale_que_nao_existe_avisa()
    {
        var venda = await VendaDeDoisBonesAsync();
        var vale = (await _trocas.DevolverAsync(venda.Id, new[] { new ItemADevolver(venda.Itens.Single().Id, 1) }, "Troca")).Vale!;

        _pdv.Busca = "Boné";
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        await AteAsync(() => _pdv.Etapa == EtapaPdv.Tamanho, "tamanho");
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        _pdv.ProcessarTecla(ComandoTecla.Cima);  // 2 bonés = 40,00
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        _pdv.ProcessarTecla(ComandoTecla.Enter);
        Assert.Equal(EtapaPdv.Pagamento, _pdv.Etapa);

        _pdv.PedirCodigoVale = () => "VTNAOEXISTE";
        _pdv.ProcessarTecla(ComandoTecla.F6);
        await AteAsync(() => _pdv.MensagemEhErro, "erro do vale");
        Assert.Equal("", _pdv.ValeTexto);

        _pdv.PedirCodigoVale = () => vale.Codigo;
        _pdv.ProcessarTecla(ComandoTecla.F6);
        await AteAsync(() => _pdv.ValeTexto.Length > 0, "vale aplicado");
        Assert.Equal("R$ 20,00", _pdv.TotalFinalTexto.Replace(' ', ' ')); // 40 - 20
        Assert.Equal("20,00", _pdv.ValorRecebidoTexto);

        _pdv.ProcessarTecla(ComandoTecla.F6);
        await AteAsync(() => _pdv.ValeTexto.Length == 0, "vale retirado");
        Assert.Equal("R$ 40,00", _pdv.TotalFinalTexto.Replace(' ', ' '));
    }
}
