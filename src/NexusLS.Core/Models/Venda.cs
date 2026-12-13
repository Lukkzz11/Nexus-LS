namespace NexusLS.Core.Models;

public class Venda : EntidadeSincronizavel
{
    public int Id { get; set; }
    public DateTime DataHora { get; set; }

    /// <summary>Tabela de preço usada nesta venda (varejo ou atacado).</summary>
    public TabelaPreco TabelaPreco { get; set; } = TabelaPreco.Varejo;

    public long SubtotalCentavos { get; set; }
    public long DescontoCentavos { get; set; }
    /// <summary>Acréscimo do cartão de crédito (igual ao do ERP: 5%, 7%, 9% ou 10% conforme as parcelas). Total = Subtotal - Desconto + Acréscimo.</summary>
    public long AcrescimoCentavos { get; set; }

    public long TotalCentavos { get; set; }

    public FormaPagamento FormaPagamento { get; set; }

    /// <summary>Parcelas do cartão de crédito (1 a 4). Nas demais formas fica 1.</summary>
    public int Parcelas { get; set; } = 1;

    /// <summary>Só para dinheiro: quanto o cliente entregou.</summary>
    public long? ValorRecebidoCentavos { get; set; }
    public long TrocoCentavos { get; set; }

    /// <summary>Cliente da venda (obrigatório na venda a prazo, opcional nas demais).</summary>
    public int? ClienteId { get; set; }
    public Cliente? Cliente { get; set; }

    /// <summary>Nome de quem fez a venda (vem de Configurações → Operador).</summary>
    public string? Operador { get; set; }

    /// <summary>Venda cancelada nunca é apagada; apenas marcada.</summary>
    public bool Cancelada { get; set; }
    public DateTime? DataCancelamento { get; set; }

    /// <summary>Por que a venda foi cancelada (obrigatório ao cancelar), e quem cancelou.</summary>
    public string? MotivoCancelamento { get; set; }
    public string? CanceladoPor { get; set; }

    /// <summary>Ao cancelar, os itens voltaram ao estoque? (Pode-se cancelar sem devolver, ex.: peça danificada.)</summary>
    public bool EstoqueDevolvido { get; set; }

    /// <summary>Código da tentativa que gerou esta venda (nulo nas vendas antigas). Único: impede gravar a mesma venda duas vezes.</summary>
    public Guid? ChaveUnica { get; set; }

    /// <summary>Vale-troca usado nesta venda (nulo se não usou).</summary>
    public int? ValeTrocaId { get; set; }

    /// <summary>
    /// Parte do total paga com o vale-troca. O <see cref="TotalCentavos"/> continua sendo a venda inteira (receita); o que
    /// entrou de dinheiro de verdade, na forma de pagamento, é <see cref="ValorPagoCentavos"/>.
    /// </summary>
    public long ValeTrocaCentavos { get; set; }

    /// <summary>O que entrou pela forma de pagamento (gaveta, Pix, cartão...): o total menos a parte paga com vale-troca.</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public long ValorPagoCentavos => TotalCentavos - ValeTrocaCentavos;

    public List<ItemVenda> Itens { get; set; } = new();

    /// <summary>Partes do pagamento, só quando a venda foi paga em mais de uma forma (senão fica vazia).</summary>
    public List<PagamentoVenda> Pagamentos { get; set; } = new();

    /// <summary>
    /// Quanto da venda ficou a prazo, quando o pagamento foi dividido (0 nas demais). Na venda 100% a prazo (modelo antigo) fica
    /// 0 e vale o total: use <see cref="ValorAPrazoCentavos"/> para ler.
    /// </summary>
    public long PrazoParteCentavos { get; set; }

    /// <summary>Em quantas parcelas mensais a parte a prazo será paga (1 = uma só, em 30 dias). Só vale quando há valor a prazo.</summary>
    public int ParcelasPrazo { get; set; } = 1;

    /// <summary>Texto curto da forma de pagamento para listas ("Pix", ou "Dinheiro + Pix" na venda dividida).</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string PagamentoTexto => Services.SelecaoPagamento.Resumo(this);

    /// <summary>Venda paga em mais de uma forma?</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public bool Dividida => Pagamentos.Count > 1;

    /// <summary>Quanto desta venda vai para a conta do cliente (o total, na venda a prazo inteira; a parte, na dividida).</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public long ValorAPrazoCentavos =>
        PrazoParteCentavos > 0 ? PrazoParteCentavos
        : FormaPagamento == FormaPagamento.APrazo ? TotalCentavos : 0;

    /// <summary>Quanto cada forma recebeu desta venda, para somar por forma (venda de uma forma só = o total na forma dela).</summary>
    public IEnumerable<(FormaPagamento Forma, long Valor)> ValoresPorForma() =>
        Dividida ? Pagamentos.Select(p => (p.Forma, p.ValorCentavos)) : new[] { (FormaPagamento, TotalCentavos) };

    /// <summary>
    /// As partes do pagamento como o caixa e os relatórios devem ler: as gravadas (venda dividida) ou, na venda antiga, uma só
    /// com a forma e o que entrou por ela (o total menos o vale-troca).
    /// </summary>
    public IReadOnlyList<ParteVista> Partes() =>
        Pagamentos.Count > 0
            ? Pagamentos.Select(p => new ParteVista(p.Forma, p.ValorCentavos, p.Parcelas, p.ValorRecebidoCentavos, p.TrocoCentavos)).ToList()
            : new[] { new ParteVista(FormaPagamento, ValorPagoCentavos, Parcelas, ValorRecebidoCentavos, TrocoCentavos) };
}
