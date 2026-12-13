using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Metas;
using NexusLS.Core.Models;
using NexusLS.Core.Seguranca;
using NexusLS.Core.Services;

namespace NexusLS.Core.Pdf;

/// <summary>
/// Os PDFs da seção 8.4 do visual novo, iguais aos modelos aprovados em docs/estudo-visual/web/ideias/pdf: lê no banco o
/// que cada um precisa e monta no <see cref="PdfDocumento"/>. Só lê; não grava nada.
/// </summary>
public sealed class PdfsDoNexus
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private readonly IDbContextFactory<PdvDbContext> _fabrica;

    public PdfsDoNexus(IDbContextFactory<PdvDbContext> fabrica) => _fabrica = fabrica;

    /// <summary>A instância do programa (as telas usam esta; nos testes fica nula e as telas caem nos PDFs simples).</summary>
    public static PdfsDoNexus? Padrao { get; set; }

    /// <summary>Meta do dia e regras de comissão como estão salvas (o programa liga).</summary>
    public static Func<ConfiguracaoMeta>? MetaAtual { get; set; }
    public static Func<ConfiguracaoSeguranca>? SegurancaAtual { get; set; }

    /// <summary>Monta o QR Code de um texto (o programa liga; sem ele, o quadro de pagamento sai sem QR).</summary>
    public static Func<string, bool[,]?>? GeradorQr { get; set; }

    private static string R(long c) => Dinheiro.Formatar(c);
    private static string Pct(double f, int casas = 0) => (f * 100).ToString(casas == 0 ? "0" : "0.0", Br) + "%";
    private static string Barra(double f, string rotulo) => $"§barra:{Math.Clamp(f, 0, 1).ToString("0.###", CultureInfo.InvariantCulture)}|{rotulo}";
    private static string Seta(double variacao) => variacao >= 0 ? "↑" : "↓";
    private static string Var(double v) => $"{Seta(v)} {Math.Abs(v * 100).ToString("0.0", Br)}%";
    private static string Tam(string t) => t == Tamanhos.SemTamanho ? "único" : t;
    private static string PrimeiroNome(string nome) => nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? nome;
    private static string Forma(Venda v) => v.Dividida ? SelecaoPagamento.Resumo(v) : SelecaoPagamento.Nome(v.FormaPagamento) + (v.Parcelas > 1 && v.FormaPagamento is FormaPagamento.CartaoCredito ? $" {v.Parcelas}×" : "");

    private static readonly ColunaPdf[] ColunasPagamento =
    {
        new("Forma", 2.2), new("Vendas", 1, AlinhamentoPdf.Direita), new("Valor", 1.8, AlinhamentoPdf.Direita), new("%", 2.2)
    };

    // ================================================================== Resumo do dia

    public async Task<byte[]> ResumoDoDiaAsync(DateTime dia, ConfiguracaoLoja loja, ConfiguracaoMeta? meta = null, DateTime? agora = null)
    {
        dia = dia.Date;
        meta ??= MetaAtual?.Invoke();
        await using var db = await _fabrica.CreateDbContextAsync();
        var vendasDia = await db.Vendas.AsNoTracking().Include(v => v.Pagamentos).Include(v => v.Itens).Where(v => v.DataHora >= dia && v.DataHora < dia.AddDays(1)).ToListAsync();
        var validas = vendasDia.Where(v => !v.Cancelada).ToList();
        var passada = dia.AddDays(-7);
        var vendasPassada = await db.Vendas.AsNoTracking().Include(v => v.Pagamentos).Include(v => v.Itens).Where(v => !v.Cancelada && v.DataHora >= passada && v.DataHora < passada.AddDays(1)).ToListAsync();
        var turnos = await db.Set<TurnoCaixa>().AsNoTracking().Where(t => t.DataAbertura >= dia && t.DataAbertura < dia.AddDays(1)).OrderBy(t => t.DataAbertura).ToListAsync();
        var idsTurnos = turnos.Select(t => t.Id).ToList();
        var movimentos = await db.Set<MovimentoCaixa>().AsNoTracking().Where(m => idsTurnos.Contains(m.TurnoId)).OrderBy(m => m.DataHora).ToListAsync();
        var fechamentos = await db.Set<FechamentoCaixa>().AsNoTracking().Where(f => idsTurnos.Contains(f.TurnoId)).ToListAsync();
        var devolucoes = await db.Devolucoes.AsNoTracking().Where(d => d.DataHora >= dia && d.DataHora < dia.AddDays(1)).ToListAsync();

        var total = validas.Sum(v => v.TotalCentavos);
        var totalPassada = vendasPassada.Sum(v => v.TotalCentavos);
        var pecas = validas.Sum(v => v.Itens.Sum(i => i.Quantidade));
        var ticket = validas.Count == 0 ? 0 : total / validas.Count;
        var ticketPassada = vendasPassada.Count == 0 ? 0 : totalPassada / vendasPassada.Count;
        var diaSemana = dia.ToString("dddd", Br).Split('-')[0];
        var masc = dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        var passadaTxt = $"{diaSemana} {(masc ? "passado" : "passada")}";

        string? sub2 = null;
        if (turnos.Count > 0)
        {
            var t = turnos[0];
            sub2 = $"Caixa {t.Id} · aberto {t.DataAbertura:HH:mm}" + (turnos[^1].DataFechamento is { } f ? $" · fechado {f:HH:mm}" : " · aberto");
        }
        var doc = new PdfDocumento("Resumo do dia", DocumentosPdf.Empresa(loja), agora, Capitalizar(dia.ToString("dddd, d 'de' MMMM 'de' yyyy", Br)), sub2 ?? "");

        doc.Quadros(new[]
        {
            new QuadroPdf("Vendido no dia", R(total), totalPassada > 0 ? $"{Var((double)(total - totalPassada) / totalPassada)} sobre {(masc ? "o" : "a")} {passadaTxt}" : "sem venda na semana passada", true),
            new QuadroPdf("Vendas", validas.Count.ToString(Br), $"{passadaTxt}: {vendasPassada.Count}"),
            new QuadroPdf("Tíquete médio", R(ticket), $"{passadaTxt}: {R(ticketPassada)}"),
            new QuadroPdf("Peças vendidas", pecas.ToString(Br), validas.Count == 0 ? "" : $"{((double)pecas / validas.Count).ToString("0.0", Br)} por venda")
        });

        // Meta
        if (meta is { Ligada: true })
        {
            var totais = await new VendaService(_fabrica).TotaisPorDiaAsync(dia.AddDays(-7 * MetaDoDia.Semanas), dia);
            var valor = MetaDoDia.Valendo(meta, totais, dia);
            if (valor > 0)
            {
                long acumulado = 0;
                DateTime? bateu = null;
                foreach (var v in validas.OrderBy(v => v.DataHora)) { acumulado += v.TotalCentavos; if (acumulado >= valor) { bateu = v.DataHora; break; } }
                doc.Aviso(bateu is { } b
                    ? $"**Meta do dia batida às {b:HH'h'mm}.** Meta de {R(valor)}; fechou em {Pct((double)total / valor)} da meta."
                    : $"**Meta do dia não batida.** Meta de {R(valor)}; ficou em {Pct((double)total / valor)} (faltaram {R(valor - total)}).");
            }
        }

        // Formas de pagamento + hora a hora
        var formas = validas.SelectMany(v => v.ValoresPorForma()).GroupBy(x => x.Forma).Select(g => (Forma: g.Key, Qtd: g.Count(), Valor: g.Sum(x => x.Valor))).OrderByDescending(x => x.Valor).ToList();
        var porHora = new long[24];
        foreach (var v in validas) porHora[v.DataHora.Hour] += v.TotalCentavos;
        var primeira = Math.Min(8, validas.Count == 0 ? 8 : validas.Min(v => v.DataHora.Hour));
        var ultima = Math.Max(20, validas.Count == 0 ? 20 : validas.Max(v => v.DataHora.Hour));
        var horas = Enumerable.Range(primeira, ultima - primeira + 1).ToList();
        var pico = total > 0 ? Array.IndexOf(porHora, porHora.Max()) : -1;
        doc.Colunas(e =>
        {
            e.Secao("Formas de pagamento");
            e.Tabela(ColunasPagamento, formas.Select(f => new[] { SelecaoPagamento.Nome(f.Forma), f.Qtd.ToString(Br), R(f.Valor), Barra(total == 0 ? 0 : (double)f.Valor / total, Pct(total == 0 ? 0 : (double)f.Valor / total)) }),
                new[] { "Total", validas.Count.ToString(Br), R(total), "" }, vazio: "Nenhuma venda no dia.");
        }, d =>
        {
            d.Secao("Hora a hora", pico >= 0 ? $"pico às {pico}h · {R(porHora[pico])}" : null);
            d.GraficoDeColunas(horas.Select(h => h.ToString(Br)).ToList(), horas.Select(h => porHora[h]).ToList(), horas.IndexOf(pico), altura: 130);
        }, reservar: 230);

        // Mais vendidos
        var itens = validas.SelectMany(v => v.Itens).GroupBy(i => i.NomeProduto)
            .Select(g => (Nome: g.Key, Qtd: g.Sum(i => i.Quantidade), Preco: g.First().PrecoUnitarioCentavos, Total: g.Sum(i => i.TotalCentavos)))
            .OrderByDescending(x => x.Total).Take(5).ToList();
        doc.Secao("Mais vendidos no dia");
        doc.Tabela(new ColunaPdf[] { new("#", 0.4), new("Produto", 4), new("Qtd.", 1, AlinhamentoPdf.Direita), new("Preço", 1.6, AlinhamentoPdf.Direita), new("Total", 1.8, AlinhamentoPdf.Direita) },
            itens.Select((x, i) => new[] { (i + 1).ToString(Br), x.Nome, x.Qtd.ToString(Br), R(x.Preco), R(x.Total) }), vazio: "Nenhuma venda no dia.");

        // Vendedores + conferência do caixa
        var vendedores = validas.GroupBy(v => ComissaoCalculo.Nome(v.Operador)).Select(g => (Nome: g.Key, Qtd: g.Count(), Total: g.Sum(v => v.TotalCentavos))).OrderByDescending(x => x.Total).ToList();
        doc.Colunas(e =>
        {
            e.Secao("Vendedores");
            e.Tabela(new ColunaPdf[] { new("Vendedor", 2), new("Vendas", 1, AlinhamentoPdf.Direita), new("Total", 1.8, AlinhamentoPdf.Direita), new("Meta", 1.2, AlinhamentoPdf.Direita) },
                vendedores.Select(x =>
                {
                    var m = meta?.DoVendedor(x.Nome) ?? 0;
                    var f = m > 0 ? (double)x.Total / m : -1;
                    return new[] { x.Nome, x.Qtd.ToString(Br), R(x.Total), f < 0 ? "§c|—" : $"§selo:{(f >= 1.05 ? "v" : f >= 1 ? "a" : "c")}|{Pct(f)}" };
                }), new[] { "Total", validas.Count.ToString(Br), R(total), "" }, vazio: "Nenhuma venda no dia.");
        }, d =>
        {
            d.Secao("Conferência do caixa (dinheiro)");
            if (turnos.Count == 0) { d.Paragrafo("O caixa não foi aberto neste dia.", cinza: true); return; }
            var linhas = new List<string[]> { new[] { "Troco de abertura", R(turnos.Sum(t => t.TrocoInicialCentavos)) } };
            var dinheiro = validas.SelectMany(v => v.ValoresPorForma()).Where(x => x.Forma == FormaPagamento.Dinheiro).Sum(x => x.Valor);
            linhas.Add(new[] { "Recebido em dinheiro", "+ " + R(dinheiro) });
            if (!movimentos.Any(m => m.Tipo == TipoMovimentoCaixa.Reforco)) linhas.Add(new[] { "Suprimento", R(0) });
            foreach (var m in movimentos)
            {
                var entra = m.Tipo is TipoMovimentoCaixa.Reforco or TipoMovimentoCaixa.EntradaAvulsa;
                var nome = m.Tipo switch { TipoMovimentoCaixa.Sangria => "Sangria", TipoMovimentoCaixa.Reforco => "Suprimento", TipoMovimentoCaixa.Despesa => "Despesa", _ => "Entrada" };
                linhas.Add(new[] { $"{nome} {m.DataHora:HH'h'mm}" + (string.IsNullOrWhiteSpace(m.Descricao) ? "" : $" ({m.Descricao})"), (entra ? "+ " : "− ") + R(m.ValorCentavos) });
            }
            var fech = fechamentos.OrderByDescending(f => f.Versao).FirstOrDefault();
            if (fech is not null)
            {
                linhas.Add(new[] { "§b|Esperado na gaveta", "§b|" + R(fech.EsperadoDinheiroCentavos) });
                linhas.Add(new[] { "Contado no fechamento", R(fech.ConferidoDinheiroCentavos) });
                var dif = fech.ConferidoDinheiroCentavos - fech.EsperadoDinheiroCentavos;
                linhas.Add(new[] { "§b|Diferença", dif == 0 ? "§vs:v|R$ 0,00|✓ Bateu" : $"§vs:{(dif < 0 ? "r" : "a")}|{R(dif)}|{(dif < 0 ? "Faltou" : "Sobrou")}" });
            }
            else linhas.Add(new[] { "§c|Caixa ainda não conferido", "" });
            d.Tabela(new ColunaPdf[] { new("", 2.6), new("", 1.6, AlinhamentoPdf.Direita) }, linhas, semCabecalho: true);
        }, reservar: 200);

        // Trocas, cancelamentos e descontos
        var canceladas = vendasDia.Where(v => v.Cancelada).ToList();
        var descontos = validas.Where(v => v.DescontoCentavos > 0).ToList();
        doc.Secao("Trocas, cancelamentos e descontos");
        doc.Tabela(new ColunaPdf[] { new("", 3), new("Quantidade", 1, AlinhamentoPdf.Direita), new("Valor", 1.6, AlinhamentoPdf.Direita) },
            new[]
            {
                new[] { "Trocas e devoluções", devolucoes.Count.ToString(Br), R(devolucoes.Sum(d => d.ValorCentavos)) },
                new[] { "Vendas canceladas (não somadas)", canceladas.Count.ToString(Br), R(canceladas.Sum(v => v.TotalCentavos)) },
                new[] { "Descontos dados", descontos.Count.ToString(Br), R(descontos.Sum(v => v.DescontoCentavos)) }
            });
        doc.Assinaturas(new[] { "Responsável pelo caixa", "Conferido por" });
        return doc.Gerar();
    }

    private static string Zerados(int n) => n == 0 ? "nenhum zerado" : $"{n} zerado{(n == 1 ? "" : "s")}";

    private static string Capitalizar(string s) => s.Length == 0 ? s : char.ToUpper(s[0], Br) + s[1..];

    // ================================================================== Vendas do período

    public async Task<byte[]> VendasDoPeriodoAsync(DateTime de, DateTime ate, ConfiguracaoLoja loja, ConfiguracaoSeguranca? cfg = null, DateTime? agora = null)
    {
        de = de.Date; ate = ate.Date;
        var dias = (ate - de).Days + 1;
        var antDe = de.AddDays(-dias); var antAte = de.AddDays(-1);
        // Mês inteiro compara com o mês anterior inteiro.
        if (de.Day == 1 && ate == de.AddMonths(1).AddDays(-1)) { antDe = de.AddMonths(-1); antAte = de.AddDays(-1); }
        await using var db = await _fabrica.CreateDbContextAsync();
        var vendas = await db.Vendas.AsNoTracking().Include(v => v.Pagamentos).Include(v => v.Itens).Where(v => !v.Cancelada && v.DataHora >= de && v.DataHora < ate.AddDays(1)).ToListAsync();
        var anteriores = await db.Vendas.AsNoTracking().Include(v => v.Pagamentos).Where(v => !v.Cancelada && v.DataHora >= antDe && v.DataHora < antAte.AddDays(1)).ToListAsync();
        var produtos = await db.Produtos.AsNoTracking().Select(p => new { p.Id, p.Categoria, p.PrecoCustoCentavos }).ToDictionaryAsync(p => p.Id);

        var total = vendas.Sum(v => v.TotalCentavos);
        var totalAnt = anteriores.Sum(v => v.TotalCentavos);
        var ticket = vendas.Count == 0 ? 0 : total / vendas.Count;
        var ticketAnt = anteriores.Count == 0 ? 0 : totalAnt / anteriores.Count;
        long Custo(ItemVenda i) => (i.CustoUnitarioCentavos ?? (produtos.TryGetValue(i.ProdutoId, out var p) ? p.PrecoCustoCentavos : 0)) * i.Quantidade;
        var custo = vendas.SelectMany(v => v.Itens).Sum(Custo);
        var lucro = total - custo;
        var mesInteiro = de.Day == 1 && ate == de.AddMonths(1).AddDays(-1);
        var pctNome = mesInteiro ? "% do mês" : "% do período";
        var nomeAnt = antDe.Day == 1 && antAte == antDe.AddMonths(1).AddDays(-1) ? antDe.ToString("MMMM", Br) : "período anterior";

        var doc = new PdfDocumento("Vendas do período", DocumentosPdf.Empresa(loja), agora, $"{de:dd/MM/yyyy} a {ate:dd/MM/yyyy}",
            nomeAnt == "período anterior" ? $"Comparado com {antDe:dd/MM} a {antAte:dd/MM}" : $"Comparado com {antDe.ToString("MMMM 'de' yyyy", Br)}");
        string Comp(long atual, long ant, string fmt) => ant == 0 ? $"{nomeAnt}: —" : $"{Var((double)(atual - ant) / ant)} · {nomeAnt}: {fmt}";
        doc.Quadros(new[]
        {
            new QuadroPdf("Faturamento", R(total), Comp(total, totalAnt, R(totalAnt)), true),
            new QuadroPdf("Vendas", vendas.Count.ToString("N0", Br), Comp(vendas.Count, anteriores.Count, anteriores.Count.ToString("N0", Br))),
            new QuadroPdf("Tíquete médio", R(ticket), Comp(ticket, ticketAnt, R(ticketAnt))),
            new QuadroPdf("Lucro bruto estimado", R(lucro), total == 0 ? "" : $"margem de {Pct((double)lucro / total, 1)}")
        });

        var porDia = Enumerable.Range(0, dias).Select(i => de.AddDays(i)).ToList();
        var valores = porDia.Select(d => vendas.Where(v => v.DataHora.Date == d).Sum(v => v.TotalCentavos)).ToList();
        var melhor = valores.Count == 0 || valores.Max() == 0 ? -1 : valores.IndexOf(valores.Max());
        var domingos = new HashSet<int>(porDia.Select((d, i) => (d, i)).Where(x => x.d.DayOfWeek == DayOfWeek.Sunday).Select(x => x.i));
        if (dias <= 62)
        {
            doc.Secao("Dia a dia", "em cinza, domingos" + (melhor >= 0 ? $" · melhor dia: {porDia[melhor].ToString("dddd", Br).Split('-')[0]} {porDia[melhor]:dd/MM}, {R(valores[melhor])}" : ""));
            doc.GraficoDeColunas(porDia.Select(d => d.Day.ToString(Br)).ToList(), valores, melhor, domingos, 95);
        }

        var formas = vendas.SelectMany(v => v.ValoresPorForma()).GroupBy(x => x.Forma).Select(g => (Nome: SelecaoPagamento.Nome(g.Key), Valor: g.Sum(x => x.Valor))).OrderByDescending(x => x.Valor).ToList();
        var categorias = vendas.SelectMany(v => v.Itens).GroupBy(i => produtos.TryGetValue(i.ProdutoId, out var p) && !string.IsNullOrWhiteSpace(p.Categoria) ? p.Categoria! : "Sem categoria")
            .Select(g => (Nome: g.Key, Valor: g.Sum(i => i.TotalCentavos))).OrderByDescending(x => x.Valor).Take(8).ToList();
        var somaItens = Math.Max(1, vendas.SelectMany(v => v.Itens).Sum(i => i.TotalCentavos));
        doc.Colunas(e =>
        {
            e.Secao("Por forma de pagamento");
            e.Tabela(new ColunaPdf[] { new("Forma", 2.2), new("Valor", 1.8, AlinhamentoPdf.Direita), new("%", 2) },
                formas.Select(f => new[] { f.Nome, R(f.Valor), Barra(total == 0 ? 0 : (double)f.Valor / total, Pct(total == 0 ? 0 : (double)f.Valor / total)) }),
                new[] { "Total", R(total), "" }, vazio: "Nenhuma venda no período.");
        }, d =>
        {
            d.Secao("Por categoria");
            d.Tabela(new ColunaPdf[] { new("Categoria", 2.2), new("Valor", 1.8, AlinhamentoPdf.Direita), new("%", 2) },
                categorias.Select(c => new[] { c.Nome, R(c.Valor), Barra((double)c.Valor / somaItens, Pct((double)c.Valor / somaItens)) }), vazio: "Nenhuma venda no período.");
        }, reservar: 220);

        cfg ??= SegurancaAtual?.Invoke() ?? new ConfiguracaoSeguranca();
        var comissoes = ComissaoCalculo.Calcular(vendas, Array.Empty<(string?, long)>(), cfg);
        var pctPadrao = cfg.ComissaoPadraoPercent;
        doc.Secao("Por vendedor");
        doc.Tabela(new ColunaPdf[]
            {
                new("Vendedor", 2), new("Vendas", 1, AlinhamentoPdf.Direita), new("Total", 1.7, AlinhamentoPdf.Direita), new("Tíquete médio", 1.6, AlinhamentoPdf.Direita),
                new(pctNome, 1.3, AlinhamentoPdf.Direita), new($"Comissão{(pctPadrao > 0 ? $" ({pctPadrao.ToString("0.##", Br)}%)" : "")}", 1.6, AlinhamentoPdf.Direita)
            },
            comissoes.OrderByDescending(c => c.VendidoCentavos).Select(c => new[]
            {
                c.Vendedor, c.Vendas.ToString(Br), R(c.VendidoCentavos), R(c.Vendas == 0 ? 0 : c.VendidoCentavos / c.Vendas),
                Pct(total == 0 ? 0 : (double)c.VendidoCentavos / total, 1), R(c.ComissaoCentavos)
            }),
            new[] { "Total", vendas.Count.ToString("N0", Br), R(total), R(ticket), "100%", R(comissoes.Sum(c => c.ComissaoCentavos)) }, vazio: "Nenhuma venda no período.");

        var top = vendas.SelectMany(v => v.Itens).GroupBy(i => i.NomeProduto)
            .Select(g => (Nome: g.Key, Qtd: g.Sum(i => i.Quantidade), Preco: g.First().PrecoUnitarioCentavos, Total: g.Sum(i => i.TotalCentavos)))
            .OrderByDescending(x => x.Total).Take(10).ToList();
        doc.Secao("Os 10 mais vendidos");
        doc.Tabela(new ColunaPdf[] { new("#", 0.4), new("Produto", 3.6), new("Qtd.", 1, AlinhamentoPdf.Direita), new("Preço", 1.4, AlinhamentoPdf.Direita), new("Total", 1.6, AlinhamentoPdf.Direita), new(pctNome, 1.2, AlinhamentoPdf.Direita) },
            top.Select((x, i) => new[] { (i + 1).ToString(Br), x.Nome, x.Qtd.ToString(Br), R(x.Preco), R(x.Total), Pct((double)x.Total / Math.Max(1, total), 1) }), vazio: "Nenhuma venda no período.");
        return doc.Gerar();
    }

    // ================================================================== Estoque

    private sealed record LinhaEstoque(Produto P, string Tamanho, int Estoque, string? Codigo, int Minimo);

    /// <summary>Uma linha por tamanho (estoque e mínimo do produto repartido: o mínimo vale para o produto inteiro quando há um tamanho só).</summary>
    private static List<LinhaEstoque> Linhas(List<Produto> produtos, List<ProdutoTamanho> tamanhos)
    {
        var porProduto = tamanhos.GroupBy(t => t.ProdutoId).ToDictionary(g => g.Key, g => g.OrderBy(t => t.Ordem).ToList());
        var r = new List<LinhaEstoque>();
        foreach (var p in produtos)
        {
            if (porProduto.TryGetValue(p.Id, out var ts) && ts.Count > 1)
            {
                var minimo = (int)Math.Ceiling((double)p.EstoqueMinimo / ts.Count);
                r.AddRange(ts.Select(t => new LinhaEstoque(p, t.Tamanho, t.Estoque, t.CodigoBarras ?? p.CodigoBarras, minimo)));
            }
            else r.Add(new LinhaEstoque(p, ts?.FirstOrDefault()?.Tamanho ?? Tamanhos.SemTamanho, p.EstoqueAtual, ts?.FirstOrDefault()?.CodigoBarras ?? p.CodigoBarras, p.EstoqueMinimo));
        }
        return r;
    }

    private async Task<(List<Produto> Produtos, List<LinhaEstoque> Linhas, Dictionary<(int, string), int> Vendeu30)> CarregarEstoqueAsync(PdvDbContext db, DateTime hoje)
    {
        var produtos = await db.Produtos.AsNoTracking().Where(p => p.Ativo && p.EstoqueAtual != Produto.EstoqueVirtual).ToListAsync();
        var ids = produtos.Select(p => p.Id).ToHashSet();
        var tamanhos = (await db.TamanhosProduto.AsNoTracking().ToListAsync()).Where(t => ids.Contains(t.ProdutoId)).ToList();
        var desde = hoje.Date.AddDays(-30);
        var itens = await (from i in db.ItensVenda.AsNoTracking() join v in db.Vendas on i.VendaId equals v.Id
                           where v.DataHora >= desde && !v.Cancelada select new { i.ProdutoId, i.Tamanho, i.Quantidade }).ToListAsync();
        var vendeu = itens.GroupBy(i => (i.ProdutoId, i.Tamanho)).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantidade));
        return (produtos, Linhas(produtos, tamanhos), vendeu);
    }

    private static int Vendeu(Dictionary<(int, string), int> v, LinhaEstoque l) =>
        v.TryGetValue((l.P.Id, l.Tamanho), out var q) ? q : 0;

    public async Task<byte[]> PosicaoDeEstoqueAsync(ConfiguracaoLoja loja, DateTime? agora = null)
    {
        var hoje = (agora ?? DateTime.Now).Date;
        await using var db = await _fabrica.CreateDbContextAsync();
        var (produtos, linhas, vendeu) = await CarregarEstoqueAsync(db, hoje);
        var pecas = produtos.Sum(p => Math.Max(0, p.EstoqueAtual));
        var custo = produtos.Sum(p => Math.Max(0, p.EstoqueAtual) * p.PrecoCustoCentavos);
        var venda = produtos.Sum(p => Math.Max(0, p.EstoqueAtual) * p.PrecoVendaCentavos);
        var abaixo = linhas.Where(l => l.Minimo > 0 && l.Estoque < l.Minimo).ToList();
        var zerados = abaixo.Count(l => l.Estoque <= 0);

        var doc = new PdfDocumento("Posição de estoque", DocumentosPdf.Empresa(loja), agora, "Em " + (agora ?? DateTime.Now).ToString("dd/MM/yyyy 'às' HH:mm", Br), "Estoque da loja · todas as categorias");
        doc.Quadros(new[]
        {
            new QuadroPdf("Peças em estoque", pecas.ToString("N0", Br), $"em {produtos.Count} produtos"),
            new QuadroPdf("Valor de custo", R(custo), "o que foi pago"),
            new QuadroPdf("Valor de venda", R(venda), $"margem possível: {R(venda - custo)}", true),
            new QuadroPdf("Abaixo do mínimo", abaixo.Count.ToString(Br), Zerados(zerados), CorValor: abaixo.Count > 0 ? "vermelho" : null)
        });

        var cats = produtos.GroupBy(p => string.IsNullOrWhiteSpace(p.Categoria) ? "Sem categoria" : p.Categoria!.Trim())
            .Select(g => (Nome: g.Key, Prod: g.Count(), Pecas: g.Sum(p => Math.Max(0, p.EstoqueAtual)), Custo: g.Sum(p => Math.Max(0, p.EstoqueAtual) * p.PrecoCustoCentavos), Venda: g.Sum(p => Math.Max(0, p.EstoqueAtual) * p.PrecoVendaCentavos)))
            .OrderByDescending(c => c.Venda).ToList();
        doc.Secao("Por categoria");
        doc.Tabela(new ColunaPdf[] { new("Categoria", 2), new("Produtos", 1, AlinhamentoPdf.Direita), new("Peças", 1, AlinhamentoPdf.Direita), new("Custo", 1.8, AlinhamentoPdf.Direita), new("Venda", 1.8, AlinhamentoPdf.Direita), new("% do valor", 1.7) },
            cats.Select(c => new[] { c.Nome, c.Prod.ToString(Br), c.Pecas.ToString("N0", Br), R(c.Custo), R(c.Venda), Barra(venda == 0 ? 0 : (double)c.Venda / venda, Pct(venda == 0 ? 0 : (double)c.Venda / venda, 1)) }),
            new[] { "Total", produtos.Count.ToString(Br), pecas.ToString("N0", Br), R(custo), R(venda), "" });

        doc.Secao("Abaixo do mínimo", $"{abaixo.Count} produtos · a compra sugerida está na Lista de reposição");
        doc.Tabela(new ColunaPdf[] { new("Produto", 3), new("Tam./cor", 1.3), new("Estoque", 0.9, AlinhamentoPdf.Direita), new("Mínimo", 0.9, AlinhamentoPdf.Direita), new("Vendeu 30 dias", 1.3, AlinhamentoPdf.Direita), new("Situação", 1.1, AlinhamentoPdf.Centro) },
            abaixo.OrderBy(l => l.Estoque <= 0 ? 0 : (double)l.Estoque / l.Minimo <= 0.4 ? 1 : 2).ThenBy(l => l.P.Nome)
                .Select(l => new[] { l.P.Nome, Tam(l.Tamanho), l.Estoque.ToString(Br), l.Minimo.ToString(Br), Vendeu(vendeu, l).ToString(Br),
                    l.Estoque <= 0 ? "§selo:r|Zerado" : (double)l.Estoque / l.Minimo <= 0.4 ? "§selo:r|Crítico" : "§selo:a|Baixo" }),
            vazio: "Nenhum produto abaixo do mínimo.");

        // Parados: com estoque e sem venda há mais de 90 dias.
        var desde90 = hoje.AddDays(-90);
        var ultimas = (await (from i in db.ItensVenda.AsNoTracking() join v in db.Vendas on i.VendaId equals v.Id
                              where !v.Cancelada select new { i.ProdutoId, v.DataHora }).ToListAsync())
            .GroupBy(x => x.ProdutoId).ToDictionary(g => g.Key, g => g.Max(x => x.DataHora));
        var entradas = (await db.Movimentacoes.AsNoTracking().Select(m => new { m.ProdutoId, m.DataHora }).ToListAsync())
            .GroupBy(m => m.ProdutoId).ToDictionary(g => g.Key, g => g.Min(m => m.DataHora));
        var parados = produtos.Where(p => p.EstoqueAtual > 0 && !(ultimas.TryGetValue(p.Id, out var u) && u >= desde90)
                                          && (!entradas.TryGetValue(p.Id, out var e) || e < desde90))
            .Select(p => (P: p, Valor: p.EstoqueAtual * p.PrecoCustoCentavos, Ultima: ultimas.TryGetValue(p.Id, out var u) ? u : (DateTime?)null))
            .OrderByDescending(x => x.Valor).ToList();
        doc.Secao("Parados há mais de 90 dias", parados.Count == 0 ? null : $"{parados.Count} produtos · {R(parados.Sum(x => x.Valor))} parados a preço de custo");
        doc.Tabela(new ColunaPdf[] { new("Produto", 3.2), new("Categoria", 1.6), new("Estoque", 0.9, AlinhamentoPdf.Direita), new("Última venda", 1.4), new("Valor parado", 1.4, AlinhamentoPdf.Direita) },
            parados.Take(30).Select(x => new[] { x.P.Nome, x.P.Categoria ?? "", x.P.EstoqueAtual.ToString(Br), x.Ultima?.ToString("dd/MM/yyyy", Br) ?? "nunca vendeu", R(x.Valor) }),
            vazio: "Nenhum produto parado há mais de 90 dias.");
        return doc.Gerar();
    }

    public async Task<byte[]> ListaDeReposicaoAsync(ConfiguracaoLoja loja, DateTime? agora = null)
    {
        var hoje = (agora ?? DateTime.Now).Date;
        await using var db = await _fabrica.CreateDbContextAsync();
        var (_, linhas, vendeu) = await CarregarEstoqueAsync(db, hoje);
        var compras = await (from i in db.ItensCompra.AsNoTracking() join c in db.Compras on i.CompraId equals c.Id
                             where !c.Cancelada
                             select new { i.ProdutoId, i.CustoUnitarioCentavos, c.DataHora, Nome = c.Fornecedor != null ? c.Fornecedor.Nome : null, Tel = c.Fornecedor != null ? c.Fornecedor.Telefone : null, Min = c.Fornecedor != null ? c.Fornecedor.PedidoMinimoCentavos : 0L })
            .ToListAsync();
        var ultima = compras.GroupBy(c => c.ProdutoId).ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.DataHora).First());

        var repor = linhas.Where(l => l.Minimo > 0 && l.Estoque < l.Minimo).Select(l =>
        {
            var v30 = Vendeu(vendeu, l);
            var sugerida = Math.Max(1, v30 + l.Minimo - Math.Max(0, l.Estoque));
            var u = ultima.TryGetValue(l.P.Id, out var c) ? c : null;
            var custo = u?.CustoUnitarioCentavos ?? l.P.PrecoCustoCentavos;
            var dura = l.Estoque <= 0 ? -1 : v30 == 0 ? 999 : Math.Max(1, (int)Math.Floor(l.Estoque / (v30 / 30.0)));
            return (L: l, V30: v30, Sug: sugerida, Custo: custo, Dura: dura, Forn: u?.Nome ?? "Sem fornecedor", Tel: u?.Tel, Min: u?.Min ?? 0L);
        }).ToList();
        var totalCusto = repor.Sum(r => r.Sug * r.Custo);
        var fornecedores = repor.GroupBy(r => r.Forn).OrderBy(g => g.Key == "Sem fornecedor").ThenByDescending(g => g.Sum(r => r.Sug * r.Custo)).ToList();

        var doc = new PdfDocumento("Lista de reposição", DocumentosPdf.Empresa(loja), agora, "Em " + (agora ?? DateTime.Now).ToString("dd/MM/yyyy 'às' HH:mm", Br), "Produtos abaixo do mínimo, por fornecedor");
        doc.Quadros(new[]
        {
            new QuadroPdf("Produtos a repor", repor.Count.ToString(Br), Zerados(repor.Count(r => r.L.Estoque <= 0))),
            new QuadroPdf("Peças sugeridas", repor.Sum(r => r.Sug).ToString("N0", Br), "para 30 dias de venda"),
            new QuadroPdf("Custo estimado", R(totalCusto), "pelo último custo pago", true),
            new QuadroPdf("Fornecedores", fornecedores.Count(g => g.Key != "Sem fornecedor").ToString(Br), "um pedido para cada")
        });
        doc.Aviso("**Como a quantidade é sugerida:** o que vendeu nos últimos 30 dias, mais o estoque mínimo, menos o que já tem. \"Dura\" é quantos dias o estoque atual aguenta no ritmo de venda. A quantidade pode ser mudada antes de imprimir.");
        if (repor.Count == 0) doc.Paragrafo("Nenhum produto abaixo do estoque mínimo.", cinza: true);
        foreach (var g in fornecedores)
        {
            doc.Secao(g.Key, g.First().Tel);
            doc.Tabela(new ColunaPdf[]
                {
                    new("Produto", 2.6), new("Tam./cor", 0.9), new("Estoque", 0.8, AlinhamentoPdf.Direita), new("Mínimo", 0.8, AlinhamentoPdf.Direita),
                    new("Vendeu 30d", 1.1, AlinhamentoPdf.Direita), new("Dura", 1, AlinhamentoPdf.Centro), new("Comprar", 0.9, AlinhamentoPdf.Direita),
                    new("Custo un.", 1.1, AlinhamentoPdf.Direita), new("Subtotal", 1.5, AlinhamentoPdf.Direita)
                },
                g.OrderBy(r => r.Dura).Select(r => new[]
                {
                    r.L.P.Nome, Tam(r.L.Tamanho), r.L.Estoque.ToString(Br), r.L.Minimo.ToString(Br), r.V30.ToString(Br),
                    r.Dura < 0 ? "§selo:r|zerado" : r.Dura >= 999 ? "§c|—" : $"§selo:{(r.Dura <= 3 ? "r" : "a")}|{r.Dura} dia{(r.Dura == 1 ? "" : "s")}",
                    "§b|" + r.Sug.ToString(Br), R(r.Custo), R(r.Sug * r.Custo)
                }),
                new[] { $"Total {g.Key}", "", "", "", "", "", g.Sum(r => r.Sug).ToString(Br), "", R(g.Sum(r => r.Sug * r.Custo)) });
            var minimo = g.First().Min;
            if (minimo > 0)
            {
                var soma = g.Sum(r => r.Sug * r.Custo);
                doc.Paragrafo(soma >= minimo
                    ? $"Pedido mínimo deste fornecedor: {R(minimo)}. Este pedido já passa do mínimo."
                    : $"Pedido mínimo deste fornecedor: {R(minimo)}. Faltam {R(minimo - soma)} para chegar nele.", cinza: true);
            }
        }
        doc.Assinaturas(new[] { "Conferido por", "Pedido feito por" });
        return doc.Gerar();
    }

    public async Task<byte[]> FolhaDeInventarioAsync(ConfiguracaoLoja loja, bool aCegas = false, DateTime? agora = null)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var (produtos, linhas, _) = await CarregarEstoqueAsync(db, (agora ?? DateTime.Now).Date);
        var cats = produtos.Select(p => p.Categoria).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().Count();
        var doc = new PdfDocumento("Folha de inventário", DocumentosPdf.Empresa(loja), agora,
            $"{linhas.Count} itens · {(cats == 0 ? "todas as categorias" : cats + " categorias")}{(aCegas ? " · contagem às cegas" : "")}",
            "Gerada em " + (agora ?? DateTime.Now).ToString("dd/MM/yyyy 'às' HH:mm", Br), "folha de contagem");
        doc.CamposParaEscrever(new (string, double)[] { ("Data da contagem:", 1), ("Quem contou:", 1.4), ("Prateleira / setor:", 1) });
        doc.Aviso("Conte cada item e escreva a quantidade em **Contado**. A coluna **Diferença** é preenchida depois, no Nexus, ao lançar a contagem." +
                  (aCegas ? " Esta folha é para contagem às cegas: sai sem a coluna \"No sistema\"." : " Para contagem às cegas, a folha sai sem a coluna \"No sistema\"."));
        var comLocal = linhas.Any(l => !string.IsNullOrWhiteSpace(l.P.Local));
        var colunas = new List<ColunaPdf> { new("#", 0.4), new("Código", 1.6), new("Produto", 2.6), new("Tam./cor", 0.9) };
        if (comLocal) colunas.Add(new("Local", 1.1));
        if (!aCegas) colunas.Add(new("No sistema", 1, AlinhamentoPdf.Direita));
        colunas.Add(new("Contado", 1.1, AlinhamentoPdf.Centro));
        colunas.Add(new("Diferença", 1.1, AlinhamentoPdf.Centro));
        var ordenadas = linhas.OrderBy(l => l.P.Categoria).ThenBy(l => l.P.Nome).ThenBy(l => l.Tamanho).ToList();
        doc.Tabela(colunas, ordenadas.Select((l, i) =>
        {
            var c = new List<string> { (i + 1).ToString(Br), "§c|" + (l.Codigo ?? l.P.CodigoInterno ?? ""), l.P.Nome, Tam(l.Tamanho) };
            if (comLocal) c.Add(l.P.Local ?? "");
            if (!aCegas) c.Add(l.Estoque.ToString(Br));
            c.Add("§caixa"); c.Add("§caixa");
            return c.ToArray();
        }), alturaLinha: 26, vazio: "Nenhum produto com estoque.");
        doc.Assinaturas(new[] { "Contado por", "Conferido por" });
        return doc.Gerar();
    }

    // ================================================================== Cliente

    private static (List<TituloAReceber> Vencidos, TituloAReceber? Proximo) Situacao(ContaCliente conta, DateTime hoje)
    {
        var abertos = conta.Titulos.Where(t => !t.Quitado).OrderBy(t => t.Vencimento).ToList();
        return (abertos.Where(t => t.VencidoEm(hoje)).ToList(), abertos.FirstOrDefault(t => !t.VencidoEm(hoje)));
    }

    private static string SeloTitulo(TituloAReceber t, DateTime hoje)
    {
        var dias = (t.Vencimento.Date - hoje.Date).Days;
        return dias < 0 ? $"§selo:r|Vencida há {-dias} dia{(dias == -1 ? "" : "s")}" : dias <= 7 ? $"§selo:a|Vence {(dias == 0 ? "hoje" : $"em {dias} dia{(dias == 1 ? "" : "s")}")}" : "A vencer";
    }

    public async Task<byte[]> FichaDoClienteAsync(int clienteId, ConfiguracaoLoja loja, DateTime? agora = null)
    {
        var hoje = (agora ?? DateTime.Now).Date;
        await using var db = await _fabrica.CreateDbContextAsync();
        var c = await db.Clientes.AsNoTracking().FirstAsync(x => x.Id == clienteId);
        var vendas = await db.Vendas.AsNoTracking().Include(v => v.Pagamentos).Include(v => v.Itens).Where(v => v.ClienteId == clienteId).OrderByDescending(v => v.DataHora).ToListAsync();
        var validas = vendas.Where(v => !v.Cancelada).ToList();
        var conta = await ClienteService.ContaAsync(db, clienteId);
        var trocas = await db.Devolucoes.AsNoTracking().Where(d => d.ClienteId == clienteId).OrderByDescending(d => d.DataHora).Take(5).ToListAsync();
        var mediaLoja = await db.Vendas.AsNoTracking().Include(v => v.Pagamentos).Where(v => !v.Cancelada).Select(v => (long?)v.TotalCentavos).AverageAsync() ?? 0;

        var total = validas.Sum(v => v.TotalCentavos);
        var ticket = validas.Count == 0 ? 0 : total / validas.Count;
        var datas = validas.Select(v => v.DataHora.Date).Distinct().OrderBy(d => d).ToList();
        var intervalo = datas.Count < 2 ? (double?)null : (datas[^1] - datas[0]).TotalDays / (datas.Count - 1);
        var (vencidos, _) = Situacao(conta, hoje);
        var vencido = vencidos.Sum(t => t.SaldoCentavos);
        var disponivel = Math.Max(0, c.LimiteCreditoCentavos - conta.SaldoDevedorCentavos);

        var doc = new PdfDocumento("Ficha do cliente", DocumentosPdf.Empresa(loja), agora, $"Cliente nº {c.Id:0000}", null, "uso interno da loja");
        doc.Pessoa(c.Nome, c.DataCadastro == default ? "Cliente" : $"Cliente desde {c.DataCadastro:dd/MM/yyyy} ·", c.Ativo ? "Ativo" : "Desativado", c.Ativo ? "v" : "c");
        string Niver()
        {
            if (c.DataNascimento is not { } n) return "—";
            var prox = new DateTime(hoje.Year, n.Month, Math.Min(n.Day, DateTime.DaysInMonth(hoje.Year, n.Month)));
            if (prox < hoje) prox = prox.AddYears(1);
            var meses = (prox.Year - hoje.Year) * 12 + prox.Month - hoje.Month;
            return $"{n:dd/MM/yyyy} (aniversário {(prox == hoje ? "hoje" : meses == 0 ? "este mês" : $"em {meses} {(meses == 1 ? "mês" : "meses")}")})";
        }
        var campos = new List<(string, string)>
        {
            (ValidadorDocumento.SoDigitos(c.Documento).Length == 14 ? "CNPJ" : "CPF", string.IsNullOrWhiteSpace(c.Documento) ? "—" : c.DocumentoFormatado), ("Nascimento", Niver()),
            ("Telefone / WhatsApp", string.IsNullOrWhiteSpace(c.Telefone) ? "—" : c.Telefone!),
            ("Endereço", string.IsNullOrWhiteSpace(c.EnderecoCompleto) ? "—" : c.EnderecoCompleto), ("E-mail", string.IsNullOrWhiteSpace(c.Email) ? "—" : c.Email!)
        };
        if (!string.IsNullOrWhiteSpace(c.Observacao)) campos.Add(("Observação", c.Observacao!));
        doc.Campos(campos, 3);
        doc.Quadros(new[]
        {
            new QuadroPdf("Total comprado", R(total), $"em {validas.Count} compra{(validas.Count == 1 ? "" : "s")}", true),
            new QuadroPdf("Tíquete médio", R(ticket), $"a média da loja é {R((long)mediaLoja)}"),
            new QuadroPdf("Última compra", validas.Count == 0 ? "—" : validas[0].DataHora.ToString("dd/MM/yyyy", Br),
                validas.Count == 0 ? "" : $"há {(hoje - validas[0].DataHora.Date).Days} dias · {R(validas[0].TotalCentavos)}"),
            new QuadroPdf("Compra a cada", intervalo is { } d ? (Math.Round(d) <= 1 ? "1 dia" : $"{Math.Round(d):0} dias") : "—", intervalo is null ? "precisa de 2 compras" : "em média")
        });

        var costuma = validas.SelectMany(v => v.Itens).GroupBy(i => (i.NomeProduto, i.Tamanho)).Select(g => (g.Key.NomeProduto, g.Key.Tamanho, Vezes: g.Count()))
            .OrderByDescending(x => x.Vezes).Take(5).ToList();
        var formas = validas.SelectMany(v => v.Partes().Select(pt => pt.Forma)).GroupBy(f => f).Select(g => (Nome: SelecaoPagamento.Nome(g.Key), F: (double)g.Count() / Math.Max(1, validas.Count))).OrderByDescending(x => x.F).Take(2).ToList();
        doc.Colunas(e =>
        {
            e.Secao("Conta a prazo");
            var linhas = new List<string[]>
            {
                new[] { "Limite de crédito", R(c.LimiteCreditoCentavos) },
                new[] { $"Em aberto ({conta.Titulos.Count(t => !t.Quitado)} venda{(conta.Titulos.Count(t => !t.Quitado) == 1 ? "" : "s")})", R(conta.SaldoDevedorCentavos) },
                new[] { "Vencido", vencido > 0 ? $"§selo:r|{R(vencido)} · {(hoje - vencidos.Min(t => t.Vencimento).Date).Days} dias" : "R$ 0,00" },
                new[] { "Disponível para comprar", "§b|" + R(disponivel) }
            };
            if (c.CreditoCentavos > 0) linhas.Add(new[] { "Crédito a favor (na loja)", R(c.CreditoCentavos) });
            e.Tabela(new ColunaPdf[] { new("", 2.4), new("", 1.6, AlinhamentoPdf.Direita) }, linhas, semCabecalho: true);
            e.Paragrafo("O detalhe das vendas a prazo está no Extrato da conta do cliente.", tamanho: 8.5, cinza: true);
        }, d =>
        {
            d.Secao($"O que {(c.Nome.Trim().EndsWith('a') ? "ela" : "o cliente")} costuma levar");
            d.Tabela(new ColunaPdf[] { new("Produto", 2.4), new("Tamanho", 1.2), new("Vezes", 0.8, AlinhamentoPdf.Direita) },
                costuma.Select(x => new[] { x.NomeProduto, Tam(x.Tamanho), x.Vezes.ToString(Br) }), vazio: "Ainda não comprou.");
            if (formas.Count > 0) d.Paragrafo("Paga mais com: " + string.Join(" e ", formas.Select(f => $"{f.Nome} ({Pct(f.F)})")) + ".", tamanho: 8.5, cinza: true);
        }, reservar: 200);

        doc.Secao("Últimas compras");
        doc.Tabela(new ColunaPdf[] { new("Data", 1.1), new("Venda", 0.9), new("Itens", 4), new("Pagamento", 1.4), new("Valor", 1.2, AlinhamentoPdf.Direita) },
            vendas.Take(10).Select(v => new[]
            {
                v.DataHora.ToString("dd/MM/yyyy", Br), $"nº {v.Id}",
                string.Join(", ", v.Itens.Select(i => i.NomeProduto + (i.Tamanho == Tamanhos.SemTamanho ? "" : " " + i.Tamanho) + (i.Quantidade > 1 ? $" ×{i.Quantidade}" : ""))),
                v.Cancelada ? "§selo:r|Cancelada" : Forma(v), R(v.TotalCentavos)
            }), vazio: "Ainda não comprou.");
        if (trocas.Count > 0)
        {
            doc.Secao("Trocas");
            doc.Tabela(new ColunaPdf[] { new("Data", 1.1), new("Venda", 0.9), new("Motivo", 4), new("Valor", 1.2, AlinhamentoPdf.Direita) },
                trocas.Select(t => new[] { t.DataHora.ToString("dd/MM/yyyy", Br), $"nº {t.VendaId}", t.Motivo, R(t.ValorCentavos) }));
        }
        var notas = (await db.AnotacoesCliente.AsNoTracking().Where(n => n.ClienteId == clienteId).ToListAsync()).OrderByDescending(n => n.CriadoEm).Take(15).ToList();
        if (notas.Count > 0)
        {
            doc.Secao("Anotações");
            doc.Tabela(new ColunaPdf[] { new("Quando", 1.5), new("Quem", 1.1), new("Anotação", 4.6) },
                notas.Select(n => new[] { n.CriadoEm.ToString("dd/MM/yyyy HH:mm", Br), n.Operador ?? "—", n.Texto + (n.VendaId is int vid ? $" (venda nº {vid})" : "") }));
        }
        return doc.Gerar();
    }

    private static bool[,]? QrPix(ConfiguracaoLoja loja, long valor)
    {
        if (GeradorQr is null || string.IsNullOrWhiteSpace(loja.ChavePix)) return null;
        try { return GeradorQr(PixCopiaECola.Montar(loja.ChavePix!, loja.NomeLoja, loja.CidadeUf ?? "", valor)); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return null; }
    }

    private static string ComoPagarNaLoja(ConfiguracaoLoja loja) =>
        "Dinheiro, cartão ou Pix" + (string.IsNullOrWhiteSpace(loja.HorarioFuncionamento) ? "." : $", {loja.HorarioFuncionamento!.Trim().TrimEnd('.')}.");

    private static string Contato(ConfiguracaoLoja loja)
    {
        var zap = !string.IsNullOrWhiteSpace(loja.WhatsApp) ? loja.WhatsApp : loja.Telefone;
        return string.IsNullOrWhiteSpace(zap) ? "" : $" Depois, mande o comprovante pelo WhatsApp {zap!.Trim()}.";
    }

    public async Task<byte[]> ExtratoAsync(int clienteId, ConfiguracaoLoja loja, DateTime? agora = null)
    {
        var hoje = (agora ?? DateTime.Now).Date;
        await using var db = await _fabrica.CreateDbContextAsync();
        var c = await db.Clientes.AsNoTracking().FirstAsync(x => x.Id == clienteId);
        var conta = await ClienteService.ContaAsync(db, clienteId);
        var pagamentos = await db.PagamentosCliente.AsNoTracking().Where(p => p.ClienteId == clienteId).OrderBy(p => p.DataHora).ToListAsync();
        var (vencidos, proximo) = Situacao(conta, hoje);
        var vencido = vencidos.Sum(t => t.SaldoCentavos);
        var abertos = conta.Titulos.Where(t => !t.Quitado).OrderBy(t => t.Vencimento).ToList();

        var doc = new PdfDocumento("Extrato da sua conta", DocumentosPdf.Empresa(loja), agora, $"{c.Nome} · cliente nº {c.Id:0000}", $"Posição em {hoje:dd/MM/yyyy}");
        doc.Quadros(new[]
        {
            new QuadroPdf("Total em aberto", R(conta.SaldoDevedorCentavos), $"{abertos.Count} venda{(abertos.Count == 1 ? "" : "s")} a prazo", true),
            new QuadroPdf("Vencido", R(vencido), vencido > 0 ? $"desde {vencidos.Min(t => t.Vencimento):dd/MM/yyyy}" : "nada vencido", CorValor: vencido > 0 ? "vermelho" : null),
            new QuadroPdf("Próximo vencimento", proximo is null ? "—" : proximo.Vencimento.ToString("dd/MM/yyyy", Br), proximo is null ? "" : R(proximo.SaldoCentavos)),
            new QuadroPdf("Disponível para comprar", R(Math.Max(0, c.LimiteCreditoCentavos - conta.SaldoDevedorCentavos)), $"limite de {R(c.LimiteCreditoCentavos)}")
        });
        doc.Secao("Vendas em aberto");
        doc.Tabela(new ColunaPdf[] { new("Venda", 1), new("Data da compra", 1.3), new("Vencimento", 1.3), new("Situação", 1.8, AlinhamentoPdf.Centro), new("Valor", 1.2, AlinhamentoPdf.Direita) },
            abertos.Select(t => new[] { $"nº {t.VendaId}", t.DataVenda.ToString("dd/MM/yyyy", Br), t.Vencimento.ToString("dd/MM/yyyy", Br), SeloTitulo(t, hoje), R(t.SaldoCentavos) }),
            new[] { "Total em aberto", "", "", "", R(conta.SaldoDevedorCentavos) }, vazio: "Nenhuma conta em aberto. Obrigado!");

        // Movimentação dos últimos 90 dias: compras a prazo e pagamentos, com o saldo devedor depois de cada um.
        var inicio = hoje.AddDays(-90);
        var eventos = conta.Titulos.Select(t => (Data: t.DataVenda, Desc: $"Compra a prazo, venda nº {t.VendaId}", Compra: t.TotalCentavos, Pago: 0L))
            .Concat(pagamentos.Select(p => (Data: p.DataHora, Desc: $"Pagamento · {SelecaoPagamento.Nome(p.Forma)}", Compra: 0L, Pago: p.ValorCentavos)))
            .OrderBy(e => e.Data).ToList();
        var saldoAnterior = eventos.Where(e => e.Data < inicio).Sum(e => e.Compra - e.Pago);
        var linhas = new List<string[]>();
        var saldo = saldoAnterior;
        if (saldoAnterior != 0) linhas.Add(new[] { inicio.ToString("dd/MM/yyyy", Br), "Saldo anterior", "", "", R(saldoAnterior) });
        foreach (var e in eventos.Where(e => e.Data >= inicio))
        {
            saldo += e.Compra - e.Pago;
            linhas.Add(new[] { e.Data.ToString("dd/MM/yyyy", Br), e.Desc, e.Compra > 0 ? R(e.Compra) : "", e.Pago > 0 ? R(e.Pago) : "", R(Math.Max(0, saldo)) });
        }
        doc.Secao("Movimentação dos últimos 90 dias");
        doc.Tabela(new ColunaPdf[] { new("Data", 1.1), new("Descrição", 3.6), new("Compra", 1.2, AlinhamentoPdf.Direita), new("Pagamento", 1.2, AlinhamentoPdf.Direita), new("Saldo devedor", 1.3, AlinhamentoPdf.Direita) },
            linhas, new[] { $"Saldo devedor em {hoje:dd/MM/yyyy}", "", "", "", R(conta.SaldoDevedorCentavos) }, vazio: "Nenhuma movimentação nos últimos 90 dias.");
        if (c.CreditoCentavos > 0)
            doc.Aviso($"Você também tem **{R(c.CreditoCentavos)} de crédito** na loja, que pode ser usado em qualquer compra ou para abater uma conta.");

        var paraPagar = vencido + (proximo?.SaldoCentavos ?? 0);
        var blocos = new List<(string, string, string)>();
        if (!string.IsNullOrWhiteSpace(loja.ChavePix))
            blocos.Add(("Pix", "Chave: " + loja.ChavePix!.Trim(), (paraPagar > 0 ? $"Escaneie o código para pagar {(vencido > 0 ? "o que venceu e o próximo" : "o próximo vencimento")}: {R(paraPagar)}." : "Use a chave acima.") + Contato(loja)));
        blocos.Add(("Na loja", "", ComoPagarNaLoja(loja)));
        doc.Secao("Como pagar");
        doc.QuadroDePagamento(paraPagar > 0 ? QrPix(loja, paraPagar) : null, blocos);
        return doc.Gerar();
    }

    public async Task<byte[]> LembreteAsync(int clienteId, ConfiguracaoLoja loja, DateTime? agora = null)
    {
        var hoje = (agora ?? DateTime.Now).Date;
        await using var db = await _fabrica.CreateDbContextAsync();
        var c = await db.Clientes.AsNoTracking().FirstAsync(x => x.Id == clienteId);
        var conta = await ClienteService.ContaAsync(db, clienteId);
        var (vencidos, proximo) = Situacao(conta, hoje);
        var lista = vencidos.ToList();
        if (proximo is not null && (proximo.Vencimento.Date - hoje).Days <= 7) lista.Add(proximo);
        var valor = lista.Sum(t => t.SaldoCentavos);
        var cidade = string.IsNullOrWhiteSpace(loja.CidadeUf) ? "" : loja.CidadeUf!.Split('/')[0].Trim() + ", ";

        var doc = new PdfDocumento("Lembrete de pagamento", DocumentosPdf.Empresa(loja), agora, cidade + hoje.ToString("d 'de' MMMM 'de' yyyy", Br), "");
        doc.Paragrafo($"Olá, **{PrimeiroNome(c.Nome)}**!", tamanho: 10.5);
        if (lista.Count == 0)
        {
            doc.Paragrafo("Passando para avisar que a sua conta aqui na loja está em dia. Obrigado pela confiança!", tamanho: 10.5);
        }
        else
        {
            doc.Paragrafo("Passando para lembrar, com carinho, das contas da sua compra aqui na loja. Pode ser só um esquecimento, acontece com todo mundo.", tamanho: 10.5);
            doc.Tabela(new ColunaPdf[] { new("Compra", 2.4), new("Vencimento", 1.2), new("Situação", 1.6, AlinhamentoPdf.Centro), new("Valor", 1.2, AlinhamentoPdf.Direita) },
                lista.Select(t => new[] { $"Venda nº {t.VendaId} · {t.DataVenda:dd/MM/yyyy}", t.Vencimento.ToString("dd/MM/yyyy", Br),
                    t.VencidoEm(hoje) ? "§selo:r|Vencida" : SeloTitulo(t, hoje), R(t.SaldoCentavos) }));
            doc.ValorGrande("Para ficar em dia", R(valor));
            var blocos = new List<(string, string, string)>();
            if (!string.IsNullOrWhiteSpace(loja.ChavePix))
                blocos.Add(("Pague pelo Pix", "Chave: " + loja.ChavePix!.Trim(), $"O código já vem com o valor de {R(valor)}." + Contato(loja)));
            blocos.Add(("Ou na loja", "", ComoPagarNaLoja(loja) + (c.CreditoCentavos > 0 ? $" Você também pode usar os {R(c.CreditoCentavos)} de crédito que tem na loja." : "")));
            doc.QuadroDePagamento(QrPix(loja, valor), blocos);
        }
        doc.Paragrafo("Se o pagamento já foi feito, desconsidere este lembrete e obrigado! Se precisar combinar outra data, é só chamar a gente.", tamanho: 10.5);
        doc.Espaco(4);
        doc.Paragrafo("Um abraço,", tamanho: 10.5);
        doc.Paragrafo($"**Equipe {loja.NomeLoja}**", tamanho: 10.5);
        return doc.Gerar();
    }

    // ================================================================== Funcionário

    private static string Tempo(DateTime desde, DateTime hoje)
    {
        var meses = (hoje.Year - desde.Year) * 12 + hoje.Month - desde.Month - (hoje.Day < desde.Day ? 1 : 0);
        var anos = meses / 12; meses %= 12;
        var partes = new List<string>();
        if (anos > 0) partes.Add($"{anos} ano{(anos == 1 ? "" : "s")}");
        if (meses > 0) partes.Add($"{meses} {(meses == 1 ? "mês" : "meses")}");
        return partes.Count == 0 ? "menos de 1 mês" : string.Join(" e ", partes);
    }

    private static bool Ela(Funcionario f) => (f.Cargo ?? "").Trim().EndsWith('a') || PrimeiroNome(f.Nome).EndsWith('a');

    /// <summary>Ficha do funcionário. Nunca leva o PIN nem o código de recuperação; o salário só sai se <paramref name="comSalario"/>.</summary>
    public async Task<byte[]> FichaDoFuncionarioAsync(int funcionarioId, ConfiguracaoLoja loja, bool comSalario, ConfiguracaoSeguranca? cfg = null,
        ConfiguracaoMeta? meta = null, DateTime? agora = null)
    {
        var hoje = (agora ?? DateTime.Now).Date;
        meta ??= MetaAtual?.Invoke();
        await using var db = await _fabrica.CreateDbContextAsync();
        var f = await db.Funcionarios.AsNoTracking().FirstAsync(x => x.Id == funcionarioId);
        cfg ??= SegurancaAtual?.Invoke() ?? new ConfiguracaoSeguranca();
        var pct = cfg.ComissaoPorVendedor.TryGetValue(f.Nome, out var p) ? p : cfg.ComissaoPadraoPercent;
        var inicioAno = new DateTime(hoje.Year, 1, 1);
        var vendasAno = await db.Vendas.AsNoTracking().Where(v => !v.Cancelada && v.DataHora >= inicioAno && v.DataHora < hoje.AddDays(1)).Select(v => new { v.Operador, v.TotalCentavos, v.DataHora }).ToListAsync();
        var minhas = vendasAno.Where(v => string.Equals(ComissaoCalculo.Nome(v.Operador), f.Nome.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        var ranking = vendasAno.GroupBy(v => ComissaoCalculo.Nome(v.Operador)).Select(g => (g.Key, Total: g.Sum(v => v.TotalCentavos))).OrderByDescending(x => x.Total).ToList();
        var posicao = ranking.FindIndex(r => string.Equals(r.Key, f.Nome.Trim(), StringComparison.OrdinalIgnoreCase)) + 1;
        var metaDia = meta?.DoVendedor(f.Nome) ?? 0;
        var diasComVenda = minhas.GroupBy(v => v.DataHora.Date).Select(g => g.Sum(v => v.TotalCentavos)).ToList();
        var ela = Ela(f);

        var doc = new PdfDocumento("Ficha do funcionário", DocumentosPdf.Empresa(loja), agora, $"Funcionário nº {f.Id:00}", null, "uso interno, contém dados pessoais");
        doc.Pessoa(f.Nome, $"{(string.IsNullOrWhiteSpace(f.Cargo) ? "" : f.Cargo!.Trim() + " · ")}perfil {f.PerfilTexto} ·", f.Ativo ? (ela ? "Ativa" : "Ativo") : "Desativado", f.Ativo ? "v" : "c");
        string O(string? v) => string.IsNullOrWhiteSpace(v) ? "—" : v!.Trim();
        var endereco = string.Join(" · ", new[] { string.Join(", ", new[] { f.Endereco, f.Numero, f.Complemento }.Where(x => !string.IsNullOrWhiteSpace(x))), f.Bairro, string.Join("/", new[] { f.Cidade, f.Estado }.Where(x => !string.IsNullOrWhiteSpace(x))), f.Cep }.Where(x => !string.IsNullOrWhiteSpace(x)));
        doc.Secao("Dados pessoais");
        doc.Campos(new (string, string)[]
        {
            ("CPF", string.IsNullOrWhiteSpace(f.Cpf) ? "—" : f.CpfFormatado), ("RG", O(f.Rg)), ("Nascimento", f.DataNascimento?.ToString("dd/MM/yyyy", Br) ?? "—"),
            ("Telefone", O(f.Telefone)), ("E-mail", O(f.Email)), ("Endereço", endereco.Length == 0 ? "—" : endereco),
            ("Contato de emergência", O(f.ContatoEmergenciaNome)), ("Telefone de emergência", O(f.ContatoEmergenciaTelefone))
        }, 3);
        doc.Secao("Trabalho");
        var trabalho = new List<(string, string)>
        {
            ("Admissão", f.DataAdmissao is { } a ? $"{a:dd/MM/yyyy} ({Tempo(a, hoje)})" : "—"),
            ("Salário", comSalario ? (f.SalarioCentavos is long s ? R(s) : "—") : "só o administrador vê"),
            ("Comissão", pct > 0 ? $"{pct.ToString("0.##", Br)}% sobre as vendas" : "sem comissão"),
            ("Meta por dia", metaDia > 0 ? R(metaDia) : "—"),
            ("Cadastrado no Nexus em", f.DataCadastro == default ? "—" : f.DataCadastro.ToString("dd/MM/yyyy", Br))
        };
        if (!string.IsNullOrWhiteSpace(f.Observacao)) trabalho.Add(("Observações", f.Observacao!));
        doc.Campos(trabalho, 3);
        doc.Secao($"O que {(ela ? "ela" : "ele")} pode fazer no Nexus");
        doc.Marcados(Permissoes.Lista.Where(f.Pode).Select(Permissoes.Nome).ToList(), Permissoes.Lista.Where(x => !f.Pode(x)).Select(Permissoes.Nome).ToList());
        var vendido = minhas.Sum(v => v.TotalCentavos);
        doc.Secao($"Resumo de {hoje.Year}", hoje.Month == 1 ? "janeiro" : $"janeiro a {hoje.ToString("MMMM", Br)}");
        doc.Quadros(new[]
        {
            new QuadroPdf("Vendido no ano", R(vendido), posicao > 0 ? $"{posicao}º lugar da loja" : "sem vendas no ano", true),
            new QuadroPdf("Vendas", minhas.Count.ToString("N0", Br), $"tíquete médio {R(minhas.Count == 0 ? 0 : vendido / minhas.Count)}"),
            new QuadroPdf("Metas batidas", metaDia > 0 ? $"{diasComVenda.Count(t => t >= metaDia)} de {diasComVenda.Count}" : "—", metaDia > 0 ? "dias em que vendeu" : "sem meta própria"),
            new QuadroPdf("Comissão no ano", R((long)Math.Round(vendido * pct / 100m)), pct > 0 ? $"{pct.ToString("0.##", Br)}% do vendido" : "sem comissão")
        });
        doc.Assinaturas(new[] { $"{f.Nome} · ciente", $"Responsável · {loja.NomeLoja}" });
        return doc.Gerar();
    }

    public async Task<byte[]> DesempenhoAsync(int funcionarioId, DateTime de, DateTime ate, ConfiguracaoLoja loja, ConfiguracaoSeguranca? cfg = null,
        ConfiguracaoMeta? meta = null, DateTime? agora = null)
    {
        de = de.Date; ate = ate.Date;
        meta ??= MetaAtual?.Invoke();
        await using var db = await _fabrica.CreateDbContextAsync();
        var f = await db.Funcionarios.AsNoTracking().FirstAsync(x => x.Id == funcionarioId);
        cfg ??= SegurancaAtual?.Invoke() ?? new ConfiguracaoSeguranca();
        var todas = await db.Vendas.AsNoTracking().Include(v => v.Pagamentos).Include(v => v.Itens).Where(v => v.DataHora >= de && v.DataHora < ate.AddDays(1)).ToListAsync();
        bool Minha(Venda v) => string.Equals(ComissaoCalculo.Nome(v.Operador), f.Nome.Trim(), StringComparison.OrdinalIgnoreCase);
        var minhas = todas.Where(v => !v.Cancelada && Minha(v)).ToList();
        var lojaValidas = todas.Where(v => !v.Cancelada).ToList();
        var antDe = de.AddMonths(-1); var antAte = de.AddDays(-1);
        var anteriores = (await db.Vendas.AsNoTracking().Where(v => !v.Cancelada && v.DataHora >= antDe && v.DataHora < de).Select(v => v.Operador).ToListAsync())
            .Count(o => string.Equals(ComissaoCalculo.Nome(o), f.Nome.Trim(), StringComparison.OrdinalIgnoreCase));
        var devolucoes = await db.Devolucoes.AsNoTracking().Include(d => d.Venda).Where(d => d.DataHora >= de && d.DataHora < ate.AddDays(1) && !d.Cancelada).ToListAsync();
        var minhasDev = devolucoes.Where(d => d.Venda is not null && Minha(d.Venda)).ToList();
        var novosClientes = await db.Clientes.AsNoTracking().CountAsync(c => c.DataCadastro >= de && c.DataCadastro < ate.AddDays(1));
        var comissao = ComissaoCalculo.Calcular(minhas, cfg.ComissaoDescontaDevolucoes ? minhasDev.Select(d => ((string?)d.Venda!.Operador, d.ValorCentavos)) : Array.Empty<(string?, long)>(), cfg)
            .FirstOrDefault() ?? new LinhaComissao(f.Nome, 0, 0, 0, cfg.ComissaoPadraoPercent);

        var vendido = minhas.Sum(v => v.TotalCentavos);
        var totalLoja = lojaValidas.Sum(v => v.TotalCentavos);
        var ranking = lojaValidas.GroupBy(v => ComissaoCalculo.Nome(v.Operador)).Select(g => (g.Key, T: g.Sum(v => v.TotalCentavos))).OrderByDescending(x => x.T).ToList();
        var posicao = ranking.FindIndex(r => string.Equals(r.Key, f.Nome.Trim(), StringComparison.OrdinalIgnoreCase)) + 1;
        var ticket = minhas.Count == 0 ? 0 : vendido / minhas.Count;
        var ticketLoja = lojaValidas.Count == 0 ? 0 : totalLoja / lojaValidas.Count;
        var ela = Ela(f);
        var mes = de.Day == 1 && ate == de.AddMonths(1).AddDays(-1);
        var oPeriodo = mes ? "mês" : "período";
        var nomeAnterior = mes ? antDe.ToString("MMMM", Br) : "mês anterior";

        var doc = new PdfDocumento("Desempenho e comissão", DocumentosPdf.Empresa(loja), agora, $"{f.Nome}{(string.IsNullOrWhiteSpace(f.Cargo) ? "" : " · " + f.Cargo!.Trim())}", $"{de:dd/MM/yyyy} a {ate:dd/MM/yyyy}");
        doc.Quadros(new[]
        {
            new QuadroPdf($"Vendido no {oPeriodo}", R(vendido), totalLoja == 0 ? "" : $"{Pct((double)vendido / totalLoja, 1)} da loja{(posicao > 0 ? $" · {posicao}º de {ranking.Count}" : "")}", true),
            new QuadroPdf("Vendas", minhas.Count.ToString(Br), anteriores == 0 ? $"{nomeAnterior}: 0" : $"{Var((double)(minhas.Count - anteriores) / anteriores)} · {nomeAnterior}: {anteriores}"),
            new QuadroPdf("Tíquete médio", R(ticket), $"loja: {R(ticketLoja)}"),
            new QuadroPdf("Comissão", R(comissao.ComissaoCentavos), comissao.Percentual > 0 ? $"{comissao.Percentual.ToString("0.##", Br)}% do vendido" : "sem comissão")
        });

        var dias = (ate - de).Days + 1;
        var porDia = Enumerable.Range(0, dias).Select(i => de.AddDays(i)).ToList();
        var valores = porDia.Select(d => minhas.Where(v => v.DataHora.Date == d).Sum(v => v.TotalCentavos)).ToList();
        var metaDia = meta?.DoVendedor(f.Nome) ?? 0;
        if (metaDia > 0)
        {
            var diasTrabalhados = valores.Count(v => v > 0);
            var metaPeriodo = metaDia * Math.Max(1, diasTrabalhados);
            long acumulado = 0; DateTime? bateu = null;
            for (var i = 0; i < porDia.Count; i++) { acumulado += valores[i]; if (bateu is null && acumulado >= metaPeriodo) bateu = porDia[i]; }
            doc.Secao($"Meta do {oPeriodo}");
            doc.BarraDeMeta((double)vendido / metaPeriodo, bateu is { } b
                ? $"Meta de {R(metaPeriodo)} ({R(metaDia)} por dia trabalhado) batida em {b:dd/MM/yyyy}. Passou {R(vendido - metaPeriodo)} da meta."
                : $"Meta de {R(metaPeriodo)} ({R(metaDia)} por dia trabalhado). Faltaram {R(metaPeriodo - vendido)}.");
        }
        var melhor = valores.Count == 0 || valores.Max() == 0 ? -1 : valores.IndexOf(valores.Max());
        var domingos = new HashSet<int>(porDia.Select((d, i) => (d, i)).Where(x => x.d.DayOfWeek == DayOfWeek.Sunday).Select(x => x.i));
        if (dias <= 62)
        {
            doc.Secao("Dia a dia", "em cinza, domingos" + (melhor >= 0 ? $" · melhor dia: {porDia[melhor]:dd/MM}, {R(valores[melhor])}" : ""));
            doc.GraficoDeColunas(porDia.Select(d => d.Day.ToString(Br)).ToList(), valores, melhor, domingos, 110);
            var folgas = porDia.Where((d, i) => valores[i] == 0 && d <= DateTime.Today).ToList();
            if (folgas.Count is > 0 and <= 8) doc.Paragrafo("Sem vendas em: " + string.Join(", ", folgas.Select(d => d.ToString("ddd dd/MM", Br))) + ".", tamanho: 8.5, cinza: true);
        }

        var top = minhas.SelectMany(v => v.Itens).GroupBy(i => i.NomeProduto).Select(g => (Nome: g.Key, Qtd: g.Sum(i => i.Quantidade), Total: g.Sum(i => i.TotalCentavos)))
            .OrderByDescending(x => x.Total).Take(5).ToList();
        var minhasCanceladas = todas.Where(v => v.Cancelada && Minha(v)).ToList();
        var comDesconto = minhas.Where(v => v.DescontoCentavos > 0).ToList();
        doc.Colunas(e =>
        {
            e.Secao($"O que {(ela ? "ela" : "ele")} mais vendeu");
            e.Tabela(new ColunaPdf[] { new("Produto", 2.6), new("Qtd.", 0.8, AlinhamentoPdf.Direita), new("Total", 1.4, AlinhamentoPdf.Direita) },
                top.Select(x => new[] { x.Nome, x.Qtd.ToString(Br), R(x.Total) }), vazio: "Nenhuma venda no período.");
        }, d =>
        {
            d.Secao("Atendimento");
            d.Tabela(new ColunaPdf[] { new("", 2.6), new("", 1.4, AlinhamentoPdf.Direita) }, new[]
            {
                new[] { "Clientes atendidos (com cadastro)", minhas.Where(v => v.ClienteId is not null).Select(v => v.ClienteId).Distinct().Count().ToString(Br) },
                new[] { "Clientes novos na loja", novosClientes.ToString(Br) },
                new[] { "Peças por venda", minhas.Count == 0 ? "—" : ((double)minhas.Sum(v => v.Itens.Sum(i => i.Quantidade)) / minhas.Count).ToString("0.0", Br) },
                new[] { "Trocas das vendas dela".Replace("dela", ela ? "dela" : "dele"), minhasDev.Count.ToString(Br) },
                new[] { "Descontos dados", $"{comDesconto.Count} · {R(comDesconto.Sum(v => v.DescontoCentavos))}" },
                new[] { "Vendas canceladas", $"{minhasCanceladas.Count} · {R(minhasCanceladas.Sum(v => v.TotalCentavos))}" }
            }, semCabecalho: true);
        }, reservar: 190);

        doc.Secao("Cálculo da comissão");
        var calc = new List<string[]> { new[] { $"Vendas do {oPeriodo} (já sem as canceladas)", R(comissao.VendidoCentavos) } };
        if (comissao.DevolvidoCentavos > 0) calc.Add(new[] { "Trocas e devoluções descontadas", "− " + R(comissao.DevolvidoCentavos) });
        calc.Add(new[] { $"Comissão de {comissao.Percentual.ToString("0.##", Br)}%", R(comissao.ComissaoCentavos) });
        doc.Tabela(new ColunaPdf[] { new("", 4), new("", 1.4, AlinhamentoPdf.Direita) }, calc, new[] { "Comissão a receber", R(comissao.ComissaoCentavos) }, semCabecalho: true);
        doc.Assinaturas(new[] { $"{f.Nome} · conferi e concordo", $"Responsável · {loja.NomeLoja}" });
        return doc.Gerar();
    }

    /// <summary>Recibo de pagamento: salário e comissão (adiantamento e compra descontada ainda não existem no Nexus), líquido por extenso.</summary>
    public async Task<byte[]> ReciboAsync(int funcionarioId, DateTime de, DateTime ate, ConfiguracaoLoja loja, ConfiguracaoSeguranca? cfg = null, DateTime? agora = null)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var f = await db.Funcionarios.AsNoTracking().FirstAsync(x => x.Id == funcionarioId);
        cfg ??= SegurancaAtual?.Invoke() ?? new ConfiguracaoSeguranca();
        var vendas = (await db.Vendas.AsNoTracking().Include(v => v.Pagamentos).Where(v => !v.Cancelada && v.DataHora >= de.Date && v.DataHora < ate.Date.AddDays(1)).ToListAsync())
            .Where(v => string.Equals(ComissaoCalculo.Nome(v.Operador), f.Nome.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        var linha = ComissaoCalculo.Calcular(vendas, Array.Empty<(string?, long)>(), cfg).FirstOrDefault();
        var comissao = linha?.ComissaoCentavos ?? 0;
        var salario = f.SalarioCentavos ?? 0;
        var liquido = salario + comissao;
        var hoje = agora ?? DateTime.Now;
        var mes = de.ToString("MMMM 'de' yyyy", Br);

        var doc = new PdfDocumento("Recibo de pagamento", DocumentosPdf.Empresa(loja), agora, $"Referente a {mes}", $"Emitido em {hoje:dd/MM/yyyy}");
        doc.Campos(new (string, string)[]
        {
            ("Funcionário", f.Nome + (string.IsNullOrWhiteSpace(f.Cargo) ? "" : " · " + f.Cargo!.Trim())), ("CPF", string.IsNullOrWhiteSpace(f.Cpf) ? "—" : f.CpfFormatado),
            ("Admissão", f.DataAdmissao?.ToString("dd/MM/yyyy", Br) ?? "—"), ("Forma de pagamento", "____________"), ("Nº do recibo", $"{de:yyyy-MM}-{f.Id:00}")
        }, 3);
        doc.Secao("Valores");
        doc.Tabela(new ColunaPdf[] { new("Descrição", 2), new("Referência", 2), new("A receber", 1.3, AlinhamentoPdf.Direita), new("Descontos", 1.1, AlinhamentoPdf.Direita) },
            new[]
            {
                new[] { "Salário", de.ToString("MMMM/yyyy", Br), R(salario), "" },
                new[] { "Comissão sobre vendas", linha is null ? "sem vendas no período" : $"{linha.Percentual.ToString("0.##", Br)}% de {R(linha.BaseCentavos)}", R(comissao), "" }
            }, new[] { "Totais", "", R(liquido), R(0) });
        doc.ValorGrande("Valor líquido pago", R(liquido), Capitalizar(Extenso.Reais(liquido)) + ".");
        doc.Aviso("Este recibo registra o que a loja pagou. **Não substitui o holerite** da contabilidade, que traz INSS, FGTS e outros encargos.", "alerta");
        doc.Assinaturas(new[] { f.Nome, loja.NomeLoja }, $"Recebi de {loja.NomeLoja} a quantia líquida acima, referente aos valores descritos neste recibo.");
        return doc.Gerar();
    }
}
