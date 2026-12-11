namespace NexusLS.Core.Models;

/// <summary>
/// Uma parte do pagamento de uma venda dividida (ex.: R$ 50 em dinheiro + R$ 30 no Pix). Só existe em venda
/// paga em mais de uma forma; a venda de uma forma só não tem partes (vale a <see cref="Venda.FormaPagamento"/>).
/// </summary>
public class PagamentoVenda
{
    public int Id { get; set; }
    public int VendaId { get; set; }
    public FormaPagamento Forma { get; set; }

    /// <summary>Quanto entrou por esta forma (no crédito, já com o acréscimo do cartão).</summary>
    public long ValorCentavos { get; set; }

    /// <summary>Parcelas (só no crédito; nas demais é 1).</summary>
    public int Parcelas { get; set; } = 1;

    /// <summary>Só no dinheiro: quanto o cliente entregou e o troco devolvido.</summary>
    public long? ValorRecebidoCentavos { get; set; }
    public long TrocoCentavos { get; set; }
}

/// <summary>Uma parte pedida na hora de finalizar (antes do acréscimo do crédito, que o serviço calcula).</summary>
/// <param name="ValorCentavos">Parte do valor da venda paga nesta forma (sem o acréscimo do cartão).</param>
/// <param name="ValorRecebidoCentavos">Dinheiro: quanto o cliente entregou (nulo = exatamente a parte).</param>
public record ParteDoPagamento(FormaPagamento Forma, long ValorCentavos, int Parcelas = 1, long? ValorRecebidoCentavos = null);

/// <summary>Uma parte do pagamento já resolvida, como o caixa, o cupom e os relatórios a veem (venda antiga ou dividida).</summary>
public record ParteVista(FormaPagamento Forma, long ValorCentavos, int Parcelas, long? ValorRecebidoCentavos, long TrocoCentavos);
