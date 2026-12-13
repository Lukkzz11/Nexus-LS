using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Importacao.Erp;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>
/// Um "dia de loja" parecido com o real, com três participantes ligados só pelo Firebase (simulado): o PC da loja, o PC de casa
/// e o celular (Nexus Mobile). Eles vendem várias vezes, com produtos com e sem tamanho, clientes, formas de pagamento
/// diferentes, mudança de preço, reposição de estoque e momentos em que um deles fica sem internet. No fim, os três têm que
/// mostrar exatamente a mesma coisa: mesmas vendas, mesmo dinheiro, mesmo estoque por tamanho, sem nada repetido.
/// </summary>
public class DiaDeLojaTests
{
    private sealed record ItemCatalogo(string Nome, string[] Tamanhos);

    private static readonly ItemCatalogo[] Catalogo =
    {
        new("Camiseta Onda", new[] { "P", "M", "G" }),
        new("Bermuda Surf", new[] { "38", "40", "42" }),
        new("Bone Life", Array.Empty<string>()),
        new("Leash Prancha", Array.Empty<string>()),
        new("Camisa Polo", new[] { "P", "M", "G" }),
    };

    private const int EstoqueInicial = 30;
    private static readonly FormaPagamento[] Formas = { FormaPagamento.Pix, FormaPagamento.Dinheiro, FormaPagamento.CartaoDebito, FormaPagamento.CartaoCredito };

    private static ConfiguracaoErp Config() => new() { ProjectId = "projeto-teste", ApiKey = "x", EmpresaId = FirestoreSimulado.EmpresaSim, GravacaoAtivada = true };

    private sealed class Dia
    {
        public readonly FirestoreSimulado Nuvem = new();
        public readonly BancoDeTeste Loja = new();
        public readonly BancoDeTeste Casa = new();
        public CelularSimulado Celular = null!;
        public readonly Random Sorteio = new(42);
        /// <summary>Quanto de cada produto/tamanho já foi vendido, somando os três (a "verdade" do teste).</summary>
        public readonly Dictionary<(string Nome, string Tam), int> Vendido = new();
        public readonly Dictionary<(string Nome, string Tam), int> Repostos = new();
        public int VendasFeitas;
        public long ValorVendido;
        public DateTime Relogio = DateTime.Now; // o mesmo relógio dos PCs (as vendas dos PCs usam a hora real)
    }

    private static string Chave(string tam) => string.IsNullOrWhiteSpace(tam) ? Tamanhos.SemTamanho : tam;

    private static async Task<Dictionary<string, int>> IdsAsync(BancoDeTeste b)
    {
        await using var db = b.CriarContexto();
        return await db.Produtos.ToDictionaryAsync(p => p.Nome, p => p.Id);
    }

    private static async Task PreparaLojaAsync(Dia d)
    {
        var produtos = new ProdutoService(d.Loja.Fabrica);
        var estoque = new EstoqueService(d.Loja.Fabrica);
        for (var i = 0; i < Catalogo.Length; i++)
        {
            var item = Catalogo[i];
            var dados = new DadosProduto(item.Nome, $"BAR{i}", 5000 + i * 1000, 2000, 1, Referencia: $"REF{i}");
            if (item.Tamanhos.Length == 0)
            {
                await produtos.CadastrarAsync(dados, EstoqueInicial);
                continue;
            }
            var p = await produtos.CadastrarAsync(dados, 0);
            await produtos.AdicionarGradeAsync(p.Id, item.Tamanhos);
            foreach (var t in item.Tamanhos) await estoque.AjustarAsync(p.Id, TipoMovimentacao.Entrada, EstoqueInicial, "Estoque inicial", t);
        }
        var clientes = new ClienteService(d.Loja.Fabrica);
        await clientes.CadastrarAsync(new DadosCliente("Maria Silva", LimiteCreditoCentavos: 100_000_00));
        await clientes.CadastrarAsync(new DadosCliente("Joao Souza"));
    }

    private static async Task EnviarAsync(Dia d, BancoDeTeste b) => await new EnviadorErp(b.Fabrica, Config(), d.Nuvem).EnviarAsync();
    private static async Task ReceberAsync(Dia d, BancoDeTeste b) => await new ImportadorErp(b.Fabrica, d.Nuvem).ImportarAsync();

    private static async Task SincronizarAsync(Dia d, bool loja, bool casa, bool celular)
    {
        if (loja) await EnviarAsync(d, d.Loja);
        if (casa) await EnviarAsync(d, d.Casa);
        if (casa) await ReceberAsync(d, d.Casa);
        if (loja) await ReceberAsync(d, d.Loja);
        if (celular) await d.Celular.AtualizarAsync();
    }

    /// <summary>Venda de balcão (PC): 1 ou 2 linhas, tamanhos e quantidades sorteados, às vezes com cliente.</summary>
    private static async Task VenderNoPcAsync(Dia d, BancoDeTeste b, bool aPrazo = false)
    {
        var ids = await IdsAsync(b);
        int? clienteId = null;
        if (aPrazo)
        {
            await using var db = b.CriarContexto();
            clienteId = (await db.Clientes.FirstAsync(c => c.Nome == "Maria Silva")).Id;
        }
        var linhas = new List<ItemCarrinho>();
        var usados = new HashSet<(string, string)>();
        var gastos = new List<((string, string), int)>();
        for (var n = d.Sorteio.Next(1, 3); n > 0; n--)
        {
            var item = Catalogo[d.Sorteio.Next(Catalogo.Length)];
            var tam = item.Tamanhos.Length == 0 ? Tamanhos.SemTamanho : item.Tamanhos[d.Sorteio.Next(item.Tamanhos.Length)];
            if (!usados.Add((item.Nome, tam))) continue;
            var qtd = d.Sorteio.Next(1, 3);
            linhas.Add(new ItemCarrinho(ids[item.Nome], qtd, tam));
            gastos.Add(((item.Nome, tam), qtd));
        }
        var forma = aPrazo ? FormaPagamento.APrazo : Formas[d.Sorteio.Next(Formas.Length)];
        var venda = await new VendaService(b.Fabrica).FinalizarAsync(new PedidoVenda(linhas, 0, forma, ValorRecebidoCentavos: forma == FormaPagamento.Dinheiro ? 1_000_000 : null, ClienteId: clienteId));
        foreach (var (k, q) in gastos) d.Vendido[k] = d.Vendido.GetValueOrDefault(k) + q;
        d.VendasFeitas++;
        d.ValorVendido += venda.TotalCentavos;
    }

    /// <summary>Venda pelo celular: ele escolhe entre o que está vendo na tela (que pode estar desatualizada).</summary>
    private static async Task VenderNoCelularAsync(Dia d)
    {
        var vistos = d.Celular.Produtos;
        var p = vistos[d.Sorteio.Next(vistos.Count)];
        var tamanhos = p.Grade.Where(g => g.Value > 3).Select(g => g.Key).ToList();
        if (tamanhos.Count == 0) return;
        var tam = tamanhos[d.Sorteio.Next(tamanhos.Count)];
        var qtd = d.Sorteio.Next(1, 3);
        var forma = new[] { "pix", "dinheiro", "cartao_debito", "cartao_credito" }[d.Sorteio.Next(4)];
        await d.Celular.VenderAsync(p, tam, qtd, forma, d.Sorteio.Next(3) == 0 ? "Joao Souza" : "", d.Relogio);
        // no celular o produto sem tamanho aparece como "U" (grade vazia) ou "Sem tamanho": ambos são o mesmo item da loja
        var chave = (p.Nome, tam == "U" ? Tamanhos.SemTamanho : tam);
        d.Vendido[chave] = d.Vendido.GetValueOrDefault(chave) + qtd;
        d.VendasFeitas++;
        d.ValorVendido += p.PrecoCentavos * qtd;
    }

    [Fact]
    public async Task Dia_de_loja_com_loja_casa_e_celular_os_tres_terminam_iguais()
    {
        var d = new Dia();
        d.Celular = new CelularSimulado(d.Nuvem);
        using var _l = d.Loja; using var _c = d.Casa;

        // ---- Abertura: a loja cadastra tudo, sobe, e os outros recebem ----
        await PreparaLojaAsync(d);
        await SincronizarAsync(d, true, true, true);
        Assert.Equal(Catalogo.Length, (await IdsAsync(d.Casa)).Count);
        Assert.Equal(Catalogo.Length, d.Celular.Produtos.Count);
        await using (var db = d.Casa.CriarContexto()) Assert.Equal(2, await db.Clientes.CountAsync());

        // ---- O dia: 6 turnos, com alguém sem internet em alguns ----
        var offline = new (bool Loja, bool Casa, bool Celular)[]
        {
            (false, false, false), (false, true, false), (false, false, true),
            (true, false, false), (false, false, false), (false, true, true)
        };
        for (var turno = 0; turno < offline.Length; turno++)
        {
            var (lojaOff, casaOff, celOff) = offline[turno];
            d.Relogio = DateTime.Now;

            if (turno == 1) // a loja muda o preço de um produto
                await new ProdutoService(d.Loja.Fabrica).AplicarPrecoVendaAsync((await IdsAsync(d.Loja))["Camiseta Onda"], 9000);
            if (turno == 2) // chega mercadoria na loja
            {
                await new EstoqueService(d.Loja.Fabrica).AjustarAsync((await IdsAsync(d.Loja))["Camiseta Onda"], TipoMovimentacao.Entrada, 12, "Chegou mercadoria", "M");
                d.Repostos[("Camiseta Onda", "M")] = 12;
            }

            for (var i = 0; i < 3; i++) await VenderNoPcAsync(d, d.Loja, aPrazo: turno == 1 && i == 0);
            for (var i = 0; i < 2; i++) await VenderNoPcAsync(d, d.Casa);
            if (!celOff) for (var i = 0; i < 2; i++) { d.Relogio = DateTime.Now; await VenderNoCelularAsync(d); }

            await SincronizarAsync(d, !lojaOff, !casaOff, !celOff);
        }

        // ---- Fim do dia: todo mundo online, conversam até assentar ----
        for (var i = 0; i < 3; i++) await SincronizarAsync(d, true, true, true);

        // ---- Conferência: nada repetido, nada faltando ----
        var vendasNaNuvem = d.Nuvem.Docs.Keys.Count(k => k.Contains("/vendas/"));
        Assert.Equal(d.VendasFeitas, vendasNaNuvem);
        foreach (var (nome, b) in new[] { ("loja", d.Loja), ("casa", d.Casa) })
        {
            await using var db = b.CriarContexto();
            var tem = await db.Vendas.CountAsync(v => !v.Cancelada);
            var porOperador = string.Join(", ", (await db.Vendas.ToListAsync()).GroupBy(v => v.Operador ?? "?").Select(g => $"{g.Key}={g.Count()}"));
            var naNuvem = string.Join(", ", d.Nuvem.Docs.Where(k => k.Key.Contains("/vendas/")).GroupBy(k => k.Value["origem"]?.GetValue<string>() ?? "?").Select(g => $"{g.Key}={g.Count()}"));
            Assert.True(d.VendasFeitas == tem, $"{nome}: quantidade de vendas, esperado {d.VendasFeitas}, tem {tem} ({porOperador}); nuvem: {naNuvem}");
            Assert.True(d.ValorVendido == await db.Vendas.Where(v => !v.Cancelada).SumAsync(v => v.TotalCentavos), $"{nome}: valor vendido");
        }
        Assert.Equal(d.VendasFeitas, d.Celular.Vendas.Count);
        Assert.Equal(d.ValorVendido, d.Celular.Vendas.Sum(v => v.TotalCentavos));
        Assert.Equal(d.ValorVendido, (long)d.Nuvem.Docs.Where(k => k.Key.Contains("/vendas/")).Sum(k => Math.Round(k.Value["total"]!.GetValue<double>() * 100)));

        var diferencas = new List<string>();
        foreach (var item in Catalogo)
        {
            var tams = item.Tamanhos.Length == 0 ? new[] { Tamanhos.SemTamanho } : item.Tamanhos;
            var docProduto = d.Nuvem.Docs.Single(k => k.Key.Contains("/produtos/") && k.Value["nome"]!.GetValue<string>() == item.Nome).Value;
            var esperadoTotal = 0;
            foreach (var t in tams)
            {
                var esperado = EstoqueInicial + d.Repostos.GetValueOrDefault((item.Nome, t)) - d.Vendido.GetValueOrDefault((item.Nome, t));
                esperadoTotal += esperado;
                if (item.Tamanhos.Length == 0) continue;
                var nuvem = (int)Math.Round(docProduto["gradeTamanhos"]![t]!.GetValue<double>());
                var porPc = new List<int>();
                foreach (var b in new[] { d.Loja, d.Casa })
                {
                    await using var db = b.CriarContexto();
                    var pid = (await db.Produtos.SingleAsync(x => x.Nome == item.Nome)).Id;
                    porPc.Add((await db.TamanhosProduto.SingleAsync(x => x.ProdutoId == pid && x.Tamanho == t)).Estoque);
                }
                if (nuvem != esperado || porPc.Any(x => x != esperado))
                    diferencas.Add($"{item.Nome} {t}: esperado {esperado} | nuvem {nuvem} | loja {porPc[0]} | casa {porPc[1]}");
            }
            var nuvemTotal = (int)Math.Round(docProduto["estoqueTotal"]!.GetValue<double>());
            var totais = new List<int>();
            foreach (var b in new[] { d.Loja, d.Casa })
            {
                await using var db = b.CriarContexto();
                totais.Add((await db.Produtos.SingleAsync(x => x.Nome == item.Nome)).EstoqueAtual);
            }
            var celular = d.Celular.Produtos.Single(x => x.Nome == item.Nome).Total;
            if (nuvemTotal != esperadoTotal || totais.Any(x => x != esperadoTotal) || celular != esperadoTotal)
                diferencas.Add($"{item.Nome} TOTAL: esperado {esperadoTotal} | nuvem {nuvemTotal} | loja {totais[0]} | casa {totais[1]} | celular {celular}");
        }
        Assert.True(diferencas.Count == 0, "Estoque diferente:\n" + string.Join("\n", diferencas));

        // a mudança de preço chegou em todos
        await using (var db = d.Casa.CriarContexto())
            Assert.Equal(9000, (await db.Produtos.SingleAsync(x => x.Nome == "Camiseta Onda")).PrecoVendaCentavos);
        Assert.Equal(9000, d.Celular.Produtos.Single(x => x.Nome == "Camiseta Onda").PrecoCentavos);

        // mais uma rodada completa: não pode mudar mais nada
        var docsAntes = d.Nuvem.Docs.Count;
        await SincronizarAsync(d, true, true, true);
        Assert.Equal(docsAntes, d.Nuvem.Docs.Count);
        Assert.Equal(d.VendasFeitas, d.Nuvem.Docs.Keys.Count(k => k.Contains("/vendas/")));
    }
}
