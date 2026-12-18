using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Importacao.Erp;
using NexusLS.Core.Models;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

public class DoisPcsGestaoTests
{
    private static ConfiguracaoErp Config() => new() { ProjectId = "projeto-teste", ApiKey = "x", EmpresaId = FirestoreSimulado.EmpresaSim, GravacaoAtivada = true };

    [Fact]
    public async Task Caixa_financeiro_pedido_e_fabrica_chegam_no_outro_pc_sem_repetir()
    {
        var nuvem = new FirestoreSimulado();
        using var loja = new BancoDeTeste();
        using var casa = new BancoDeTeste();
        var agora = DateTime.Now;

        await using (var db = loja.CriarContexto())
        {
            var turno = new TurnoCaixa { DataAbertura = agora.AddHours(-8), TrocoInicialCentavos = 5000, Operador = "Ana", DataFechamento = agora };
            var aberto = new TurnoCaixa { DataAbertura = agora, Operador = "Ana" };
            db.TurnosCaixa.AddRange(turno, aberto);
            await db.SaveChangesAsync();
            db.Set<FechamentoCaixa>().Add(new FechamentoCaixa { TurnoId = turno.Id, DataHora = agora, EsperadoDinheiroCentavos = 8000, ConferidoDinheiroCentavos = 7900 });
            db.MovimentosCaixa.Add(new MovimentoCaixa { TurnoId = turno.Id, DataHora = agora, Tipo = TipoMovimentoCaixa.Sangria, ValorCentavos = 1000, Descricao = "banco" });
            db.Lancamentos.Add(new Lancamento { Tipo = TipoLancamento.Despesa, Descricao = "Energia", ValorCentavos = 20000, Vencimento = agora.Date, CriadoEm = agora });
            db.Pedidos.Add(new Pedido { Numero = "P1", ClienteNome = "João", Origem = OrigemPedido.WhatsApp, TotalCentavos = 9000, CriadoEm = agora, AtualizadoEm = agora,
                Itens = { new ItemPedido { Nome = "Camisa", Tamanho = "M", Quantidade = 2, PrecoUnitarioCentavos = 4500 } } });
            db.MateriasPrimas.Add(new MateriaPrima { Nome = "Malha", Unidade = "kg", EstoqueAtual = 12.5m, CustoUnitarioCentavos = 3000 });
            db.OrdensProducao.Add(new OrdemProducao { Codigo = "OP1", Modelo = "Regata", CriadoEm = agora, Grade = { new OrdemProducaoGrade { Tamanho = "G", Quantidade = 30 } } });
            db.PerdasProducao.Add(new PerdaProducao { DataHora = agora, MaterialNome = "Malha", Quantidade = 1, Unidade = "kg", Motivo = MotivoPerda.FalhaNoCorte });
            await db.SaveChangesAsync();
        }

        var envio = await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Empty(envio.Falhas);
        Assert.Equal(7, envio.Outros);
        Assert.Equal(0, (await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync()).Outros); // nada mudou: nada sobe

        for (var vez = 0; vez < 2; vez++)
            await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();
        await new ImportadorErp(loja.Fabrica, nuvem).ImportarAsync(); // a loja não duplica o que ela mesma mandou

        foreach (var banco in new[] { casa, loja })
        {
            await using var db = banco.CriarContexto();
            Assert.Equal(banco == casa ? 1 : 2, await db.TurnosCaixa.CountAsync()); // caixa aberto não vai
            Assert.Equal(1, await db.Set<FechamentoCaixa>().CountAsync());
            Assert.Equal(1, await db.MovimentosCaixa.CountAsync());
            Assert.Equal(20000, (await db.Lancamentos.SingleAsync()).ValorCentavos);
            Assert.Equal(9000, (await db.Pedidos.SingleAsync()).TotalCentavos);
            Assert.Equal(12.5m, (await db.MateriasPrimas.SingleAsync()).EstoqueAtual);
            Assert.Equal(30, (await db.OrdensProducao.Include(o => o.Grade).SingleAsync()).TotalPlanejado);
            Assert.Equal(1, await db.PerdasProducao.CountAsync());
        }

        Assert.Equal(0, (await new EnviadorErp(casa.Fabrica, Config(), nuvem).EnviarAsync()).Outros); // o que veio não volta
    }
}

public class LigacaoDuplicadaTests
{
    [Fact]
    public async Task Produto_ligado_duas_vezes_a_nuvem_nao_trava_o_envio()
    {
        var nuvem = new FirestoreSimulado();
        using var pc = new BancoDeTeste();
        var cfg = new ConfiguracaoErp { ProjectId = "p", ApiKey = "x", EmpresaId = FirestoreSimulado.EmpresaSim, GravacaoAtivada = true };
        var p = await new NexusLS.Core.Services.ProdutoService(pc.Fabrica).CadastrarAsync(new NexusLS.Core.Services.DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "R1"), 5);
        await using (var db = pc.CriarContexto())
        {
            var guid = (await db.Produtos.SingleAsync(x => x.Id == p.Id)).Guid;
            db.ImportacaoErp.Add(new ImportacaoErpItem { Colecao = "produtos", ErpId = "abc", EntidadeGuid = guid, Hash = "1" });
            db.ImportacaoErp.Add(new ImportacaoErpItem { Colecao = "produtos", ErpId = "def", EntidadeGuid = guid, Hash = "2" });
            await db.SaveChangesAsync();
        }
        var r = await new EnviadorErp(pc.Fabrica, cfg, nuvem).EnviarAsync();
        Assert.Empty(r.Falhas);
    }
}

public class DocumentoSumidoDaNuvemTests
{
    [Fact]
    public async Task Produto_que_sumiu_da_nuvem_e_recriado_e_a_venda_sobe_mesmo_assim()
    {
        var nuvem = new FirestoreSimulado();
        nuvem.FalhaNaGravacao = docs => docs.Where(d => !d.Criar && d.Incrementos is null || !d.Criar && d.Incrementos is not null)
            .Any(d => !nuvem.Docs.ContainsKey(d.Caminho)) ? new DocumentoNaoExisteNoErpException(docs.First(d => !d.Criar && !nuvem.Docs.ContainsKey(d.Caminho)).Caminho) : null;
        using var pc = new BancoDeTeste();
        var cfg = new ConfiguracaoErp { ProjectId = "p", ApiKey = "x", EmpresaId = FirestoreSimulado.EmpresaSim, GravacaoAtivada = true };
        var p = await new NexusLS.Core.Services.ProdutoService(pc.Fabrica).CadastrarAsync(new NexusLS.Core.Services.DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "R1"), 5);
        await using (var db = pc.CriarContexto())
        {
            var guid = (await db.Produtos.SingleAsync(x => x.Id == p.Id)).Guid;
            db.ImportacaoErp.Add(new ImportacaoErpItem { Colecao = "produtos", ErpId = guid.ToString("D"), EntidadeGuid = guid, Hash = "x" }); // "já existe" na nuvem, mas não existe
            await db.SaveChangesAsync();
        }
        await new NexusLS.Core.Services.VendaService(pc.Fabrica).FinalizarAsync(new NexusLS.Core.Services.PedidoVenda(new[] { new NexusLS.Core.Services.ItemCarrinho(p.Id, 1, "Sem tamanho") }, 0, FormaPagamento.Pix));

        var r = await new EnviadorErp(pc.Fabrica, cfg, nuvem).EnviarAsync();
        Assert.Empty(r.Falhas);
        Assert.Equal(1, r.Vendas);
        Assert.Contains(nuvem.Docs.Keys, k => k.Contains("/produtos/"));
    }
}

public class AnotacaoDuplicadaTests
{
    [Fact]
    public async Task Dois_produtos_ligados_ao_mesmo_documento_da_nuvem_nao_derrubam_o_envio()
    {
        var nuvem = new FirestoreSimulado();
        using var pc = new BancoDeTeste();
        var cfg = new ConfiguracaoErp { ProjectId = "p", ApiKey = "x", EmpresaId = FirestoreSimulado.EmpresaSim, GravacaoAtivada = true };
        var svc = new NexusLS.Core.Services.ProdutoService(pc.Fabrica);
        var a = await svc.CadastrarAsync(new NexusLS.Core.Services.DadosProduto("Camisa A", "111", 5000, 2000, 1, Referencia: "RA"), 5);
        var b = await svc.CadastrarAsync(new NexusLS.Core.Services.DadosProduto("Camisa B", "222", 5000, 2000, 1, Referencia: "RB"), 5);
        await using (var db = pc.CriarContexto())
        {
            var ga = (await db.Produtos.SingleAsync(x => x.Id == a.Id)).Guid;
            var gb = (await db.Produtos.SingleAsync(x => x.Id == b.Id)).Guid;
            // os dois já estão ligados ao MESMO documento da nuvem
            db.ImportacaoErp.Add(new ImportacaoErpItem { Colecao = "produtos", ErpId = "doc-unico", EntidadeGuid = ga, Hash = "x" });
            db.ImportacaoErp.Add(new ImportacaoErpItem { Colecao = "enviado_produtos", ErpId = "doc-unico", EntidadeGuid = ga, Hash = "x" });
            await db.SaveChangesAsync();
            db.ImportacaoErp.Add(new ImportacaoErpItem { Colecao = "produtos", ErpId = "doc-unico-b", EntidadeGuid = gb, Hash = "x" });
            await db.SaveChangesAsync();
        }
        // o segundo produto aponta para o mesmo id ao ser anotado: não pode estourar a regra única
        var r = await new EnviadorErp(pc.Fabrica, cfg, nuvem).EnviarAsync();
        Assert.NotNull(r);
    }
}

public class EnvioSimultaneoTests
{
    [Fact]
    public async Task Dois_envios_ao_mesmo_tempo_nao_estouram_a_regra_unica()
    {
        var nuvem = new FirestoreSimulado();
        using var pc = new BancoDeTeste();
        var cfg = new ConfiguracaoErp { ProjectId = "p", ApiKey = "x", EmpresaId = FirestoreSimulado.EmpresaSim, GravacaoAtivada = true };
        var p = await new NexusLS.Core.Services.ProdutoService(pc.Fabrica).CadastrarAsync(new NexusLS.Core.Services.DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "R1"), 5);
        await new NexusLS.Core.Services.VendaService(pc.Fabrica).FinalizarAsync(new NexusLS.Core.Services.PedidoVenda(new[] { new NexusLS.Core.Services.ItemCarrinho(p.Id, 1, "Sem tamanho") }, 0, FormaPagamento.Pix));
        var tarefas = Enumerable.Range(0, 4).Select(_ => Task.Run(() => new EnviadorErp(pc.Fabrica, cfg, nuvem).EnviarAsync())).ToArray();
        var rs = await Task.WhenAll(tarefas);
        Assert.Equal(1, rs.Sum(r => r.Vendas));
    }
}
