using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>Pagamento, lançamentos (vales, bônus, descontos) e arquivos de cada funcionário.</summary>
public class FuncionarioExtrasService
{
    public static readonly string[] TiposDeArquivo = { "Folha de pagamento", "Contrato", "Documento pessoal", "Atestado", "Comprovante", "Outro" };
    public static readonly string[] Frequencias = { "Mensal", "Quinzenal", "Semanal" };
    public static readonly string[] TiposDeRemuneracao = { "Salário fixo", "Fixo + comissão", "Só comissão", "Por hora" };
    public static readonly string[] FormasDeRecebimento = { "Pix", "Transferência", "Dinheiro" };

    /// <summary>Arquivos grandes demais pesam no banco e no backup.</summary>
    public const long LimiteDoArquivo = 25L * 1024 * 1024;

    private readonly IDbContextFactory<PdvDbContext> _fabrica;
    private readonly Func<DateTime> _agora;

    public FuncionarioExtrasService(IDbContextFactory<PdvDbContext> fabrica, Func<DateTime>? agora = null)
    {
        _fabrica = fabrica;
        _agora = agora ?? (() => DateTime.Now);
    }

    // ----- pagamento -----

    public async Task<FuncionarioPagamento> ObterPagamentoAsync(int funcionarioId, CancellationToken ct = default)
    {
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        return await db.FuncionarioPagamentos.AsNoTracking().FirstOrDefaultAsync(p => p.FuncionarioId == funcionarioId, ct)
            ?? new FuncionarioPagamento { FuncionarioId = funcionarioId };
    }

    public async Task SalvarPagamentoAsync(FuncionarioPagamento p, CancellationToken ct = default)
    {
        if (p.FuncionarioId <= 0) throw new RegraDeNegocioException("Salve o funcionário antes de guardar o pagamento.");
        if (!Frequencias.Contains(p.Frequencia)) p.Frequencia = "Mensal";
        if (!TiposDeRemuneracao.Contains(p.Tipo)) p.Tipo = "Fixo + comissão";
        if (!FormasDeRecebimento.Contains(p.FormaRecebimento)) p.FormaRecebimento = "Pix";
        p.ValeTransporteCentavos = Math.Max(0, p.ValeTransporteCentavos);
        p.ValeAlimentacaoCentavos = Math.Max(0, p.ValeAlimentacaoCentavos);
        p.MetaMensalCentavos = Math.Max(0, p.MetaMensalCentavos);
        p.BonusMetaCentavos = Math.Max(0, p.BonusMetaCentavos);
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        var atual = await db.FuncionarioPagamentos.FirstOrDefaultAsync(x => x.FuncionarioId == p.FuncionarioId, ct);
        if (atual is null) { p.Id = 0; db.FuncionarioPagamentos.Add(p); }
        else
        {
            atual.Frequencia = p.Frequencia; atual.Tipo = p.Tipo; atual.DiaPagamento = p.DiaPagamento;
            atual.ValeTransporteCentavos = p.ValeTransporteCentavos; atual.ValeAlimentacaoCentavos = p.ValeAlimentacaoCentavos;
            atual.MetaMensalCentavos = p.MetaMensalCentavos; atual.BonusMetaCentavos = p.BonusMetaCentavos;
            atual.FormaRecebimento = p.FormaRecebimento; atual.ChavePix = p.ChavePix;
        }
        await db.SaveChangesAsync(ct);
    }

    // ----- lançamentos -----

    public async Task<List<FuncionarioLancamento>> ListarLancamentosAsync(int funcionarioId, CancellationToken ct = default)
    {
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        return await db.FuncionarioLancamentos.AsNoTracking().Where(l => l.FuncionarioId == funcionarioId)
            .OrderByDescending(l => l.Data).ThenByDescending(l => l.Id).ToListAsync(ct);
    }

    public async Task<FuncionarioLancamento> AdicionarLancamentoAsync(int funcionarioId, TipoLancamentoFuncionario tipo, long valorCentavos, string? motivo, string? periodo = null, CancellationToken ct = default)
    {
        if (valorCentavos <= 0) throw new RegraDeNegocioException("Informe um valor maior que zero.");
        var l = new FuncionarioLancamento
        {
            FuncionarioId = funcionarioId, Tipo = tipo, ValorCentavos = valorCentavos,
            Motivo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim(), Periodo = periodo, Data = _agora()
        };
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        db.FuncionarioLancamentos.Add(l);
        await db.SaveChangesAsync(ct);
        return l;
    }

    public async Task RemoverLancamentoAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        var l = await db.FuncionarioLancamentos.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (l is null) return;
        db.FuncionarioLancamentos.Remove(l);
        await db.SaveChangesAsync(ct);
    }

    // ----- arquivos -----

    public async Task<List<FuncionarioArquivo>> ListarArquivosAsync(int funcionarioId, CancellationToken ct = default)
    {
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        // Sem o conteúdo: a lista é leve; o arquivo só é lido ao abrir.
        return await db.FuncionarioArquivos.AsNoTracking().Where(a => a.FuncionarioId == funcionarioId)
            .OrderByDescending(a => a.Data).ThenByDescending(a => a.Id)
            .Select(a => new FuncionarioArquivo { Id = a.Id, FuncionarioId = a.FuncionarioId, Nome = a.Nome, Tipo = a.Tipo, Data = a.Data, Tamanho = a.Tamanho })
            .ToListAsync(ct);
    }

    public async Task<FuncionarioArquivo> AdicionarArquivoAsync(int funcionarioId, string nome, string tipo, byte[] conteudo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(nome)) throw new RegraDeNegocioException("O arquivo precisa de um nome.");
        if (conteudo.Length == 0) throw new RegraDeNegocioException("O arquivo está vazio.");
        if (conteudo.Length > LimiteDoArquivo) throw new RegraDeNegocioException($"O arquivo passa de {LimiteDoArquivo / 1024 / 1024} MB. Reduza ou divida.");
        var a = new FuncionarioArquivo
        {
            FuncionarioId = funcionarioId, Nome = System.IO.Path.GetFileName(nome.Trim()),
            Tipo = TiposDeArquivo.Contains(tipo) ? tipo : "Outro", Data = _agora(), Tamanho = conteudo.Length, Conteudo = conteudo
        };
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        db.FuncionarioArquivos.Add(a);
        await db.SaveChangesAsync(ct);
        return a;
    }

    public async Task<byte[]?> LerArquivoAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        return await db.FuncionarioArquivos.AsNoTracking().Where(a => a.Id == id).Select(a => a.Conteudo).FirstOrDefaultAsync(ct);
    }

    public async Task RemoverArquivoAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        var a = await db.FuncionarioArquivos.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return;
        db.FuncionarioArquivos.Remove(a);
        await db.SaveChangesAsync(ct);
    }

    // ----- resumo do período -----

    /// <summary>Quanto pagar no período: salário proporcional + comissão + vales de transporte/alimentação + bônus − vales e descontos.</summary>
    public static long CalcularAPagar(FuncionarioPagamento p, long salarioMensalCentavos, long comissaoDoPeriodoCentavos, IEnumerable<FuncionarioLancamento> lancamentosDoPeriodo, out ResumoPagamento resumo)
    {
        var fator = p.Frequencia switch { "Quinzenal" => 0.5m, "Semanal" => 7m / 30m, _ => 1m };
        var fixo = p.Tipo == "Só comissão" ? 0 : (long)Math.Round(salarioMensalCentavos * fator, MidpointRounding.AwayFromZero);
        var comissao = p.Tipo == "Salário fixo" ? 0 : comissaoDoPeriodoCentavos;
        var beneficios = (long)Math.Round((p.ValeTransporteCentavos + p.ValeAlimentacaoCentavos) * fator, MidpointRounding.AwayFromZero);
        var lista = lancamentosDoPeriodo.Where(l => l.Tipo != TipoLancamentoFuncionario.Pagamento).ToList();
        var bonus = lista.Where(l => l.Tipo == TipoLancamentoFuncionario.Bonus).Sum(l => l.ValorCentavos);
        var descontos = lista.Where(l => l.Tipo is TipoLancamentoFuncionario.Vale or TipoLancamentoFuncionario.Desconto).Sum(l => l.ValorCentavos);
        var total = Math.Max(0, fixo + comissao + beneficios + bonus - descontos);
        resumo = new ResumoPagamento(fixo, comissao, beneficios, bonus, descontos, total);
        return total;
    }
}

public record ResumoPagamento(long SalarioCentavos, long ComissaoCentavos, long BeneficiosCentavos, long BonusCentavos, long DescontosCentavos, long TotalCentavos);
