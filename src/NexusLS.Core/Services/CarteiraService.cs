using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Financeiro;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

public record ContaNaCarteira(int Id, string Nome, bool EhCaixa, string Cor, string? Final, long SaldoCentavos);
public record CartaoNaCarteira(int Id, string Nome, string? Bandeira, string? Final, string Cor, long LimiteCentavos, long FaturaCentavos, DateTime Vencimento, int DiasParaVencer)
{
    public long DisponivelCentavos => Math.Max(0, LimiteCentavos - FaturaCentavos);
}
public record MesDoGrafico(string Rotulo, long EntrouCentavos, long SaiuCentavos);
public record MovimentoDaCarteira(DateTime Data, string Descricao, string Detalhe, long ValorCentavos, bool Entrada);
public record AvisoDaCarteira(string Texto, bool Urgente);
public record MetaDoVendedor(string Nome, long VendidoCentavos, long MetaCentavos)
{
    public double Fracao => MetaCentavos <= 0 ? 0 : Math.Min(1.0, (double)VendidoCentavos / MetaCentavos);
}
public record ResumoCarteira(
    IReadOnlyList<ContaNaCarteira> Contas, IReadOnlyList<CartaoNaCarteira> Cartoes,
    long SaldoTotalCentavos, long Previsto7Centavos, long Previsto30Centavos,
    long AReceber30Centavos, long APagar30Centavos, long EntrouNoMesCentavos, long SaiuNoMesCentavos,
    IReadOnlyList<MesDoGrafico> Grafico, IReadOnlyList<AvisoDaCarteira> Avisos);
public record LucroEMetas(long VendidoCentavos, long CustoCentavos, long DespesasCentavos, long LucroCentavos,
    long MetaLojaCentavos, IReadOnlyList<MetaDoVendedor> Vendedores);

/// <summary>
/// Gestão › Carteira: um painel bonito em cima do motor financeiro que já existe (contas, saldos, a pagar/receber, lucro).
/// Não cria "outro financeiro": entrada, saída, retirada e salário viram lançamentos do Financeiro; transferência usa as contas.
/// </summary>
public class CarteiraService
{
    public static readonly string[] Cores = { "#0B5CAD", "#6D28D9", "#16803C", "#B45309", "#BE123C", "#0F766E", "#334155" };
    private readonly IDbContextFactory<PdvDbContext> _fabrica;
    private readonly Func<DateTime> _agora;
    private readonly Func<DateTime, DateTime, Task<Dictionary<string, long>>> _vendidoPorVendedor;

    private readonly NexusLS.Core.Sincronizacao.Firebase.IProtetorSegredo? _protetor;

    public CarteiraService(IDbContextFactory<PdvDbContext> fabrica, Func<DateTime>? agora = null,
        Func<DateTime, DateTime, Task<Dictionary<string, long>>>? vendidoPorVendedor = null,
        NexusLS.Core.Sincronizacao.Firebase.IProtetorSegredo? protetor = null)
    {
        _protetor = protetor;
        _fabrica = fabrica;
        _agora = agora ?? (() => DateTime.Now);
        _vendidoPorVendedor = vendidoPorVendedor ?? ((_, _) => Task.FromResult(new Dictionary<string, long>()));
    }

    // ----------------------------- painel -----------------------------

    public async Task<ResumoCarteira> ObterResumoAsync()
    {
        var hoje = _agora().Date;
        var inicioMes = new DateTime(hoje.Year, hoje.Month, 1);
        var pos = await new PosicaoFinanceiraService(_fabrica, _agora).CalcularAsync(inicioMes, hoje);
        var visuais = await new ContaFinanceiraService(_fabrica, _agora).ListarAsync();
        var contas = pos.Contas.Select((c, i) =>
        {
            var v = visuais.FirstOrDefault(x => x.Id == c.Id);
            return new ContaNaCarteira(c.Id, c.Nome, c.Tipo == TipoContaFin.Caixa, v?.Cor ?? Cores[i % Cores.Length], v?.Final, c.DisponivelCentavos);
        }).ToList();

        var grafico = new List<MesDoGrafico>();
        var ptbr = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
        for (var m = 5; m >= 0; m--)
        {
            var ini = inicioMes.AddMonths(-m);
            var fim = m == 0 ? hoje : ini.AddMonths(1).AddDays(-1);
            var p = m == 0 ? pos.Periodo : (await new PosicaoFinanceiraService(_fabrica, _agora).CalcularAsync(ini, fim)).Periodo;
            grafico.Add(new MesDoGrafico(ini.ToString("MMM", ptbr).TrimEnd('.'), p.EntradasRealizadasCentavos, p.SaidasRealizadasCentavos));
        }

        var avisos = new List<AvisoDaCarteira>();
        if (pos.APagar.VencidoCentavos > 0) avisos.Add(new($"Você tem {Dinheiro.Formatar(pos.APagar.VencidoCentavos)} em contas vencidas.", true));
        if (pos.AReceber.VencidoCentavos > 0) avisos.Add(new($"{Dinheiro.Formatar(pos.AReceber.VencidoCentavos)} a receber está atrasado.", false));
        foreach (var a in pos.Avisos) avisos.Add(new(a.Mensagem, false));
        var cartoes = await ListarCartoesAsync();
        foreach (var c in cartoes.Where(c => c.FaturaCentavos > 0 && c.DiasParaVencer is >= 0 and <= 5))
            avisos.Add(new($"A fatura do {c.Nome} ({Dinheiro.Formatar(c.FaturaCentavos)}) vence em {(c.DiasParaVencer == 0 ? "hoje" : c.DiasParaVencer + " dia(s)")}.", c.DiasParaVencer <= 2));

        pos.Projecao.PorDias.TryGetValue(7, out var p7);
        pos.Projecao.PorDias.TryGetValue(30, out var p30);
        return new ResumoCarteira(contas, cartoes, pos.SaldoDisponivelCentavos, p7, p30,
            pos.AReceber.TotalCentavos, pos.APagar.TotalCentavos, pos.Periodo.EntradasRealizadasCentavos, pos.Periodo.SaidasRealizadasCentavos, grafico, avisos);
    }

    public async Task<List<MovimentoDaCarteira>> MovimentosRecentesAsync(int quantidade = 15)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var pagos = await db.Lancamentos.AsNoTracking().Where(l => l.PagoEm != null && l.Cancelado == false)
            .OrderByDescending(l => l.PagoEm).Take(quantidade).ToListAsync();
        var contas = await db.ContasFinanceiras.AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.Nome);
        var transf = await db.Transferencias.AsNoTracking().Where(t => !t.Cancelada).OrderByDescending(t => t.Data).Take(quantidade).ToListAsync();
        var lista = new List<MovimentoDaCarteira>();
        foreach (var l in pagos)
            lista.Add(new(l.PagoEm!.Value, l.Descricao, l.Categoria ?? (l.Tipo == TipoLancamento.Receita ? "Entrada" : "Saída"), l.ValorCentavos, l.Tipo == TipoLancamento.Receita));
        foreach (var t in transf)
            lista.Add(new(t.Data, "Transferência", $"{contas.GetValueOrDefault(t.ContaOrigemId, "?")} → {contas.GetValueOrDefault(t.ContaDestinoId, "?")}", t.ValorCentavos, true));
        return lista.OrderByDescending(x => x.Data).Take(quantidade).ToList();
    }

    /// <summary>Movimentos de UMA conta (os lançamentos pagos que passaram por ela).</summary>
    public async Task<List<MovimentoDaCarteira>> MovimentosDaContaAsync(int contaId, int quantidade = 8)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var pagos = await db.Lancamentos.AsNoTracking().Where(l => l.PagoEm != null && !l.Cancelado && l.ContaId == contaId)
            .OrderByDescending(l => l.PagoEm).Take(quantidade).ToListAsync();
        return pagos.Select(l => new MovimentoDaCarteira(l.PagoEm!.Value, l.Descricao, l.Categoria ?? (l.Tipo == TipoLancamento.Receita ? "Entrada" : "Saída"), l.ValorCentavos, l.Tipo == TipoLancamento.Receita)).ToList();
    }

    /// <summary>Compras da fatura aberta de um cartão de crédito.</summary>
    public async Task<List<MovimentoDaCarteira>> ComprasDoCartaoAsync(int cartaoId, int quantidade = 8)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var compras = await db.ComprasCartao.AsNoTracking().Where(c => c.CartaoId == cartaoId && c.PagaEm == null).OrderByDescending(c => c.Data).Take(quantidade).ToListAsync();
        return compras.Select(c => new MovimentoDaCarteira(c.Data, c.Descricao, "Fatura aberta", c.ValorCentavos, false)).ToList();
    }

    // ----------------------------- operações -----------------------------

    private async Task LancarPagoAsync(TipoLancamento tipo, string descricao, long valor, string? categoria, int? contaId, ClassificacaoLancamento classe, FormaPagamento? forma)
    {
        if (valor <= 0) throw new RegraDeNegocioException("Digite um valor maior que zero.");
        // Sem forma escolhida: conta de banco = Pix; gaveta ou sem conta = dinheiro (é onde o dinheiro existe de verdade).
        if (forma is null)
        {
            await using var d0 = await _fabrica.CreateDbContextAsync();
            var tipoConta = contaId is int c0 ? (await d0.ContasFinanceiras.AsNoTracking().FirstOrDefaultAsync(x => x.Id == c0))?.Tipo : null;
            forma = tipoConta == TipoContaFin.Banco ? FormaPagamento.Pix : FormaPagamento.Dinheiro;
        }
        var criados = await new FinanceiroService(_fabrica, _agora).CriarAsync(new DadosLancamento(tipo, descricao, valor, _agora().Date, categoria, null, null, 1, true, forma, classe));
        if (contaId is int cid)
        {
            await using var db = await _fabrica.CreateDbContextAsync();
            var id = criados[0].Id;
            var l = await db.Lancamentos.FirstAsync(x => x.Id == id);
            l.ContaId = cid;
            await db.SaveChangesAsync();
        }
    }

    public Task EntradaAsync(string descricao, long valor, int? contaId = null, FormaPagamento? forma = null) =>
        LancarPagoAsync(TipoLancamento.Receita, string.IsNullOrWhiteSpace(descricao) ? "Entrada" : descricao, valor, null, contaId, ClassificacaoLancamento.OutraEntrada, forma);

    public Task SaidaAsync(string descricao, long valor, string? categoria = null, int? contaId = null, FormaPagamento? forma = null) =>
        LancarPagoAsync(TipoLancamento.Despesa, string.IsNullOrWhiteSpace(descricao) ? "Saída" : descricao, valor, categoria, contaId, ClassificacaoLancamento.Padrao, forma);

    public Task RetiradaDoDonoAsync(long valor, int? contaId = null, FormaPagamento? forma = null) =>
        LancarPagoAsync(TipoLancamento.Despesa, "Retirada do dono", valor, "Retirada do dono", contaId, ClassificacaoLancamento.RetiradaProprietario, forma);

    public Task PagarSalarioAsync(string funcionario, long valor, int? contaId = null, FormaPagamento? forma = null) =>
        LancarPagoAsync(TipoLancamento.Despesa, $"Salário — {funcionario}", valor, "Salários", contaId, ClassificacaoLancamento.Padrao, forma);

    public async Task TransferirAsync(int origemId, int destinoId, long valor, string? descricao = null)
    {
        if (valor <= 0) throw new RegraDeNegocioException("Digite um valor maior que zero.");
        await new ContaFinanceiraService(_fabrica, _agora).TransferirAsync(new DadosTransferencia(origemId, destinoId, valor, _agora().Date, descricao));
    }

    public async Task<ContaFinanceira> NovaContaAsync(string nome, long saldoInicialCentavos, string cor, string? final)
    {
        var c = await new ContaFinanceiraService(_fabrica, _agora).CriarAsync(new DadosConta(nome, TipoContaFin.Banco, saldoInicialCentavos, _agora().Date));
        await using var db = await _fabrica.CreateDbContextAsync();
        var x = await db.ContasFinanceiras.FirstAsync(a => a.Id == c.Id);
        x.Cor = ValidarCor(cor); x.Final = LimparFinal(final);
        await db.SaveChangesAsync();
        return x;
    }

    // ----------------------------- cartões de crédito -----------------------------

    private static string ValidarCor(string? cor) => cor is { Length: 7 } && cor[0] == '#' && cor.Skip(1).All(Uri.IsHexDigit) ? cor : Cores[0];
    private static string? LimparFinal(string? f) { var d = new string((f ?? "").Where(char.IsDigit).ToArray()); return d.Length == 0 ? null : d[^Math.Min(4, d.Length)..]; }

    /// <summary>Dados sensíveis do cartão: ficam só criptografados no banco. O CVV não entra aqui de propósito.</summary>
    public sealed record DadosDoCartao(string Numero, string Validade, string Titular);

    public static string SoDigitos(string? s) => new((s ?? "").Where(char.IsDigit).ToArray());

    /// <summary>Confere o número do cartão (13 a 19 dígitos, dígito verificador) para pegar erro de digitação.</summary>
    public static bool NumeroValido(string? numero)
    {
        var d = SoDigitos(numero);
        if (d.Length is < 13 or > 19) return false;
        var soma = 0; var dobra = false;
        for (var i = d.Length - 1; i >= 0; i--) { var n = d[i] - '0'; if (dobra) { n *= 2; if (n > 9) n -= 9; } soma += n; dobra = !dobra; }
        return soma % 10 == 0;
    }

    /// <summary>Descobre a bandeira pelo começo do número (Visa, Mastercard, Elo, Amex, Hipercard).</summary>
    public static string? BandeiraDoNumero(string? numero)
    {
        var d = SoDigitos(numero);
        if (d.Length < 2) return null;
        var n2 = int.Parse(d[..2]); var n4 = d.Length >= 4 ? int.Parse(d[..4]) : 0; var n6 = d.Length >= 6 ? int.Parse(d[..6]) : 0;
        if (n6 is 636368 or 438935 or 504175 or 451416 or 636297 or 506699 || n4 is 5067 or 4576 or 4011 or 6277 or 6362 or 6504 or 6505 or 6516) return "Elo";
        if (d.StartsWith("606282") || d.StartsWith("3841")) return "Hipercard";
        if (n2 is 34 or 37) return "American Express";
        if (d[0] == '4') return "Visa";
        if (n2 is >= 51 and <= 55 || n4 is >= 2221 and <= 2720) return "Mastercard";
        return null;
    }

    private string? Proteger(DadosDoCartao? dados)
    {
        if (dados is null) return null;
        if (_protetor is null) throw new RegraDeNegocioException("Não consegui ligar a criptografia do Windows, então o número do cartão não foi guardado.");
        if (!NumeroValido(dados.Numero)) throw new RegraDeNegocioException("O número do cartão não confere. Confira os dígitos.");
        var json = System.Text.Json.JsonSerializer.Serialize(new[] { SoDigitos(dados.Numero), dados.Validade.Trim(), dados.Titular.Trim() });
        return _protetor.Proteger(json);
    }

    public async Task<bool> TemDadosGuardadosAsync(int cartaoId)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        return await db.CartoesCredito.AsNoTracking().AnyAsync(x => x.Id == cartaoId && x.DadosProtegidos != null);
    }

    /// <summary>Mostra o número completo, a validade e o titular (descriptografa). Só quando o usuário pede.</summary>
    public async Task<DadosDoCartao?> RevelarDadosAsync(int cartaoId)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var c = await db.CartoesCredito.AsNoTracking().FirstOrDefaultAsync(x => x.Id == cartaoId);
        if (c?.DadosProtegidos is null || _protetor is null) return null;
        var claro = _protetor.Desproteger(c.DadosProtegidos);
        if (claro is null) return null;
        var v = System.Text.Json.JsonSerializer.Deserialize<string[]>(claro);
        return v is { Length: 3 } ? new DadosDoCartao(v[0], v[1], v[2]) : null;
    }

    public async Task<CartaoCredito> NovoCartaoAsync(string nome, string? bandeira, string? final, string cor, long limiteCentavos, int diaFechamento, int diaVencimento, DadosDoCartao? dados = null)
    {
        if (dados is not null)
        {
            final = SoDigitos(dados.Numero) is { Length: >= 4 } dg ? dg[^4..] : final;
            bandeira ??= BandeiraDoNumero(dados.Numero);
        }
        if (string.IsNullOrWhiteSpace(nome)) throw new RegraDeNegocioException("Dê um nome ao cartão.");
        if (limiteCentavos < 0) throw new RegraDeNegocioException("O limite não pode ser negativo.");
        if (diaFechamento is < 1 or > 28 || diaVencimento is < 1 or > 28) throw new RegraDeNegocioException("Os dias de fechamento e vencimento ficam entre 1 e 28.");
        var c = new CartaoCredito { Nome = nome.Trim(), Bandeira = string.IsNullOrWhiteSpace(bandeira) ? null : bandeira.Trim(), Final = LimparFinal(final), Cor = ValidarCor(cor), LimiteCentavos = limiteCentavos, DiaFechamento = diaFechamento, DiaVencimento = diaVencimento, DadosProtegidos = Proteger(dados) };
        await using var db = await _fabrica.CreateDbContextAsync();
        db.CartoesCredito.Add(c);
        await db.SaveChangesAsync();
        return c;
    }

    public async Task<List<CartaoNaCarteira>> ListarCartoesAsync()
    {
        var hoje = _agora().Date;
        await using var db = await _fabrica.CreateDbContextAsync();
        var cartoes = await db.CartoesCredito.AsNoTracking().Where(c => c.Ativo).OrderBy(c => c.Nome).ToListAsync();
        var abertas = await db.ComprasCartao.AsNoTracking().Where(c => c.PagaEm == null).ToListAsync();
        return cartoes.Select(c =>
        {
            var fatura = abertas.Where(x => x.CartaoId == c.Id).Sum(x => x.ValorCentavos);
            var venc = ProximoDia(hoje, c.DiaVencimento);
            return new CartaoNaCarteira(c.Id, c.Nome, c.Bandeira, c.Final, c.Cor, c.LimiteCentavos, fatura, venc, (venc - hoje).Days);
        }).ToList();
    }

    private static DateTime ProximoDia(DateTime hoje, int dia)
    {
        var d = new DateTime(hoje.Year, hoje.Month, Math.Min(dia, DateTime.DaysInMonth(hoje.Year, hoje.Month)));
        return d < hoje ? new DateTime(hoje.Year, hoje.Month, 1).AddMonths(1).AddDays(Math.Min(dia, DateTime.DaysInMonth(hoje.AddMonths(1).Year, hoje.AddMonths(1).Month)) - 1) : d;
    }

    public async Task AdicionarCompraNoCartaoAsync(int cartaoId, string descricao, long valor)
    {
        if (valor <= 0) throw new RegraDeNegocioException("Digite um valor maior que zero.");
        await using var db = await _fabrica.CreateDbContextAsync();
        var cartao = await db.CartoesCredito.FirstOrDefaultAsync(c => c.Id == cartaoId) ?? throw new RegraDeNegocioException("Cartão não encontrado.");
        var fatura = await db.ComprasCartao.Where(c => c.CartaoId == cartaoId && c.PagaEm == null).SumAsync(c => c.ValorCentavos);
        if (cartao.LimiteCentavos > 0 && fatura + valor > cartao.LimiteCentavos) throw new RegraDeNegocioException("Passa do limite do cartão.");
        db.ComprasCartao.Add(new CompraCartao { CartaoId = cartaoId, Data = _agora().Date, ValorCentavos = valor, Descricao = string.IsNullOrWhiteSpace(descricao) ? "Compra no cartão" : descricao.Trim() });
        await db.SaveChangesAsync();
    }

    /// <summary>Paga a fatura aberta: vira uma saída (despesa já paga) e as compras saem da fatura.</summary>
    public async Task PagarFaturaAsync(int cartaoId, int? contaId = null, FormaPagamento? forma = null)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var cartao = await db.CartoesCredito.FirstOrDefaultAsync(c => c.Id == cartaoId) ?? throw new RegraDeNegocioException("Cartão não encontrado.");
        var compras = await db.ComprasCartao.Where(c => c.CartaoId == cartaoId && c.PagaEm == null).ToListAsync();
        var total = compras.Sum(c => c.ValorCentavos);
        if (total <= 0) throw new RegraDeNegocioException("A fatura está zerada.");
        await LancarPagoAsync(TipoLancamento.Despesa, $"Fatura {cartao.Nome}", total, "Cartão de crédito", contaId, ClassificacaoLancamento.Padrao, forma);
        foreach (var c in compras) c.PagaEm = _agora();
        await db.SaveChangesAsync();
    }

    // ----------------------------- lucro, metas, despesas fixas -----------------------------

    public async Task<LucroEMetas> LucroEMetasAsync()
    {
        var hoje = _agora().Date;
        var ini = new DateTime(hoje.Year, hoje.Month, 1);
        var pos = await new PosicaoFinanceiraService(_fabrica, _agora).CalcularAsync(ini, hoje);
        var p = pos.Periodo;
        var vendas = await _vendidoPorVendedor(ini, hoje);
        await using var db = await _fabrica.CreateDbContextAsync();
        var metas = await db.CarteiraMetas.AsNoTracking().ToDictionaryAsync(m => m.Escopo, m => m.MetaCentavos);
        var vendedores = vendas.OrderByDescending(v => v.Value).Select(v => new MetaDoVendedor(v.Key, v.Value, metas.GetValueOrDefault(v.Key))).ToList();
        foreach (var m in metas.Where(m => m.Key != "Loja" && !vendas.ContainsKey(m.Key))) vendedores.Add(new MetaDoVendedor(m.Key, 0, m.Value));
        return new LucroEMetas(p.ReceitaLiquidaCentavos, p.CustoMercadoriasCentavos, p.DespesasOperacionaisCentavos, p.ResultadoCentavos, metas.GetValueOrDefault("Loja"), vendedores);
    }

    public async Task SalvarMetaAsync(string escopo, long metaCentavos)
    {
        if (metaCentavos < 0) throw new RegraDeNegocioException("A meta não pode ser negativa.");
        escopo = string.IsNullOrWhiteSpace(escopo) ? "Loja" : escopo.Trim();
        await using var db = await _fabrica.CreateDbContextAsync();
        var m = await db.CarteiraMetas.FirstOrDefaultAsync(x => x.Escopo == escopo);
        if (m is null) db.CarteiraMetas.Add(new CarteiraMeta { Escopo = escopo, MetaCentavos = metaCentavos });
        else m.MetaCentavos = metaCentavos;
        await db.SaveChangesAsync();
    }

    public async Task<List<DespesaFixa>> ListarFixasAsync()
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        return await db.DespesasFixas.AsNoTracking().OrderBy(d => d.Dia).ThenBy(d => d.Nome).ToListAsync();
    }

    public async Task<DespesaFixa> SalvarFixaAsync(int? id, string nome, long valor, int dia, string? categoria, bool lancarSozinho)
    {
        if (string.IsNullOrWhiteSpace(nome)) throw new RegraDeNegocioException("Dê um nome à despesa.");
        if (valor <= 0) throw new RegraDeNegocioException("Digite um valor maior que zero.");
        if (dia is < 1 or > 28) throw new RegraDeNegocioException("O dia do vencimento fica entre 1 e 28.");
        await using var db = await _fabrica.CreateDbContextAsync();
        var d = id is int i ? await db.DespesasFixas.FirstOrDefaultAsync(x => x.Id == i) ?? throw new RegraDeNegocioException("Despesa não encontrada.") : db.DespesasFixas.Add(new DespesaFixa()).Entity;
        d.Nome = nome.Trim(); d.ValorCentavos = valor; d.Dia = dia; d.Categoria = string.IsNullOrWhiteSpace(categoria) ? null : categoria.Trim(); d.LancarSozinho = lancarSozinho;
        await db.SaveChangesAsync();
        return d;
    }

    public async Task RemoverFixaAsync(int id)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var d = await db.DespesasFixas.FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return;
        db.DespesasFixas.Remove(d);
        await db.SaveChangesAsync();
    }

    /// <summary>Todo mês, cada despesa fixa marcada "lançar sozinho" vira uma conta a pagar (uma vez só). Devolve quantas criou.</summary>
    public async Task<int> LancarFixasDoMesAsync()
    {
        var hoje = _agora().Date;
        var mes = hoje.ToString("yyyy-MM");
        await using var db = await _fabrica.CreateDbContextAsync();
        var pendentes = await db.DespesasFixas.Where(d => d.Ativa && d.LancarSozinho && d.UltimoMes != mes).ToListAsync();
        var fin = new FinanceiroService(_fabrica, _agora);
        foreach (var d in pendentes)
        {
            await fin.CriarAsync(new DadosLancamento(TipoLancamento.Despesa, d.Nome, d.ValorCentavos, new DateTime(hoje.Year, hoje.Month, d.Dia), d.Categoria ?? "Despesa fixa"));
            d.UltimoMes = mes;
        }
        await db.SaveChangesAsync();
        return pendentes.Count;
    }
}
