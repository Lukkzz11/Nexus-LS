using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>
/// Uma venda a prazo vista como "título a receber". <see cref="TotalCentavos"/> é o valor DEVIDO (o da venda, ou o do último
/// ajuste); <see cref="ValorOriginalCentavos"/> é o total da venda, que nunca muda.
/// </summary>
public record TituloAReceber(int VendaId, DateTime DataVenda, DateTime Vencimento, long TotalCentavos, long PagoCentavos,
    long ValorOriginalCentavos = 0, bool Ajustado = false, int Parcela = 1, int TotalParcelas = 1)
{
    /// <summary>"Venda nº 12" ou, na venda parcelada, "Venda nº 12 (2 de 3)".</summary>
    public string Rotulo => TotalParcelas > 1 ? $"venda nº {VendaId} ({Parcela} de {TotalParcelas})" : $"venda nº {VendaId}";

    public long SaldoCentavos => TotalCentavos - PagoCentavos;
    public bool Quitado => SaldoCentavos <= 0;
    public bool VencidoEm(DateTime agora) => !Quitado && agora.Date > Vencimento.Date;

    /// <summary>Quanto o ajuste mexeu no valor (negativo = abatimento, positivo = acréscimo).</summary>
    public long AjusteCentavos => ValorOriginalCentavos == 0 ? 0 : TotalCentavos - ValorOriginalCentavos;
}

/// <summary>A dívida de um cliente: títulos (mais antigo primeiro) e o quanto já foi pago.</summary>
public record ContaCliente(IReadOnlyList<TituloAReceber> Titulos, long TotalPagoCentavos)
{
    public long SaldoDevedorCentavos => Titulos.Sum(t => t.SaldoCentavos);

    /// <summary>
    /// A venda inteira como um título só: valor e pago somados, e o vencimento da primeira parcela ainda em aberto (ou o da
    /// última, se tudo foi pago). Serve para as regras que olham a venda toda (cancelar, trocar, mudar de cliente).
    /// </summary>
    public TituloAReceber? DaVenda(int vendaId)
    {
        var parcelas = Titulos.Where(t => t.VendaId == vendaId).OrderBy(t => t.Parcela).ToList();
        if (parcelas.Count == 0) return null;
        if (parcelas.Count == 1) return parcelas[0];
        var proxima = parcelas.FirstOrDefault(t => !t.Quitado) ?? parcelas[^1];
        return proxima with
        {
            TotalCentavos = parcelas.Sum(t => t.TotalCentavos), PagoCentavos = parcelas.Sum(t => t.PagoCentavos),
            ValorOriginalCentavos = parcelas.Sum(t => t.ValorOriginalCentavos), Parcela = 1, TotalParcelas = parcelas.Count
        };
    }
}

/// <summary>
/// Cálculo da dívida. Cada pagamento abate primeiro a venda a prazo mais antiga (FIFO) e o que sobra vai para a seguinte.
/// Não há tabela de "baixas": o resultado é sempre recalculado das vendas, dos ajustes de título e dos pagamentos, então
/// nunca fica fora de sintonia. Toda tela e serviço que fala em dívida usa este cálculo (e só ele).
/// </summary>
public static class ContaCorrente
{
    public const int PrazoEmDias = 30;

    /// <param name="ajustes">Os ajustes de título das vendas (o mais recente de cada venda vale). Obrigatório de propósito: quem
    /// calcula a dívida sem olhar os ajustes mostraria um número diferente do resto do programa.</param>
    public static ContaCliente Calcular(IEnumerable<Venda> vendas, IEnumerable<PagamentoCliente> pagamentos,
        IEnumerable<AjusteTituloPrazo> ajustes)
    {
        var restante = pagamentos.Sum(p => p.ValorCentavos);
        var vigentes = UltimoPorParcela(ajustes);
        var titulos = new List<TituloAReceber>();

        foreach (var v in vendas
                     .Where(v => !v.Cancelada && v.ValorAPrazoCentavos > 0)
                     .OrderBy(v => v.DataHora).ThenBy(v => v.Id))
        {
            // Venda parcelada: uma parcela por mês; cada parcela pode ter o seu próprio ajuste de valor e vencimento.
            var basicas = ParcelasBasicas(v);
            for (var k = 1; k <= basicas.Count; k++)
            {
                var (baseValor, baseVenc) = basicas[k - 1];
                var devido = baseValor;
                var vencimento = baseVenc;
                var ajustado = false;
                if (vigentes.TryGetValue((v.Id, k), out var ajuste))
                {
                    devido = ajuste.ValorNovoCentavos;
                    vencimento = ajuste.VencimentoNovo;
                    ajustado = true;
                }
                var pago = Math.Min(restante, devido);
                restante -= pago;
                titulos.Add(new TituloAReceber(v.Id, v.DataHora, vencimento, devido, pago, baseValor, ajustado, k, basicas.Count));
            }
        }
        return new ContaCliente(titulos, pagamentos.Sum(p => p.ValorCentavos));
    }

    /// <summary>
    /// As parcelas da venda sem nenhum ajuste: (valor, vencimento). Uma parcela só vence em 30 dias; parceladas vencem de 30 em 30
    /// dias, as iguais primeiro e a última leva a sobra dos centavos.
    /// </summary>
    public static List<(long Valor, DateTime Vencimento)> ParcelasBasicas(Venda v)
    {
        var quantas = Math.Max(1, v.ParcelasPrazo);
        var parcela = v.ValorAPrazoCentavos / quantas;
        var lista = new List<(long, DateTime)>();
        for (var k = 1; k <= quantas; k++)
            lista.Add((k == quantas ? v.ValorAPrazoCentavos - parcela * (quantas - 1) : parcela, v.DataHora.AddDays(PrazoEmDias * k)));
        return lista;
    }

    /// <summary>O ajuste mais recente de cada parcela de cada venda (o que vale agora), por (venda, parcela).</summary>
    public static Dictionary<(int VendaId, int Parcela), AjusteTituloPrazo> UltimoPorParcela(IEnumerable<AjusteTituloPrazo> ajustes) => ajustes
        .GroupBy(a => (a.VendaId, Math.Max(1, a.Parcela)))
        .ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.CriadoEm).ThenByDescending(a => a.Id).First());

    /// <summary>
    /// Quanto os ajustes mexeram na receita de UMA venda a prazo (valor devido atual das parcelas menos o das parcelas sem ajuste).
    /// Venda cancelada ou sem prazo não tem.
    /// </summary>
    public static long AjusteNaReceitaDaVenda(Venda v, IReadOnlyDictionary<(int VendaId, int Parcela), AjusteTituloPrazo> vigentes)
    {
        if (v.Cancelada || v.ValorAPrazoCentavos <= 0) return 0;
        var basicas = ParcelasBasicas(v);
        long soma = 0;
        for (var k = 1; k <= basicas.Count; k++)
            if (vigentes.TryGetValue((v.Id, k), out var a)) soma += a.ValorNovoCentavos - basicas[k - 1].Valor;
        return soma;
    }

    /// <summary>
    /// Quanto os ajustes de título mexeram na receita das vendas dadas (negativo = abatimento, positivo = acréscimo):
    /// valor devido atual menos o total da venda. Só conta venda a prazo não cancelada.
    /// </summary>
    public static long AjustesNaReceita(IEnumerable<Venda> vendas, IEnumerable<AjusteTituloPrazo> ajustes)
    {
        var vigentes = UltimoPorParcela(ajustes);
        return vendas.Sum(v => AjusteNaReceitaDaVenda(v, vigentes));
    }
}
