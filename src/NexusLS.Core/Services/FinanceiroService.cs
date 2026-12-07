using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

public record DadosLancamento(
    TipoLancamento Tipo,
    string Descricao,
    long ValorCentavos,
    DateTime Vencimento,
    string? Categoria = null,
    string? Contraparte = null,
    string? Observacao = null,
    int Parcelas = 1,
    bool JaPago = false,
    FormaPagamento? Forma = null,
    ClassificacaoLancamento Classificacao = ClassificacaoLancamento.Padrao);

/// <summary>
/// O que muda numa correção. O lançamento corrigido nasce com o mesmo tipo, parcela e (se já estava pago) a mesma forma e conta;
/// só a data do pagamento pode ser trocada.
/// </summary>
public record DadosCorrecaoLancamento(
    string Descricao,
    long ValorCentavos,
    DateTime Vencimento,
    string? Categoria = null,
    string? Contraparte = null,
    string? Observacao = null,
    ClassificacaoLancamento? Classificacao = null,
    DateTime? PagoEm = null);

public record FiltroLancamentos(
    DateTime De, DateTime Ate,
    TipoLancamento? Tipo = null,
    SituacaoLancamento? Situacao = null,
    string? Texto = null);

public record ResumoCategoriaFinanceira(string Categoria, long TotalCentavos);

/// <summary>Os números do período: vendas do PDV + lançamentos. Tudo em centavos.</summary>
public record ResumoFinanceiro(
    DateTime De, DateTime Ate,
    long VendasCentavos, long CustoMercadoriasCentavos,
    long ReceitasRecebidasCentavos, long DespesasPagasCentavos,
    long AReceberCentavos, long APagarCentavos,
    int QuantidadeAtrasados, long AtrasadosCentavos,
    IReadOnlyList<ResumoCategoriaFinanceira> DespesasPorCategoria,
    long OutrasEntradasCentavos = 0, long AportesCentavos = 0,
    long RetiradasProprietarioCentavos = 0, long OutrasSaidasCentavos = 0, long AjustesTitulosCentavos = 0,
    int QuantidadeVendas = 0)
{
    /// <summary>Vendas + abatimentos/acréscimos nos títulos a prazo − custo das mercadorias.</summary>
    public long LucroBrutoCentavos => VendasCentavos + AjustesTitulosCentavos - CustoMercadoriasCentavos;

    /// <summary>Entradas (outras entradas + aportes) e saídas (retiradas + outras) que mexem no saldo mas ficam FORA do resultado.</summary>
    public long EntradasForaDoResultadoCentavos => OutrasEntradasCentavos + AportesCentavos;
    public long SaidasForaDoResultadoCentavos => RetiradasProprietarioCentavos + OutrasSaidasCentavos;

    /// <summary>Lucro bruto das vendas + outras receitas recebidas − despesas pagas no período.</summary>
    public long ResultadoCentavos => LucroBrutoCentavos + ReceitasRecebidasCentavos - DespesasPagasCentavos;
}

public static class RegrasFinanceiras
{
    public static readonly IReadOnlyList<string> CategoriasDespesa = new[]
    {
        "Aluguel", "Energia", "Água", "Internet e telefone", "Salários", "Fornecedores", "Impostos e taxas",
        "Marketing", "Manutenção", "Frete", "Material de uso", "Outros"
    };

    public static readonly IReadOnlyList<string> CategoriasReceita = new[] { "Serviços", "Aluguel recebido", "Outras receitas" };

    public static IReadOnlyList<ClassificacaoLancamento> ClassificacoesDe(TipoLancamento tipo) => tipo == TipoLancamento.Receita
        ? new[] { ClassificacaoLancamento.Padrao, ClassificacaoLancamento.OutraEntrada, ClassificacaoLancamento.Aporte }
        : new[] { ClassificacaoLancamento.Padrao, ClassificacaoLancamento.RetiradaProprietario, ClassificacaoLancamento.OutraSaida };

    public static string NomeClassificacao(TipoLancamento tipo, ClassificacaoLancamento c) => c switch
    {
        ClassificacaoLancamento.Padrao => tipo == TipoLancamento.Receita ? "Receita adicional (conta no resultado)" : "Despesa (conta no resultado)",
        ClassificacaoLancamento.OutraEntrada => "Outra entrada (não é faturamento)",
        ClassificacaoLancamento.Aporte => "Aporte do proprietário",
        ClassificacaoLancamento.RetiradaProprietario => "Retirada do proprietário",
        _ => "Outra saída (não é despesa)"
    };

    public static string AjudaClassificacao(TipoLancamento tipo, ClassificacaoLancamento c) => c switch
    {
        ClassificacaoLancamento.Padrao => tipo == TipoLancamento.Receita
            ? "Serviço ou receita da loja que não passou pelo PDV. Entra no resultado."
            : "Gasto da operação: aluguel, energia, salários, frete... reduz o lucro.",
        ClassificacaoLancamento.OutraEntrada => "Reembolso, empréstimo, transferência recebida... entra no saldo, mas não é receita nem lucro.",
        ClassificacaoLancamento.Aporte => "Dinheiro colocado pelo dono. Entra no saldo, não é receita.",
        ClassificacaoLancamento.RetiradaProprietario => "Dinheiro que o dono tirou. Sai do saldo, mas não é despesa da loja.",
        _ => "Pagamento de empréstimo, transferência enviada... sai do saldo sem entrar como despesa."
    };

    public static SituacaoLancamento Situacao(Lancamento l, DateTime hoje) =>
        l.Cancelado ? SituacaoLancamento.Cancelado
        : l.PagoEm is not null ? SituacaoLancamento.Pago
        : l.Vencimento.Date < hoje.Date ? SituacaoLancamento.Atrasado
        : SituacaoLancamento.Aberto;

    /// <summary>Divide o valor em parcelas de centavos inteiros; a última leva a sobra (R$ 100,00 em 3 = 33,33 + 33,33 + 33,34).</summary>
    public static long[] DividirEmParcelas(long totalCentavos, int parcelas)
    {
        var baseParcela = totalCentavos / parcelas;
        var valores = Enumerable.Repeat(baseParcela, parcelas).ToArray();
        valores[^1] += totalCentavos - baseParcela * parcelas;
        return valores;
    }
}

/// <summary>
/// Contas a pagar e a receber, mais o resumo do período (DRE simples). Nada é apagado: cancela-se com motivo,
/// e só o que ainda não foi pago pode ser editado ou cancelado (estorne o pagamento antes).
/// </summary>
public class FinanceiroService
{
    private readonly IDbContextFactory<PdvDbContext> _fabrica;

    /// <summary>Contas a pagar em aberto que já venceram ou vencem em até <paramref name="dias"/> dias. Só lê.</summary>
    public async Task<List<Lancamento>> ListarContasAPagarProximasAsync(int dias, DateTime? hoje = null)
    {
        var limite = (hoje ?? DateTime.Today).Date.AddDays(Math.Max(0, dias));
        await using var db = await _fabrica.CreateDbContextAsync();
        return await db.Lancamentos.AsNoTracking()
            .Where(l => l.Tipo == TipoLancamento.Despesa && l.PagoEm == null && !l.Cancelado && l.Vencimento <= limite)
            .OrderBy(l => l.Vencimento).ToListAsync();
    }
    private readonly Func<DateTime> _agora;

    public FinanceiroService(IDbContextFactory<PdvDbContext> fabrica, Func<DateTime>? agora = null)
    {
        _fabrica = fabrica;
        _agora = agora ?? (() => DateTime.Now);
    }

    public async Task<IReadOnlyList<Lancamento>> CriarAsync(DadosLancamento dados, string? operador = null)
    {
        var criados = Montar(dados, _agora(), operador);
        await using var db = await _fabrica.CreateDbContextAsync();
        db.Lancamentos.AddRange(criados);
        await db.SaveChangesAsync();
        return criados;
    }

    /// <summary>
    /// Valida e monta os lançamentos (um por parcela) SEM gravar. Outros serviços (ex.: Compras) usam isto para
    /// gravar as contas a pagar na mesma transação do que estão fazendo.
    /// </summary>
    public static List<Lancamento> Montar(DadosLancamento dados, DateTime agora, string? operador = null, int? compraId = null)
    {
        Validar(dados.Descricao, dados.ValorCentavos);
        ValidarClassificacao(dados.Tipo, dados.Classificacao, compraId is not null);
        if (dados.Parcelas is < 1 or > 60) throw new RegraDeNegocioException("O número de parcelas deve ficar entre 1 e 60.");
        if (dados.JaPago && dados.Parcelas > 1)
            throw new RegraDeNegocioException("Um lançamento parcelado não pode ser marcado como já pago: pague as parcelas uma a uma.");
        if (dados.ValorCentavos < dados.Parcelas)
            throw new RegraDeNegocioException("O valor é pequeno demais para essa quantidade de parcelas.");
        if (dados.Forma == FormaPagamento.APrazo)
            throw new RegraDeNegocioException("Escolha como foi pago (dinheiro, Pix, cartão...).");

        var valores = RegrasFinanceiras.DividirEmParcelas(dados.ValorCentavos, dados.Parcelas);
        var grupo = dados.Parcelas > 1 ? Guid.NewGuid() : (Guid?)null;
        var criados = new List<Lancamento>();
        for (var i = 0; i < dados.Parcelas; i++)
        {
            criados.Add(new Lancamento
            {
                Tipo = dados.Tipo,
                Descricao = dados.Parcelas > 1 ? $"{dados.Descricao.Trim()} ({i + 1}/{dados.Parcelas})" : dados.Descricao.Trim(),
                Categoria = Limpar(dados.Categoria),
                Contraparte = Limpar(dados.Contraparte),
                Observacao = Limpar(dados.Observacao),
                Classificacao = dados.Classificacao,
                ValorCentavos = valores[i],
                Vencimento = dados.Vencimento.Date.AddMonths(i),
                PagoEm = dados.JaPago ? agora : null,
                FormaPagamento = dados.JaPago ? dados.Forma ?? Models.FormaPagamento.Dinheiro : null,
                GrupoId = grupo,
                CompraId = compraId,
                Parcela = i + 1,
                TotalParcelas = dados.Parcelas,
                CriadoEm = agora,
                Operador = Limpar(operador) ?? Limpar(OperadorAtual.Nome)
            });
        }
        return criados;
    }

    public async Task EditarAsync(int id, string descricao, long valorCentavos, DateTime vencimento,
        string? categoria, string? contraparte, string? observacao, ClassificacaoLancamento? classificacao = null)
    {
        Validar(descricao, valorCentavos);
        await using var db = await _fabrica.CreateDbContextAsync();
        var l = await ObterAsync(db, id);
        if (classificacao is { } nova) ValidarClassificacao(l.Tipo, nova, l.CompraId is not null);
        if (l.Cancelado) throw new RegraDeNegocioException("Lançamento cancelado não pode ser editado.");
        if (l.PagoEm is not null) throw new RegraDeNegocioException("Lançamento já pago não pode ser editado. Estorne o pagamento primeiro.");
        await ExigirSemChequePendenteAsync(db, l.Id);

        l.Descricao = descricao.Trim();
        l.ValorCentavos = valorCentavos;
        l.Vencimento = vencimento.Date;
        l.Categoria = Limpar(categoria);
        l.Contraparte = Limpar(contraparte);
        l.Observacao = Limpar(observacao);
        if (classificacao is { } c) l.Classificacao = c;
        await db.SaveChangesAsync();
    }

    public async Task PagarAsync(int id, FormaPagamento forma, DateTime? quando = null)
    {
        if (forma == FormaPagamento.APrazo) throw new RegraDeNegocioException("Escolha como foi pago (dinheiro, Pix, cartão...).");
        await using var db = await _fabrica.CreateDbContextAsync();
        var l = await ObterAsync(db, id);
        if (l.Cancelado) throw new RegraDeNegocioException("Lançamento cancelado não pode ser pago.");
        if (l.PagoEm is not null) throw new RegraDeNegocioException("Esse lançamento já está pago.");
        await ExigirSemChequePendenteAsync(db, l.Id);

        var data = quando ?? _agora();
        if (data.Date > _agora().Date) throw new RegraDeNegocioException("A data do pagamento não pode ser no futuro.");
        l.PagoEm = data;
        l.FormaPagamento = forma;
        await db.SaveChangesAsync();
    }

    public async Task EstornarPagamentoAsync(int id)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var l = await ObterAsync(db, id);
        if (l.PagoEm is null) throw new RegraDeNegocioException("Esse lançamento não está pago.");
        if (await db.ChequesEmitidos.AnyAsync(c => c.LancamentoId == l.Id && c.Situacao == SituacaoChequeEmitido.Compensado))
            throw new RegraDeNegocioException("Essa conta foi paga por um cheque emitido que compensou. Para desfazer, corrija ou retire a conta (fica o histórico).");
        l.PagoEm = null;
        l.FormaPagamento = null;
        AtividadeService.Registrar(db, TipoAtividade.PagamentoEstornado,
            $"Estornou o pagamento de \"{l.Descricao}\" ({Dinheiro.Formatar(l.ValorCentavos)})", $"Lançamento #{l.Id}");
        await db.SaveChangesAsync();
    }

    public async Task CancelarAsync(int id, string motivo)
    {
        if ((motivo ?? "").Trim().Length < 3) throw new RegraDeNegocioException("Informe o motivo do cancelamento (pelo menos 3 letras).");
        await using var db = await _fabrica.CreateDbContextAsync();
        var l = await ObterAsync(db, id);
        if (l.Cancelado) throw new RegraDeNegocioException("Esse lançamento já está cancelado.");
        if (l.PagoEm is not null) throw new RegraDeNegocioException("Lançamento pago não pode ser cancelado. Estorne o pagamento primeiro.");
        await ExigirSemChequePendenteAsync(db, l.Id);
        l.Cancelado = true;
        l.MotivoCancelamento = motivo!.Trim();
        l.CanceladoEm = _agora();
        l.CanceladoPor = Limpar(OperadorAtual.Nome);
        AtividadeService.Registrar(db, TipoAtividade.LancamentoCancelado,
            $"Cancelou \"{l.Descricao}\" ({Dinheiro.Formatar(l.ValorCentavos)}): {motivo.Trim()}", $"Lançamento #{l.Id}", null, l.CanceladoEm);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// RETIRA um lançamento, mesmo já pago (ex.: lançamento de teste ou duplicado): ele não é apagado, fica cancelado no
    /// histórico com o motivo, quem e quando, e deixa de contar nos saldos, no resumo e no DRE. A trilha em Atividades é
    /// gravada na mesma transação. Conta que veio de uma compra de mercadoria se cancela pela compra.
    /// </summary>
    public async Task RetirarAsync(int id, string motivo)
    {
        var texto = ValidarMotivo(motivo, "da retirada");
        await using var db = await _fabrica.CreateDbContextAsync();
        var l = await ObterAsync(db, id);
        ValidarCorrigivel(l);
        await ExigirSemChequePendenteAsync(db, l.Id);

        var agora = _agora();
        l.Cancelado = true;
        l.MotivoCancelamento = texto;
        l.CanceladoEm = agora;
        l.CanceladoPor = Limpar(OperadorAtual.Nome);
        var pago = l.PagoEm is not null ? " (já estava pago: o valor sai dos saldos)" : "";
        AtividadeService.Registrar(db, TipoAtividade.LancamentoRetirado,
            $"Retirou \"{l.Descricao}\" ({Dinheiro.Formatar(l.ValorCentavos)}){pago}: {texto}", $"Lançamento #{l.Id}", null, agora);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// CORRIGE um lançamento (inclusive já pago): o original é cancelado com o motivo e nasce um lançamento novo, já com os dados
    /// certos, ligado ao original. Os dois gravam juntos, com o registro em Atividades, ou nenhum grava.
    /// </summary>
    public async Task<Lancamento> CorrigirAsync(int id, DadosCorrecaoLancamento dados, string motivo)
    {
        var texto = ValidarMotivo(motivo, "da correção");
        Validar(dados.Descricao, dados.ValorCentavos);
        await using var db = await _fabrica.CreateDbContextAsync();
        var original = await ObterAsync(db, id);
        ValidarCorrigivel(original);
        await ExigirSemChequePendenteAsync(db, original.Id);
        var classificacao = dados.Classificacao ?? original.Classificacao;
        ValidarClassificacao(original.Tipo, classificacao, false);

        var agora = _agora();
        var pagoEm = original.PagoEm is null ? null : dados.PagoEm ?? original.PagoEm;
        if (pagoEm is DateTime p && p.Date > agora.Date) throw new RegraDeNegocioException("A data do pagamento não pode ser no futuro.");

        var operador = Limpar(OperadorAtual.Nome);
        var novo = new Lancamento
        {
            Tipo = original.Tipo,
            Descricao = dados.Descricao.Trim(),
            Categoria = Limpar(dados.Categoria),
            Contraparte = Limpar(dados.Contraparte),
            Observacao = Limpar(dados.Observacao),
            Classificacao = classificacao,
            ValorCentavos = dados.ValorCentavos,
            Vencimento = dados.Vencimento.Date,
            PagoEm = pagoEm,
            FormaPagamento = original.FormaPagamento,
            ContaId = original.ContaId,
            GrupoId = original.GrupoId,
            Parcela = original.Parcela,
            TotalParcelas = original.TotalParcelas,
            CriadoEm = agora,
            Operador = operador,
            CorrigeLancamentoId = original.Id
        };

        var motivoGravado = $"Corrigido: {texto}";
        original.Cancelado = true;
        original.MotivoCancelamento = motivoGravado.Length > 200 ? motivoGravado[..200] : motivoGravado;
        original.CanceladoEm = agora;
        original.CanceladoPor = operador;
        db.Lancamentos.Add(novo);

        var mudancas = new List<string>();
        if (original.ValorCentavos != novo.ValorCentavos) mudancas.Add($"valor {Dinheiro.Formatar(original.ValorCentavos)} → {Dinheiro.Formatar(novo.ValorCentavos)}");
        if (original.Vencimento.Date != novo.Vencimento) mudancas.Add($"vencimento {original.Vencimento:dd/MM/yyyy} → {novo.Vencimento:dd/MM/yyyy}");
        if (original.Descricao != novo.Descricao) mudancas.Add($"descrição \"{original.Descricao}\" → \"{novo.Descricao}\"");
        if (original.Categoria != novo.Categoria) mudancas.Add($"categoria {original.Categoria ?? "(nenhuma)"} → {novo.Categoria ?? "(nenhuma)"}");
        if (original.Classificacao != novo.Classificacao) mudancas.Add("classificação");
        if (original.PagoEm != novo.PagoEm) mudancas.Add($"data do pagamento {original.PagoEm:dd/MM/yyyy} → {novo.PagoEm:dd/MM/yyyy}");
        var resumo = mudancas.Count == 0 ? "sem mudança de valores" : string.Join("; ", mudancas);
        AtividadeService.Registrar(db, TipoAtividade.LancamentoCorrigido,
            $"Corrigiu \"{original.Descricao}\" ({resumo}): {texto}", $"Lançamento #{original.Id}", null, agora);
        await db.SaveChangesAsync();
        return novo;
    }

    private static string ValidarMotivo(string? motivo, string de)
    {
        var texto = (motivo ?? "").Trim();
        if (texto.Length < 3) throw new RegraDeNegocioException($"Informe o motivo {de} (pelo menos 3 letras).");
        if (texto.Length > 150) throw new RegraDeNegocioException("O motivo pode ter no máximo 150 caracteres.");
        return texto;
    }

    /// <summary>Conta com cheque emitido pendente não muda até o cheque ser compensado ou cancelado.</summary>
    private static async Task ExigirSemChequePendenteAsync(PdvDbContext db, int lancamentoId)
    {
        if (await db.ChequesEmitidos.AnyAsync(c => c.LancamentoId == lancamentoId && c.Situacao == SituacaoChequeEmitido.Pendente))
            throw new RegraDeNegocioException("Essa conta tem um cheque emitido pendente. Compense ou cancele o cheque (em Contas e saldos > Cheques emitidos) antes.");
    }

    private static void ValidarCorrigivel(Lancamento l)
    {
        if (l.Cancelado) throw new RegraDeNegocioException("Esse lançamento já está cancelado.");
        if (l.CompraId is not null)
            throw new RegraDeNegocioException("Essa conta veio de uma compra de mercadoria: para desfazer, cancele a compra.");
    }

    /// <summary>Lista pelo vencimento dentro do período, do mais antigo para o mais novo.</summary>
    public async Task<IReadOnlyList<Lancamento>> ListarAsync(FiltroLancamentos filtro)
    {
        var inicio = filtro.De.Date;
        var fim = filtro.Ate.Date.AddDays(1);
        await using var db = await _fabrica.CreateDbContextAsync();
        var consulta = db.Lancamentos.AsNoTracking().Where(l => l.Vencimento >= inicio && l.Vencimento < fim);
        if (filtro.Tipo is { } tipo) consulta = consulta.Where(l => l.Tipo == tipo);
        var lista = await consulta.ToListAsync();

        var hoje = _agora();
        if (filtro.Situacao is { } sit) lista = lista.Where(l => RegrasFinanceiras.Situacao(l, hoje) == sit).ToList();
        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var t = filtro.Texto.Trim();
            lista = lista.Where(l =>
                l.Descricao.Contains(t, StringComparison.CurrentCultureIgnoreCase) ||
                (l.Contraparte?.Contains(t, StringComparison.CurrentCultureIgnoreCase) ?? false) ||
                (l.Categoria?.Contains(t, StringComparison.CurrentCultureIgnoreCase) ?? false)).ToList();
        }
        return lista.OrderBy(l => l.Vencimento).ThenBy(l => l.Id).ToList();
    }

    public async Task<ResumoFinanceiro> ResumoAsync(DateTime de, DateTime ate)
    {
        var inicio = de.Date;
        var fim = ate.Date.AddDays(1);
        var hoje = _agora();

        var vendas = await new RelatorioService(_fabrica).VendasPorPeriodoAsync(de, ate);

        await using var db = await _fabrica.CreateDbContextAsync();
        var ajustesDosTitulos = ContaCorrente.AjustesNaReceita(vendas.Vendas,
            await db.AjustesTitulosPrazo.AsNoTracking().ToListAsync());
        var todos = await db.Lancamentos.AsNoTracking().Where(l => !l.Cancelado).ToListAsync();

        // Conta paga de uma COMPRA de mercadoria não é despesa do período: o custo dela já entra no lucro bruto quando a peça
        // é vendida. Contar as duas coisas descontaria o custo duas vezes no resultado.
        var pagosNoPeriodo = todos.Where(l => l.PagoEm >= inicio && l.PagoEm < fim && l.CompraId is null).ToList();
        // Só a classificação "padrão" é despesa/receita do resultado; aporte, retirada e afins movem o saldo e ficam de fora.
        var resultado = pagosNoPeriodo.Where(l => l.Classificacao == ClassificacaoLancamento.Padrao).ToList();
        long Soma(ClassificacaoLancamento c) => pagosNoPeriodo.Where(l => l.Classificacao == c).Sum(l => l.ValorCentavos);
        var abertos = todos.Where(l => l.PagoEm is null).ToList();
        var atrasados = abertos.Where(l => l.Vencimento.Date < hoje.Date).ToList();

        // "A pagar / a receber": o que está em aberto e vence até o fim do período (inclui o atrasado de antes).
        var abertosAteOFim = abertos.Where(l => l.Vencimento < fim).ToList();

        // A taxa que a operadora desconta do cartão também é despesa (o motor financeiro conta igual).
        var taxasCartao = await db.LiquidacoesCartao.AsNoTracking()
            .Where(x => !x.Cancelada && x.Data >= inicio && x.Data < fim).SumAsync(x => x.TaxaCentavos);

        var porCategoria = resultado.Where(l => l.Tipo == TipoLancamento.Despesa)
            .GroupBy(l => l.Categoria ?? "Sem categoria")
            .Select(g => new ResumoCategoriaFinanceira(g.Key, g.Sum(l => l.ValorCentavos)))
            .ToList();
        if (taxasCartao > 0) porCategoria.Add(new ResumoCategoriaFinanceira("Taxas de cartão", taxasCartao));
        porCategoria = porCategoria.OrderByDescending(c => c.TotalCentavos).ToList();

        return new ResumoFinanceiro(
            de.Date, ate.Date,
            vendas.TotalCentavos, vendas.CustoTotalCentavos,
            resultado.Where(l => l.Tipo == TipoLancamento.Receita).Sum(l => l.ValorCentavos),
            resultado.Where(l => l.Tipo == TipoLancamento.Despesa).Sum(l => l.ValorCentavos) + taxasCartao,
            abertosAteOFim.Where(l => l.Tipo == TipoLancamento.Receita).Sum(l => l.ValorCentavos),
            abertosAteOFim.Where(l => l.Tipo == TipoLancamento.Despesa).Sum(l => l.ValorCentavos),
            atrasados.Count, atrasados.Sum(l => l.ValorCentavos),
            porCategoria,
            Soma(ClassificacaoLancamento.OutraEntrada), Soma(ClassificacaoLancamento.Aporte),
            Soma(ClassificacaoLancamento.RetiradaProprietario), Soma(ClassificacaoLancamento.OutraSaida), ajustesDosTitulos,
            vendas.QuantidadeVendas);
    }

    private static void ValidarClassificacao(TipoLancamento tipo, ClassificacaoLancamento classificacao, bool deCompra)
    {
        if (!RegrasFinanceiras.ClassificacoesDe(tipo).Contains(classificacao))
            throw new RegraDeNegocioException("Essa classificação não vale para este tipo de lançamento.");
        if (deCompra && classificacao != ClassificacaoLancamento.Padrao)
            throw new RegraDeNegocioException("Conta de compra de mercadoria não pode ter classificação especial.");
    }

    private static async Task<Lancamento> ObterAsync(PdvDbContext db, int id) =>
        await db.Lancamentos.FirstOrDefaultAsync(l => l.Id == id)
        ?? throw new RegraDeNegocioException("Lançamento não encontrado.");

    private static void Validar(string descricao, long valorCentavos)
    {
        if (string.IsNullOrWhiteSpace(descricao)) throw new RegraDeNegocioException("Informe a descrição.");
        if (descricao.Trim().Length > 200) throw new RegraDeNegocioException("A descrição pode ter no máximo 200 caracteres.");
        if (valorCentavos <= 0) throw new RegraDeNegocioException("O valor deve ser maior que zero.");
    }

    private static string? Limpar(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
