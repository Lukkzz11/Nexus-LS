using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Importacao.Erp;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Core.Sincronizacao;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>
/// Dois "PCs" (dois bancos separados) ligados por um Firestore simulado em memória: vende num, o outro tem que receber.
/// Nenhuma rede, nenhum Firebase real.
/// </summary>
public class DoisPcsViaFirebaseTests
{
    private const string Empresa = "empresa-teste";

    private static ConfiguracaoErp Config() => new() { ProjectId = "projeto-teste", ApiKey = "x", EmpresaId = Empresa, GravacaoAtivada = true };

    private static Task VenderAsync(BancoDeTeste banco, int produtoId, int qtd)
        => new VendaService(banco.Fabrica).FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(produtoId, qtd, "Sem tamanho") }, 0, FormaPagamento.Pix));

    [Fact]
    public async Task Vende_no_pc_da_loja_e_o_outro_pc_recebe_sem_repetir()
    {
        var nuvem = new FirestoreSimulado();
        using var loja = new BancoDeTeste();
        using var casa = new BancoDeTeste();

        var p = await new ProdutoService(loja.Fabrica).CadastrarAsync(new DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "REF1"), 10);
        await VenderAsync(loja, p.Id, 2);

        var envio = await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(1, envio.Vendas);

        var r1 = await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();
        Assert.True(r1.Novos > 0);
        await using (var db = casa.CriarContexto())
        {
            Assert.Equal(1, await db.Vendas.CountAsync());
            Assert.Equal(8, (await db.Produtos.SingleAsync(x => x.Nome == "Camisa")).EstoqueAtual);
        }

        await VenderAsync(loja, p.Id, 1);
        await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();
        await using (var db = casa.CriarContexto())
        {
            Assert.Equal(2, await db.Vendas.CountAsync());
            Assert.Equal(7, (await db.Produtos.SingleAsync(x => x.Nome == "Camisa")).EstoqueAtual);
        }

        // A casa também envia: o que veio da loja não pode voltar à nuvem como novo.
        var docsAntes = nuvem.Docs.Count;
        await new EnviadorErp(casa.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(docsAntes, nuvem.Docs.Count);

        // E a loja, ao receber de volta, não duplica nada.
        await new ImportadorErp(loja.Fabrica, nuvem).ImportarAsync();
        await using (var db = loja.CriarContexto())
        {
            Assert.Equal(2, await db.Vendas.CountAsync());
            Assert.Equal(1, await db.Produtos.CountAsync(x => x.Nome == "Camisa"));
            Assert.Equal(7, (await db.Produtos.SingleAsync(x => x.Nome == "Camisa")).EstoqueAtual);
        }
    }

    [Fact]
    public async Task Cancelar_a_venda_na_loja_cancela_na_casa_e_o_estoque_volta_uma_vez_so()
    {
        var nuvem = new FirestoreSimulado();
        using var loja = new BancoDeTeste();
        using var casa = new BancoDeTeste();
        var p = await new ProdutoService(loja.Fabrica).CadastrarAsync(new DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "REF1"), 10);
        await VenderAsync(loja, p.Id, 2);
        await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();   // a casa já tem a venda (estoque 8)
        await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();   // 1o envio depois da venda: só marca a base

        var venda = await new VendaService(loja.Fabrica).CancelarAsync(1, "cliente desistiu", canceladoPor: "Ana");
        var envio = await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(1, envio.Cancelamentos);
        Assert.Empty(envio.Falhas);

        // repetir o envio não cancela (nem devolve estoque) de novo
        var docsAntes = nuvem.Docs.Count;
        var outro = await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(0, outro.Cancelamentos);
        Assert.Equal(docsAntes, nuvem.Docs.Count);
        Assert.Equal(10, nuvem.Docs[$"empresas/{Empresa}/produtos/" + nuvem.Docs.Keys.First(k => k.Contains("/produtos/")).Split('/')[^1]]["estoqueTotal"]!.GetValue<double>());

        await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();
        await using (var db = casa.CriarContexto())
        {
            var v = await db.Vendas.SingleAsync();
            Assert.True(v.Cancelada);
            Assert.Equal("cliente desistiu", v.MotivoCancelamento);
            Assert.Equal("Ana", v.CanceladoPor);
            Assert.Equal(10, (await db.Produtos.SingleAsync(x => x.Nome == "Camisa")).EstoqueAtual);
        }
        // a casa não devolve o cancelamento à nuvem (senão o estoque subiria duas vezes)
        var casaEnvia = await new EnviadorErp(casa.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(0, casaEnvia.Cancelamentos);
        Assert.Equal(docsAntes, nuvem.Docs.Count);
    }

    [Fact]
    public async Task Cancelar_na_casa_uma_venda_que_veio_da_loja_cancela_na_loja_tambem()
    {
        var nuvem = new FirestoreSimulado();
        using var loja = new BancoDeTeste();
        using var casa = new BancoDeTeste();
        var p = await new ProdutoService(loja.Fabrica).CadastrarAsync(new DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "REF1"), 10);
        await VenderAsync(loja, p.Id, 2);
        await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();
        await new EnviadorErp(casa.Fabrica, Config(), nuvem).EnviarAsync();   // base

        await new VendaService(casa.Fabrica).CancelarAsync(1, "troquei de ideia");
        var envio = await new EnviadorErp(casa.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(1, envio.Cancelamentos);

        await new ImportadorErp(loja.Fabrica, nuvem).ImportarAsync();
        await using (var db = loja.CriarContexto())
        {
            Assert.True((await db.Vendas.SingleAsync()).Cancelada);
            Assert.Equal(10, (await db.Produtos.SingleAsync(x => x.Nome == "Camisa")).EstoqueAtual);
        }
        // a loja não manda de volta o cancelamento que acabou de receber
        var docsAntes = nuvem.Docs.Count;
        Assert.Equal(0, (await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync()).Cancelamentos);
        Assert.Equal(docsAntes, nuvem.Docs.Count);
    }

    [Fact]
    public async Task Venda_cancelada_antes_de_subir_nao_vai_para_a_nuvem()
    {
        var nuvem = new FirestoreSimulado();
        using var loja = new BancoDeTeste();
        var p = await new ProdutoService(loja.Fabrica).CadastrarAsync(new DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "REF1"), 10);
        await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();   // produto sobe, base
        await VenderAsync(loja, p.Id, 1);
        await new VendaService(loja.Fabrica).CancelarAsync(1, "errei o produto");
        var envio = await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(0, envio.Vendas);
        Assert.Equal(0, envio.Cancelamentos);
        Assert.DoesNotContain(nuvem.Docs.Keys, k => k.Contains("/vendas/"));
    }

    [Fact]
    public async Task Por_padrao_o_pc_nao_fica_vigiando_a_nuvem()
    {
        var nuvem = new FirestoreSimulado();
        using var casa = new BancoDeTeste();
        await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();
        var agora = new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);
        var auto = new ImportacaoErpAutomatica(() => Config(), _ => Task.FromResult<ImportadorErp?>(new ImportadorErp(casa.Fabrica, nuvem)), _ => Task.FromResult(true), () => agora);
        nuvem.Consultas.Clear();
        Assert.Null(await auto.TentarAsync());
        agora = agora.AddMinutes(30);
        Assert.Null(await auto.TentarAsync());
        Assert.Empty(nuvem.Consultas); // nenhuma leitura gasta
    }

    [Fact]
    public async Task Sincronizar_a_pedido_envia_o_daqui_e_traz_o_de_la_e_anota_o_resultado()
    {
        var nuvem = new FirestoreSimulado();
        using var loja = new BancoDeTeste();
        using var casa = new BancoDeTeste();
        var p = await new ProdutoService(loja.Fabrica).CadastrarAsync(new DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "REF1"), 10);
        await VenderAsync(loja, p.Id, 1);
        await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();   // ponto de partida da casa (nuvem ainda vazia)

        var cfg = Config();
        Sincronizador Montar(BancoDeTeste b)
        {
            var envio = new EnvioErpAutomatico(() => cfg, _ => Task.FromResult<EnviadorErp?>(new EnviadorErp(b.Fabrica, cfg, nuvem)), () => 1);
            var busca = new ImportacaoErpAutomatica(() => cfg, _ => Task.FromResult<ImportadorErp?>(new ImportadorErp(b.Fabrica, nuvem)), _ => Task.FromResult(true));
            return new Sincronizador(new SincronizadorNuvem(() => cfg, _ => Task.FromResult<EnviadorErp?>(new EnviadorErp(b.Fabrica, cfg, nuvem)),
                _ => Task.FromResult<ImportadorErp?>(new ImportadorErp(b.Fabrica, nuvem)), _ => Task.FromResult(true), envio, busca), envio, busca);
        }

        var da_loja = Montar(loja);
        var r1 = await da_loja.Nuvem.SincronizarAsync();
        Assert.False(r1.Falhou);
        Assert.True(r1.Enviados >= 2);                       // produto + venda
        Assert.NotNull(da_loja.Envio.UltimaEm);

        var da_casa = Montar(casa);
        var r2 = await da_casa.Nuvem.SincronizarAsync();
        Assert.False(r2.Falhou);
        Assert.True(r2.Recebidos > 0);
        Assert.NotNull(da_casa.Busca.UltimaEm);
        await using (var db = casa.CriarContexto())
        {
            Assert.Equal(1, await db.Vendas.CountAsync());
            Assert.Equal(9, (await db.Produtos.SingleAsync(x => x.Nome == "Camisa")).EstoqueAtual);
        }

        // sem login: avisa e anota o motivo, sem estourar
        var semLogin = new SincronizadorNuvem(() => cfg, _ => Task.FromResult<EnviadorErp?>(null),
            _ => Task.FromResult<ImportadorErp?>(null), _ => Task.FromResult(true), da_casa.Envio, da_casa.Busca);
        var r3 = await semLogin.SincronizarAsync();
        Assert.True(r3.Falhou);
        Assert.Contains("login", r3.Texto);
        Assert.True(da_casa.Busca.UltimaFalhou);
    }

    private sealed record Sincronizador(SincronizadorNuvem Nuvem, EnvioErpAutomatico Envio, ImportacaoErpAutomatica Busca);

    [Fact]
    public async Task Firebase_recusa_a_gravacao_nada_se_perde_e_depois_que_libera_sobe_uma_vez_so()
    {
        var nuvem = new FirestoreSimulado();
        using var loja = new BancoDeTeste();
        var p = await new ProdutoService(loja.Fabrica).CadastrarAsync(new DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "REF1"), 10);
        await VenderAsync(loja, p.Id, 1);
        await VenderAsync(loja, p.Id, 2);

        nuvem.FalhaNaGravacao = _ => new FalhaDestinoException("permission-denied: regras de seguranca do Firebase", GravidadeFalha.Interrompe);
        await Assert.ThrowsAsync<FalhaDestinoException>(() => new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync());
        Assert.Empty(nuvem.Docs); // nada gravado

        nuvem.FalhaNaGravacao = null; // alguém liberou as regras
        var r = await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(2, r.Vendas);
        Assert.Equal(2, nuvem.Docs.Keys.Count(k => k.Contains("/vendas/")));
        Assert.Equal(7, nuvem.Docs.Single(k => k.Key.Contains("/produtos/")).Value["estoqueTotal"]!.GetValue<double>());

        var depois = nuvem.Docs.Count;
        var r2 = await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync(); // de novo: nada novo
        Assert.Equal(0, r2.Vendas);
        Assert.Equal(depois, nuvem.Docs.Count);
        Assert.Equal(7, nuvem.Docs.Single(k => k.Key.Contains("/produtos/")).Value["estoqueTotal"]!.GetValue<double>());
    }

    [Fact]
    public async Task Internet_cai_no_meio_do_envio_e_ao_voltar_continua_sem_duplicar()
    {
        var nuvem = new FirestoreSimulado();
        using var loja = new BancoDeTeste();
        using var casa = new BancoDeTeste();
        var p = await new ProdutoService(loja.Fabrica).CadastrarAsync(new DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "REF1"), 10);
        for (var i = 0; i < 3; i++) await VenderAsync(loja, p.Id, 1);

        var vendasGravadas = 0;
        nuvem.FalhaNaGravacao = docs =>
        {
            if (!docs.Any(d => d.Caminho.Contains("/vendas/"))) return null;
            return ++vendasGravadas == 2 ? new FalhaDestinoException("sem internet", GravidadeFalha.Interrompe) : null; // cai na 2a venda
        };
        var r1 = await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(1, r1.Vendas); // so a primeira subiu

        nuvem.FalhaNaGravacao = null; // internet voltou
        var r2 = await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(2, r2.Vendas); // as outras duas, sem repetir a primeira
        Assert.Equal(3, nuvem.Docs.Keys.Count(k => k.Contains("/vendas/")));
        Assert.Equal(7, nuvem.Docs.Single(k => k.Key.Contains("/produtos/")).Value["estoqueTotal"]!.GetValue<double>());

        // A casa tambem perde a internet no meio da busca e depois conclui, sem faltar nem repetir nada.
        nuvem.FalhaNaLeitura = col => col == "vendas" ? new FalhaDestinoException("sem internet", GravidadeFalha.Interrompe) : null;
        await Assert.ThrowsAsync<FalhaDestinoException>(() => new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync());
        nuvem.FalhaNaLeitura = null;
        await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();
        await using var db = casa.CriarContexto();
        Assert.Equal(3, await db.Vendas.CountAsync());
        Assert.Equal(1, await db.Produtos.CountAsync(x => x.Nome == "Camisa"));
        Assert.Equal(7, (await db.Produtos.SingleAsync(x => x.Nome == "Camisa")).EstoqueAtual);
    }

    [Fact]
    public async Task Dois_pcs_vendem_o_mesmo_produto_ao_mesmo_tempo_e_o_estoque_fecha()
    {
        var nuvem = new FirestoreSimulado();
        using var loja = new BancoDeTeste();
        using var casa = new BancoDeTeste();
        var p = await new ProdutoService(loja.Fabrica).CadastrarAsync(new DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "REF1"), 10);
        await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync(); // produto sobe
        await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();       // casa recebe o produto
        int idCasa;
        await using (var db = casa.CriarContexto()) idCasa = (await db.Produtos.SingleAsync(x => x.Nome == "Camisa")).Id;

        // Sem se falarem (os dois "offline"): cada um vende uma peca.
        await VenderAsync(loja, p.Id, 1);
        await VenderAsync(casa, idCasa, 1);

        // Voltam a conversar: os dois enviam, depois os dois recebem.
        await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        await new EnviadorErp(casa.Fabrica, Config(), nuvem).EnviarAsync();
        await new ImportadorErp(loja.Fabrica, nuvem).ImportarAsync();
        await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();

        Assert.Equal(8, nuvem.Docs.Single(k => k.Key.Contains("/produtos/")).Value["estoqueTotal"]!.GetValue<double>());
        foreach (var banco in new[] { loja, casa })
        {
            await using var db = banco.CriarContexto();
            Assert.Equal(2, await db.Vendas.CountAsync());
            Assert.Equal(8, (await db.Produtos.SingleAsync(x => x.Nome == "Camisa")).EstoqueAtual);
        }

        // E mais uma rodada completa nao muda nada.
        await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        await new EnviadorErp(casa.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(8, nuvem.Docs.Single(k => k.Key.Contains("/produtos/")).Value["estoqueTotal"]!.GetValue<double>());
    }

    [Fact]
    public async Task Busca_automatica_gasta_pouco_so_o_essencial_a_cada_minuto_e_tudo_de_10_em_10()
    {
        var nuvem = new FirestoreSimulado();
        using var casa = new BancoDeTeste();
        await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync(); // a importação manual que dá o ponto de partida

        var agora = new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);
        var cfg = Config();
        cfg.BuscarSozinho = true; // este teste é do modo antigo (vigiar de minuto em minuto)
        var auto = new ImportacaoErpAutomatica(() => cfg, _ => Task.FromResult<ImportadorErp?>(new ImportadorErp(casa.Fabrica, nuvem)), _ => Task.FromResult(true), () => agora);

        async Task<List<string>> UmMinutoAsync()
        {
            nuvem.Consultas.Clear();
            agora = agora.AddSeconds(61);
            await auto.TentarAsync();
            return nuvem.Consultas.ToList();
        }

        var primeira = await UmMinutoAsync();          // a primeira vez traz tudo
        Assert.Contains("caixa_turnos", primeira);
        var essencial = await UmMinutoAsync();         // depois, só o essencial
        Assert.DoesNotContain("caixa_turnos", essencial);
        Assert.DoesNotContain("pedidos", essencial);
        Assert.True(essencial.Count <= 4, $"consultas por minuto: {essencial.Count} ({string.Join(",", essencial)})"); // produtos, clientes, vendas x2
        for (var i = 0; i < 8; i++) Assert.DoesNotContain("caixa_turnos", await UmMinutoAsync());
        Assert.Contains("caixa_turnos", await UmMinutoAsync()); // passados 10 minutos, traz tudo de novo
    }
}
