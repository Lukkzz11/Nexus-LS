namespace NexusLS.Android.Dados;

public sealed record ItemCarrinho(
    ProdutoMobile Produto,
    string Tamanho,
    int Quantidade,
    decimal PrecoUnitario,
    decimal? TotalEditado = null)
{
    public decimal Subtotal => TotalEditado.HasValue
        ? Math.Round(TotalEditado.Value, 2, MidpointRounding.AwayFromZero)
        : Math.Round(PrecoUnitario * Quantidade, 2, MidpointRounding.AwayFromZero);

    public string NomeExibicao =>
        string.IsNullOrWhiteSpace(Tamanho) || Tamanho == "U"
            ? Produto.Nome
            : $"{Produto.Nome} · {Tamanho}";
}

public sealed record PartePagamento(
    string Forma,
    decimal ValorBase,
    int Parcelas = 1,
    decimal ValorRecebido = 0m);

public sealed record ResumoCalculoVenda(
    decimal Subtotal,
    decimal Desconto,
    decimal BaseAposDesconto,
    decimal Acrescimo,
    decimal Total,
    decimal TaxaPercentual,
    int Parcelas,
    decimal ValorEntregue,
    decimal Troco,
    string FormaPrincipal,
    bool EhDividida,
    List<PartePagamento> Partes,
    string? ErroValidacao);

/// <summary>
/// Regras de cálculo da venda idênticas às do Nexus do PC (VendaService / TaxasCartao / SelecaoPagamentoDividido).
/// Sempre em decimal arredondado ao centavo com MidpointRounding.AwayFromZero.
/// </summary>
public static class CalculadoraVenda
{
    public static decimal TaxaCredito(int parcelas) => parcelas switch
    {
        1 => 5m,
        2 => 7m,
        3 => 9m,
        4 => 10m,
        _ => throw new ArgumentOutOfRangeException(nameof(parcelas), "Crédito aceita de 1x a 4x.")
    };

    public static decimal CalcularAcrescimoCredito(decimal baseValor, int parcelas)
    {
        if (baseValor <= 0m) return 0m;
        var taxa = TaxaCredito(parcelas);
        return Math.Round(baseValor * taxa / 100m, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal CalcularDesconto(decimal subtotal, decimal valorInformado, bool percentual)
    {
        if (subtotal <= 0m || valorInformado <= 0m) return 0m;
        var desc = percentual
            ? Math.Round(subtotal * valorInformado / 100m, 2, MidpointRounding.AwayFromZero)
            : Math.Round(valorInformado, 2, MidpointRounding.AwayFromZero);
        return Math.Clamp(desc, 0m, subtotal);
    }

    public static ResumoCalculoVenda CalcularUnica(
        IReadOnlyList<ItemCarrinho> itens,
        decimal valorDesconto,
        bool descontoPercentual,
        string forma,
        int parcelasCredito,
        decimal valorRecebidoDinheiro,
        int parcelasPrazo = 1,
        ClienteMobile? cliente = null)
    {
        var subtotal = itens.Sum(i => i.Subtotal);
        if (subtotal <= 0m)
            return new(0, 0, 0, 0, 0, 0, 1, 0, 0, forma, false, [], "Adicione pelo menos um produto ao carrinho.");

        if (valorDesconto < 0m)
            return new(subtotal, 0, subtotal, 0, subtotal, 0, 1, 0, 0, forma, false, [], "O desconto não pode ser negativo.");

        if (descontoPercentual && valorDesconto > 100m)
            return new(subtotal, 0, subtotal, 0, subtotal, 0, 1, 0, 0, forma, false, [], "O desconto em % não pode passar de 100%.");

        if (!descontoPercentual && valorDesconto > subtotal)
            return new(subtotal, 0, subtotal, 0, subtotal, 0, 1, 0, 0, forma, false, [], "O desconto não pode ser maior que o subtotal.");

        var desconto = CalcularDesconto(subtotal, valorDesconto, descontoPercentual);
        var baseValor = Math.Max(0m, subtotal - desconto);

        decimal acrescimo = 0m;
        decimal taxa = 0m;
        int parcelas = 1;
        string? erro = null;

        if (forma == "Cartão crédito")
        {
            if (parcelasCredito < 1 || parcelasCredito > 4)
                return new(subtotal, desconto, baseValor, 0, baseValor, 0, 1, 0, 0, forma, false, [], "Cartão de crédito aceita de 1x a 4x.");
            parcelas = parcelasCredito;
            taxa = TaxaCredito(parcelas);
            acrescimo = CalcularAcrescimoCredito(baseValor, parcelas);
        }
        else if (forma == "A prazo")
        {
            if (parcelasPrazo < 1 || parcelasPrazo > 12)
                erro = "Crediário a prazo aceita de 1x a 12x.";
            else if (cliente is null || string.IsNullOrWhiteSpace(cliente.Id))
                erro = "Venda a prazo exige escolher ou cadastrar um cliente.";
            else if (cliente.LimiteCredito > 0m && cliente.SaldoDevedor + baseValor > cliente.LimiteCredito)
                erro = $"Limite de crédito excedido! Disponível: {DadosLocais.FormatarMoeda(Math.Max(0m, cliente.LimiteCredito - cliente.SaldoDevedor))}.";
            parcelas = Math.Clamp(parcelasPrazo, 1, 12);
        }

        var total = Math.Round(baseValor + acrescimo, 2, MidpointRounding.AwayFromZero);

        decimal entregue = total;
        decimal troco = 0m;

        if (forma == "Dinheiro")
        {
            if (valorRecebidoDinheiro <= 0m)
            {
                entregue = 0m;
                erro = "Informe o valor recebido em dinheiro.";
            }
            else if (valorRecebidoDinheiro < total)
            {
                entregue = valorRecebidoDinheiro;
                erro = $"Valor recebido ({DadosLocais.FormatarMoeda(valorRecebidoDinheiro)}) é menor que o total ({DadosLocais.FormatarMoeda(total)}).";
            }
            else
            {
                entregue = Math.Round(valorRecebidoDinheiro, 2, MidpointRounding.AwayFromZero);
                troco = Math.Round(entregue - total, 2, MidpointRounding.AwayFromZero);
            }
        }

        var parte = new PartePagamento(forma, baseValor, parcelas, entregue);
        return new(subtotal, desconto, baseValor, acrescimo, total, taxa, parcelas, entregue, troco, forma, false, [parte], erro);
    }

    public static ResumoCalculoVenda CalcularDividida(
        IReadOnlyList<ItemCarrinho> itens,
        decimal valorDesconto,
        bool descontoPercentual,
        List<PartePagamento> partes,
        ClienteMobile? cliente = null)
    {
        var subtotal = itens.Sum(i => i.Subtotal);
        if (subtotal <= 0m)
            return new(0, 0, 0, 0, 0, 0, 1, 0, 0, "Pix", true, partes, "Adicione pelo menos um produto ao carrinho.");

        var desconto = CalcularDesconto(subtotal, valorDesconto, descontoPercentual);
        var baseValor = Math.Max(0m, subtotal - desconto);

        if (partes.Count < 2 || partes.Count > 4)
            return new(subtotal, desconto, baseValor, 0, baseValor, 0, 1, 0, 0, "Pix", true, partes, "Pagamento dividido precisa de 2 a 4 formas.");

        if (partes.Any(p => p.Forma is "Cheque" or "Vale-troca"))
            return new(subtotal, desconto, baseValor, 0, baseValor, 0, 1, 0, 0, partes[0].Forma, true, partes, "Cheque e Vale-troca não podem ser misturados no pagamento dividido.");

        if (partes.Select(p => p.Forma).Distinct().Count() != partes.Count)
            return new(subtotal, desconto, baseValor, 0, baseValor, 0, 1, 0, 0, partes[0].Forma, true, partes, "Use formas de pagamento diferentes em cada parte.");

        if (partes.Any(p => p.ValorBase <= 0m))
            return new(subtotal, desconto, baseValor, 0, baseValor, 0, 1, 0, 0, partes[0].Forma, true, partes, "Cada parte do pagamento deve ser maior que zero.");

        var somaPartes = Math.Round(partes.Sum(p => p.ValorBase), 2, MidpointRounding.AwayFromZero);
        if (Math.Abs(somaPartes - baseValor) > 0.01m)
            return new(subtotal, desconto, baseValor, 0, baseValor, 0, 1, 0, 0, partes[0].Forma, true, partes,
                $"A soma das partes ({DadosLocais.FormatarMoeda(somaPartes)}) deve ser igual a {DadosLocais.FormatarMoeda(baseValor)}.");

        decimal acrescimo = 0m;
        decimal taxa = 0m;
        int parcelas = 1;
        decimal entregue = 0m;
        decimal troco = 0m;
        string? erro = null;

        foreach (var p in partes)
        {
            if (p.Forma == "Cartão crédito")
            {
                if (p.Parcelas < 1 || p.Parcelas > 4)
                {
                    erro = "Cartão de crédito aceita de 1x a 4x.";
                }
                else
                {
                    parcelas = p.Parcelas;
                    taxa = TaxaCredito(parcelas);
                    acrescimo = CalcularAcrescimoCredito(p.ValorBase, parcelas);
                }
            }
            else if (p.Forma == "A prazo")
            {
                if (cliente is null || string.IsNullOrWhiteSpace(cliente.Id))
                    erro = "Parte a prazo exige escolher ou cadastrar um cliente.";
                else if (cliente.LimiteCredito > 0m && cliente.SaldoDevedor + p.ValorBase > cliente.LimiteCredito)
                    erro = $"Limite de crédito excedido! Disponível: {DadosLocais.FormatarMoeda(Math.Max(0m, cliente.LimiteCredito - cliente.SaldoDevedor))}.";
            }
            else if (p.Forma == "Dinheiro")
            {
                var rec = p.ValorRecebido > 0m ? p.ValorRecebido : p.ValorBase;
                if (rec < p.ValorBase)
                    erro = $"Valor recebido em dinheiro ({DadosLocais.FormatarMoeda(rec)}) é menor que a parte ({DadosLocais.FormatarMoeda(p.ValorBase)}).";
                else
                {
                    entregue = Math.Round(rec, 2, MidpointRounding.AwayFromZero);
                    troco = Math.Round(entregue - p.ValorBase, 2, MidpointRounding.AwayFromZero);
                }
            }
        }

        var total = Math.Round(baseValor + acrescimo, 2, MidpointRounding.AwayFromZero);
        if (entregue <= 0m) entregue = total;
        var principal = partes.OrderByDescending(p => p.ValorBase).First().Forma;

        return new(subtotal, desconto, baseValor, acrescimo, total, taxa, parcelas, entregue, troco, principal, true, partes, erro);
    }
}
