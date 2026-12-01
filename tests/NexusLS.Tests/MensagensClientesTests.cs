using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.Tests;

public sealed class MensagensClientesTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "nexus-mensagens-" + Guid.NewGuid().ToString("N"));
    private readonly FabricaContexto _fabrica;

    public MensagensClientesTests()
    {
        Directory.CreateDirectory(_pasta);
        var opcoes = new DbContextOptionsBuilder<PdvDbContext>()
            .UseSqlite(CaminhoBanco.StringConexao(Path.Combine(_pasta, "teste.db")))
            .Options;
        _fabrica = new FabricaContexto(opcoes);
        using var db = _fabrica.CreateDbContext();
        db.Database.Migrate();
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_pasta, true); } catch { }
    }

    [Fact]
    public void MontarAniversario_e_MontarSumido_trocam_os_campos()
    {
        var aniv = MensagensCliente.MontarAniversario("Oi {cliente}, feliz {idade} anos da {loja}!", "Maria Souza", "Life Surf", 30);
        Assert.Equal("Oi Maria, feliz 30 anos da Life Surf!", aniv);

        var sumido = MensagensCliente.MontarSumido("Oi {cliente}, {dias} dias sem vir na {loja}.", "João Silva", "Life Surf", 95);
        Assert.Equal("Oi João, 95 dias sem vir na Life Surf.", sumido);
    }

    [Fact]
    public void ModelosMensagensStore_salva_e_carrega_textos_e_dias()
    {
        var store = new ModelosMensagensStore(Path.Combine(_pasta, "mensagens.json"));
        store.Salvar(new ModelosMensagens
        {
            MensagemAniversario = "Parabéns {cliente}!",
            MensagemSumido = "Volta logo {cliente}!",
            DiasSumido = 60,
            ComprasMinimasSumido = 2
        });

        var lido = store.Carregar();
        Assert.Equal("Parabéns {cliente}!", lido.MensagemAniversario);
        Assert.Equal("Volta logo {cliente}!", lido.MensagemSumido);
        Assert.Equal(60, lido.DiasSumido);
        Assert.Equal(2, lido.ComprasMinimasSumido);
    }

    [Fact]
    public async Task Servico_separa_aniversariantes_cobrancas_vencidas_e_clientes_sumidos()
    {
        var hoje = new DateTime(2026, 12, 1);
        await using (var db = _fabrica.CreateDbContext())
        {
            var cAniv = new Cliente { Nome = "Ana Aniversário", Telefone = "11999990001", DataNascimento = new DateTime(1995, 12, 3), Ativo = true };
            var cDev = new Cliente { Nome = "Bruno Devedor", Telefone = "11999990002", Ativo = true };
            var cSum = new Cliente { Nome = "Carla Sumida", Telefone = "11999990003", Ativo = true };
            var cRec = new Cliente { Nome = "Diego Recente", Telefone = "11999990004", Ativo = true };
            db.Clientes.AddRange(cAniv, cDev, cSum, cRec);
            await db.SaveChangesAsync();

            // Bruno: venda a prazo há 45 dias (vencida há 15 dias)
            db.Vendas.Add(new Venda
            {
                ClienteId = cDev.Id,
                DataHora = hoje.AddDays(-45),
                FormaPagamento = FormaPagamento.APrazo,
                TotalCentavos = 15000
            });

            // Carla: 3 compras antigas, última há 100 dias (sumida)
            db.Vendas.AddRange(
                new Venda { ClienteId = cSum.Id, DataHora = hoje.AddDays(-180), FormaPagamento = FormaPagamento.Dinheiro, TotalCentavos = 10000 },
                new Venda { ClienteId = cSum.Id, DataHora = hoje.AddDays(-140), FormaPagamento = FormaPagamento.Pix, TotalCentavos = 12000 },
                new Venda { ClienteId = cSum.Id, DataHora = hoje.AddDays(-100), FormaPagamento = FormaPagamento.Dinheiro, TotalCentavos = 13000 }
            );

            // Diego: 3 compras, última há 10 dias (NÃO sumido)
            db.Vendas.AddRange(
                new Venda { ClienteId = cRec.Id, DataHora = hoje.AddDays(-60), FormaPagamento = FormaPagamento.Dinheiro, TotalCentavos = 5000 },
                new Venda { ClienteId = cRec.Id, DataHora = hoje.AddDays(-30), FormaPagamento = FormaPagamento.Dinheiro, TotalCentavos = 5000 },
                new Venda { ClienteId = cRec.Id, DataHora = hoje.AddDays(-10), FormaPagamento = FormaPagamento.Dinheiro, TotalCentavos = 5000 }
            );

            await db.SaveChangesAsync();
        }

        var servico = new MensagensClientesService(_fabrica, () => hoje);

        var anivs = await servico.AniversariantesAsync();
        var aniv = Assert.Single(anivs);
        Assert.Equal("Ana Aniversário", aniv.Nome);
        Assert.Equal(31, aniv.Idade);

        var cobrancas = await servico.CobrancasAsync();
        var cob = Assert.Single(cobrancas);
        Assert.Equal("Bruno Devedor", cob.Nome);
        Assert.Equal(15000, cob.VencidoCentavos);

        var sumidos = await servico.SumidosAsync(diasSumido: 90, comprasMinimas: 3);
        var sum = Assert.Single(sumidos);
        Assert.Equal("Carla Sumida", sum.Nome);
        Assert.Equal(100, sum.DiasSemComprar);
    }
}
