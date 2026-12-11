using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>
/// As planilhas da tela Planilhas, em CSV que o Excel abre direto. Cada uma lê o banco na hora; só a de contagem volta para
/// dentro do programa.
/// </summary>
public class PlanilhasService
{
    private readonly IDbContextFactory<PdvDbContext> _fabrica;
    private readonly ProdutoService _produtos;
    private readonly EstoqueService _estoque;

    public PlanilhasService(IDbContextFactory<PdvDbContext> fabrica, ProdutoService produtos, EstoqueService estoque)
    {
        _fabrica = fabrica;
        _produtos = produtos;
        _estoque = estoque;
    }

    // ===================================================================== contagem
    public async Task<string> ContagemAsync()
    {
        var lista = await _produtos.ListarComTamanhosAsync();
        if (!lista.Any(p => p.Ativo)) throw new RegraDeNegocioException("Não há produtos no estoque.");
        return PlanilhaDeContagem.Gerar(lista);
    }

    public async Task<PlanoDeContagem> PlanejarContagemAsync(AnaliseDeContagem analise) =>
        PlanilhaDeContagem.Planejar(analise, await _produtos.ListarComTamanhosAsync());

    /// <summary>
    /// Grava o plano. Quantidade entra como correção de estoque (fica no histórico do produto). Cada mudança é gravada por
    /// si: a que falhar volta na lista de problemas e as outras continuam.
    /// </summary>
    public async Task<IReadOnlyList<ProblemaImportacao>> AplicarContagemAsync(PlanoDeContagem plano)
    {
        var falhas = new List<ProblemaImportacao>();
        async Task Tentar(string nome, Func<Task> acao)
        {
            try { await acao(); }
            catch (RegraDeNegocioException ex) { falhas.Add(new(0, $"{nome}: {ex.Message}")); }
        }

        foreach (var q in plano.Quantidades)
            await Tentar(q.Nome, () => _estoque.AjustarAsync(q.ProdutoId, TipoMovimentacao.Correcao, q.Para - q.De,
                PlanilhaDeContagem.Motivo, q.Tamanho));

        if (plano.Custos.Count > 0)
        {
            var (_, _, ignorados) = await _produtos.DefinirCustosAsync(
                plano.Custos.Select(c => new CustoInformado(0, c.ProdutoId, c.Nome, c.Para)).ToList());
            falhas.AddRange(ignorados);
        }
        foreach (var p in plano.Precos)
            await Tentar(p.Nome, () => _produtos.AplicarPrecoVendaAsync(p.ProdutoId, p.Para));
        return falhas;
    }

    // ===================================================================== vendas e lucro
    private sealed record Parte(int VendaId, DateTime Dia, string Produto, int Pecas, long Valor, long? Custo);

    /// <summary>
    /// Vendas por mês e por dia, formas de pagamento e produtos. Canceladas ficam de fora. O lucro só conta os itens que têm
    /// custo registrado na venda; o resto aparece na coluna "Vendido sem custo". O desconto (ou acréscimo) da venda é
    /// repartido entre os itens na proporção do valor de cada um. Devoluções não são descontadas.
    /// </summary>
    public async Task<string> VendasELucroAsync(DateTime de, DateTime ate)
    {
        var inicio = de.Date;
        var fim = ate.Date.AddDays(1);
        if (fim <= inicio) throw new RegraDeNegocioException("A data inicial é depois da final.");

        await using var db = await _fabrica.CreateDbContextAsync();
        var vendas = await db.Vendas.AsNoTracking().Include(v => v.Pagamentos).Include(v => v.Itens)
            .Where(v => !v.Cancelada && v.DataHora >= inicio && v.DataHora < fim).ToListAsync();
        if (vendas.Count == 0) throw new RegraDeNegocioException("Não há vendas no período.");

        var partes = vendas.SelectMany(v => v.Itens.Select(i => new Parte(v.Id, v.DataHora.Date, i.NomeProduto, i.Quantidade,
            v.SubtotalCentavos > 0 ? (long)Math.Round((decimal)i.TotalCentavos * v.TotalCentavos / v.SubtotalCentavos) : i.TotalCentavos,
            i.CustoUnitarioCentavos is long c && c > 0 ? c * i.Quantidade : null))).ToList();

        var linhas = new List<string[]>();
        string[] Titulo(string primeira) => new[] { primeira, "Vendas", "Peças", "Total", "Custo", "Lucro (itens com custo)", "Vendido sem custo" };
        string[] Resumo(string rotulo, IReadOnlyCollection<Venda> vs, IReadOnlyCollection<Parte> ps) => new[]
        {
            rotulo, N(vs.Count), N(ps.Sum(p => p.Pecas)), V(vs.Sum(v => v.TotalCentavos)),
            V(ps.Sum(p => p.Custo ?? 0)),
            V(ps.Where(p => p.Custo is not null).Sum(p => p.Valor - p.Custo!.Value)),
            V(ps.Where(p => p.Custo is null).Sum(p => p.Valor))
        };

        linhas.Add(new[] { "Período", $"{inicio:dd/MM/yyyy} a {ate:dd/MM/yyyy}" });
        linhas.Add(Titulo("Mês"));
        foreach (var m in vendas.GroupBy(v => new DateTime(v.DataHora.Year, v.DataHora.Month, 1)).OrderBy(g => g.Key))
            linhas.Add(Resumo(Mes(m.Key), m.ToList(), partes.Where(p => p.Dia.Year == m.Key.Year && p.Dia.Month == m.Key.Month).ToList()));
        linhas.Add(Resumo("Total", vendas, partes));

        linhas.Add(Array.Empty<string>());
        linhas.Add(Titulo("Dia"));
        var porDia = partes.ToLookup(p => p.Dia);
        foreach (var d in vendas.GroupBy(v => v.DataHora.Date).OrderBy(g => g.Key))
            linhas.Add(Resumo(D(d.Key), d.ToList(), porDia[d.Key].ToList()));

        linhas.Add(Array.Empty<string>());
        linhas.Add(new[] { "Forma de pagamento", "Vendas", "", "Total" });
        foreach (var f in vendas
                     .SelectMany(v => v.Dividida ? v.Partes().Select(p => (p.Forma, Valor: p.ValorCentavos)) : new[] { (v.FormaPagamento, Valor: v.TotalCentavos) })
                     .GroupBy(x => x.Item1).OrderByDescending(g => g.Sum(x => x.Valor)))
            linhas.Add(new[] { SelecaoPagamento.Nome(f.Key), N(f.Count()), "", V(f.Sum(x => x.Valor)) });

        linhas.Add(Array.Empty<string>());
        linhas.Add(new[] { "Produto", "Vendas", "Peças", "Total", "Custo", "Lucro (itens com custo)", "Vendido sem custo" });
        foreach (var g in partes.GroupBy(p => p.Produto).OrderByDescending(g => g.Sum(p => p.Pecas)).ThenBy(g => g.Key))
            linhas.Add(new[]
            {
                g.Key, N(g.Select(p => p.VendaId).Distinct().Count()), N(g.Sum(p => p.Pecas)), V(g.Sum(p => p.Valor)),
                V(g.Sum(p => p.Custo ?? 0)),
                V(g.Where(p => p.Custo is not null).Sum(p => p.Valor - p.Custo!.Value)),
                V(g.Where(p => p.Custo is null).Sum(p => p.Valor))
            });
        return ExportadorCsv.Tabela(linhas);
    }

    // ===================================================================== contas e fluxo de caixa
    private sealed record Conta(bool Receber, DateTime Vencimento, string Descricao, string Quem, long Valor);

    /// <summary>
    /// O que está em aberto (contas a pagar e a receber, mais o fiado dos clientes) e a previsão mês a mês. Não inclui
    /// cartões a liquidar nem cheques.
    /// </summary>
    public async Task<string> FluxoDeCaixaAsync(DateTime hoje, int meses = 6)
    {
        hoje = hoje.Date;
        await using var db = await _fabrica.CreateDbContextAsync();
        var contas = (await db.Lancamentos.AsNoTracking().Where(l => !l.Cancelado && l.PagoEm == null).ToListAsync())
            .Select(l => new Conta(l.Tipo == TipoLancamento.Receita, l.Vencimento.Date, l.Descricao, l.Contraparte ?? "", l.ValorCentavos))
            .ToList();
        foreach (var (cliente, conta) in await ContasDeClientesAsync(db))
            contas.AddRange(conta.Titulos.Where(t => !t.Quitado)
                .Select(t => new Conta(true, t.Vencimento.Date, $"Fiado: venda {t.VendaId}", cliente.Nome, t.SaldoCentavos)));

        var linhas = new List<string[]> { new[] { "Gerada em", D(hoje) }, new[] { "Período", "A receber", "A pagar", "Saldo do período", "Saldo acumulado" } };
        long acumulado = 0;
        void Periodo(string rotulo, Func<Conta, bool> filtro)
        {
            var receber = contas.Where(c => c.Receber && filtro(c)).Sum(c => c.Valor);
            var pagar = contas.Where(c => !c.Receber && filtro(c)).Sum(c => c.Valor);
            acumulado += receber - pagar;
            linhas.Add(new[] { rotulo, V(receber), V(pagar), V(receber - pagar), V(acumulado) });
        }

        Periodo("Atrasado", c => c.Vencimento < hoje);
        var primeiro = new DateTime(hoje.Year, hoje.Month, 1);
        for (var i = 0; i < meses; i++)
        {
            var mes = primeiro.AddMonths(i);
            Periodo(Mes(mes), c => c.Vencimento >= hoje && c.Vencimento >= mes && c.Vencimento < mes.AddMonths(1));
        }
        var depois = primeiro.AddMonths(meses);
        Periodo("Depois", c => c.Vencimento >= depois);

        foreach (var receber in new[] { false, true })
        {
            linhas.Add(Array.Empty<string>());
            linhas.Add(new[] { receber ? "A receber" : "A pagar", "Descrição", "Fornecedor/Cliente", "Valor", "Situação" });
            foreach (var c in contas.Where(c => c.Receber == receber).OrderBy(c => c.Vencimento).ThenBy(c => c.Descricao))
                linhas.Add(new[] { D(c.Vencimento), c.Descricao, c.Quem, V(c.Valor), c.Vencimento < hoje ? "Atrasado" : "Em aberto" });
        }
        return ExportadorCsv.Tabela(linhas);
    }

    // ===================================================================== clientes e fiado
    /// <summary>Quem deve (e há quanto tempo) e há quantos dias cada cliente não compra. Os devedores vêm primeiro.</summary>
    public async Task<string> ClientesEFiadoAsync(DateTime hoje)
    {
        hoje = hoje.Date;
        await using var db = await _fabrica.CreateDbContextAsync();
        var clientes = await db.Clientes.AsNoTracking().ToListAsync();
        var compras = (await db.Vendas.AsNoTracking().Include(v => v.Pagamentos).Where(v => !v.Cancelada && v.ClienteId != null).ToListAsync())
            .GroupBy(v => v.ClienteId!.Value)
            .ToDictionary(g => g.Key, g => (Quantas: g.Count(), Total: g.Sum(v => v.TotalCentavos), Ultima: g.Max(v => v.DataHora)));
        var contas = (await ContasDeClientesAsync(db)).ToDictionary(x => x.Cliente.Id, x => x.Conta);

        var dados = clientes.Select(c =>
        {
            var abertos = contas.TryGetValue(c.Id, out var conta) ? conta.Titulos.Where(t => !t.Quitado).ToList() : new List<TituloAReceber>();
            var vencidos = abertos.Where(t => t.VencidoEm(hoje)).ToList();
            var temCompra = compras.TryGetValue(c.Id, out var compra);
            return (Cliente: c, Deve: abertos.Sum(t => t.SaldoCentavos), Vencido: vencidos.Sum(t => t.SaldoCentavos),
                Desde: vencidos.Count > 0 ? vencidos.Min(t => t.Vencimento.Date) : (DateTime?)null,
                Ultima: temCompra ? compra.Ultima.Date : (DateTime?)null,
                Quantas: temCompra ? compra.Quantas : 0, Total: temCompra ? compra.Total : 0);
        }).Where(x => x.Cliente.Ativo || x.Deve > 0).ToList();
        if (dados.Count == 0) throw new RegraDeNegocioException("Não há clientes cadastrados.");

        var linhas = new List<string[]>
        {
            new[] { "Cliente", "Telefone", "Deve", "Vencido", "Vencido desde", "Dias de atraso", "Última compra",
                "Dias sem comprar", "Compras", "Total comprado", "Crédito a favor" }
        };
        foreach (var x in dados.OrderByDescending(x => x.Vencido).ThenByDescending(x => x.Deve)
                     .ThenBy(x => x.Ultima ?? DateTime.MaxValue).ThenBy(x => x.Cliente.Nome))
            linhas.Add(new[]
            {
                x.Cliente.Nome, x.Cliente.Telefone ?? "", V(x.Deve), V(x.Vencido),
                x.Desde is DateTime desde ? D(desde) : "", x.Desde is DateTime d ? N((hoje - d).Days) : "",
                x.Ultima is DateTime u ? D(u) : "", x.Ultima is DateTime u2 ? N((hoje - u2).Days) : "",
                N(x.Quantas), V(x.Total), V(x.Cliente.CreditoCentavos)
            });
        return ExportadorCsv.Tabela(linhas);
    }

    /// <summary>A conta a prazo de cada cliente que tem venda a prazo, pelo mesmo cálculo do resto do programa.</summary>
    private static async Task<List<(Cliente Cliente, ContaCliente Conta)>> ContasDeClientesAsync(PdvDbContext db)
    {
        var vendas = await db.Vendas.AsNoTracking().Include(v => v.Pagamentos).Where(v => (v.FormaPagamento == FormaPagamento.APrazo || v.PrazoParteCentavos > 0) && v.ClienteId != null).ToListAsync();
        var ids = vendas.Select(v => v.ClienteId!.Value).Distinct().ToList();
        var clientes = await db.Clientes.AsNoTracking().Where(c => ids.Contains(c.Id)).ToListAsync();
        var pagamentos = (await db.PagamentosCliente.AsNoTracking().ToListAsync()).ToLookup(p => p.ClienteId);
        var ajustes = await db.AjustesTitulosPrazo.AsNoTracking().ToListAsync();
        var porCliente = vendas.ToLookup(v => v.ClienteId!.Value);

        return clientes.Select(c =>
        {
            var suas = porCliente[c.Id].ToList();
            var numeros = suas.Select(v => v.Id).ToHashSet();
            return (c, ContaCorrente.Calcular(suas, pagamentos[c.Id], ajustes.Where(a => numeros.Contains(a.VendaId))));
        }).ToList();
    }

    private static string N(int n) => n.ToString(CultureInfo.InvariantCulture);
    private static string V(long centavos) => Dinheiro.FormatarSimples(centavos);
    private static string D(DateTime d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    private static string Mes(DateTime d) => d.ToString("MM/yyyy", CultureInfo.InvariantCulture);
}
