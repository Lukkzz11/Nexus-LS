using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>
/// Tela "Dividir o pagamento" do PDV: o cliente paga uma parte em cada forma (ex.: R$ 50 em dinheiro e R$ 30 no Pix).
/// Cada Enter lança uma parte (o valor já vem preenchido com o que falta); a venda só finaliza quando falta R$ 0,00.
/// No máximo uma parte de cada tipo: dinheiro, Pix, cartão (débito ou crédito) e a prazo.
/// </summary>
public class SelecaoPagamentoDividido
{
    public static readonly FormaPagamento[] Formas =
    {
        FormaPagamento.Dinheiro, FormaPagamento.Pix, FormaPagamento.CartaoDebito, FormaPagamento.CartaoCredito, FormaPagamento.APrazo
    };

    private readonly List<ParteDoPagamento> _partes = new();

    /// <param name="baseCentavos">Total da venda depois do desconto (sem o acréscimo do crédito).</param>
    /// <param name="clienteId">Cliente da venda (obrigatório para lançar a parte a prazo).</param>
    public SelecaoPagamentoDividido(long baseCentavos, int? clienteId)
    {
        BaseCentavos = baseCentavos;
        ClienteId = clienteId;
        Forma = FormaPagamento.Dinheiro;
        ValorTexto = Dinheiro.FormatarParaEdicao(baseCentavos);
        RecebidoTexto = "";
    }

    public long BaseCentavos { get; }
    public int? ClienteId { get; }
    public IReadOnlyList<ParteDoPagamento> Partes => _partes;

    public FormaPagamento Forma { get; private set; }
    public int Parcelas { get; private set; } = 1;

    /// <summary>Parcelas do crediário da parte a prazo que está sendo lançada (1 a 12, uma por mês). Só vale na forma "A prazo".</summary>
    public int ParcelasPrazo { get; private set; } = 1;

    // Das partes já lançadas: quantas parcelas tem a parte a prazo (1 se não há parte a prazo).
    /// <summary>Parcelas da parte a prazo já lançada (1 se não há).</summary>
    public int ParcelasPrazoDaParteLancada => ParcelasPrazoLancadas;

    private int ParcelasPrazoLancadas => _partes.Any(p => p.Forma == FormaPagamento.APrazo) ? _parcelasPrazoDaParte : 1;
    private int _parcelasPrazoDaParte = 1;

    /// <summary>Quanto lançar agora nesta forma (começa com o que falta).</summary>
    public string ValorTexto { get; set; }

    /// <summary>Só no dinheiro: quanto o cliente entregou (para o troco). Vazio = exatamente o valor da parte.</summary>
    public string RecebidoTexto { get; set; }

    public long LancadoCentavos => _partes.Sum(p => p.ValorCentavos);
    public long FaltaCentavos => BaseCentavos - LancadoCentavos;

    /// <summary>Acréscimo do crédito (só sobre a parte do crédito já lançada).</summary>
    public long AcrescimoCentavos => _partes.Where(p => p.Forma == FormaPagamento.CartaoCredito)
        .Sum(p => TaxasCartao.Acrescimo(p.ValorCentavos, p.Parcelas));

    /// <summary>O que o cliente paga ao todo: o valor da venda mais o acréscimo do crédito.</summary>
    public long TotalACobrarCentavos => BaseCentavos + AcrescimoCentavos;

    /// <summary>Pode finalizar: duas ou mais partes e nada faltando.</summary>
    public bool Completo => _partes.Count >= 2 && FaltaCentavos == 0;

    public long? ValorCentavos => Dinheiro.TentarConverter(ValorTexto, out var c) ? c : null;
    public long? RecebidoCentavos => Dinheiro.TentarConverter(RecebidoTexto, out var c) ? c : null;

    private static int Tipo(FormaPagamento f) => f is FormaPagamento.CartaoDebito or FormaPagamento.CartaoCredito ? 3 : (int)f;

    public bool JaLancada(FormaPagamento forma) => _partes.Any(p => Tipo(p.Forma) == Tipo(forma));

    public void Proxima() => Trocar(+1);
    public void Anterior() => Trocar(-1);

    private void Trocar(int passo)
    {
        var i = Array.IndexOf(Formas, Forma);
        for (var n = 0; n < Formas.Length; n++)
        {
            i = (i + passo + Formas.Length) % Formas.Length;
            if (!JaLancada(Formas[i])) { Forma = Formas[i]; Parcelas = 1; ParcelasPrazo = 1; return; }
        }
    }

    public bool MaisParcelas()
    {
        if (Forma == FormaPagamento.APrazo)
        {
            if (ParcelasPrazo >= VendaService.ParcelasPrazoMaximo) return false;
            ParcelasPrazo++;
            return true;
        }
        if (Forma != FormaPagamento.CartaoCredito || Parcelas >= SelecaoPagamento.MaxParcelas) return false;
        Parcelas++;
        return true;
    }

    public bool MenosParcelas()
    {
        if (Forma == FormaPagamento.APrazo)
        {
            if (ParcelasPrazo <= 1) return false;
            ParcelasPrazo--;
            return true;
        }
        if (Forma != FormaPagamento.CartaoCredito || Parcelas <= 1) return false;
        Parcelas--;
        return true;
    }

    /// <summary>Lança a parte da forma escolhida. Devolve o motivo de não poder, ou nulo se lançou.</summary>
    public string? Lancar()
    {
        if (FaltaCentavos <= 0) return "O valor da venda já está todo lançado: tecle Enter para finalizar.";
        if (JaLancada(Forma)) return $"{SelecaoPagamento.Nome(Forma)} já foi lançado. Remova a parte antes ou escolha outra forma.";
        if (Forma == FormaPagamento.APrazo && ClienteId is null)
            return "A parte a prazo precisa de um cliente: escolha o cliente da venda no painel da direita antes de dividir.";

        if (ValorCentavos is not long valor || valor <= 0) return "Informe o valor desta parte. Exemplo: 50,00";
        if (valor > FaltaCentavos) return $"Esse valor passa do que falta ({Dinheiro.Formatar(FaltaCentavos)}).";

        long? recebido = null;
        if (Forma == FormaPagamento.Dinheiro)
        {
            if (string.IsNullOrWhiteSpace(RecebidoTexto)) recebido = valor;
            else if (RecebidoCentavos is long r) recebido = r;
            else return "O valor recebido em dinheiro não é válido. Exemplo: 50,00";
            if (recebido < valor) return $"O dinheiro recebido ({Dinheiro.Formatar(recebido.Value)}) é menor que a parte ({Dinheiro.Formatar(valor)}).";
        }

        _partes.Add(new ParteDoPagamento(Forma, valor, Forma == FormaPagamento.CartaoCredito ? Parcelas : 1, recebido));
        if (Forma == FormaPagamento.APrazo) _parcelasPrazoDaParte = ParcelasPrazo;
        Recomecar();
        return null;
    }

    /// <summary>Tira uma parte lançada (o valor volta para "falta").</summary>
    public bool Remover(int indice)
    {
        if (indice < 0 || indice >= _partes.Count) return false;
        _partes.RemoveAt(indice);
        Recomecar();
        return true;
    }

    /// <summary>Depois de lançar ou remover: o valor sugerido é o que falta e a forma vai para a primeira ainda livre.</summary>
    private void Recomecar()
    {
        Parcelas = 1;
        ParcelasPrazo = 1;
        ValorTexto = Dinheiro.FormatarParaEdicao(Math.Max(0, FaltaCentavos));
        RecebidoTexto = "";
        if (JaLancada(Forma)) Trocar(+1);
    }

    public string? Validar()
    {
        if (_partes.Count < 2) return "Lance pelo menos duas formas de pagamento (ou volte e pague de uma forma só).";
        if (FaltaCentavos > 0) return $"Faltam {Dinheiro.Formatar(FaltaCentavos)} para fechar a venda.";
        return null;
    }

    /// <summary>Monta o pedido que o VendaService espera (com as partes).</summary>
    public PedidoVenda ParaPedido(Carrinho carrinho, DescontoResolvido desconto) => new(
        carrinho.ParaPedido(),
        desconto.Centavos,
        _partes.OrderByDescending(p => p.ValorCentavos).First().Forma,
        null,
        carrinho.Tabela,
        desconto.Percentual,
        1,
        ClienteId,
        Partes: _partes.ToList(),
        ParcelasPrazo: ParcelasPrazoLancadas);
}
