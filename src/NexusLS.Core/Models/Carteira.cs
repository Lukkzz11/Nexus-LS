namespace NexusLS.Core.Models;

/// <summary>Cartão de crédito da loja (aparece como cartãozinho na Carteira). A fatura é a soma das compras do ciclo atual.</summary>
public class CartaoCredito
{
    public int Id { get; set; }
    public string Nome { get; set; } = "";
    public string? Bandeira { get; set; }
    /// <summary>Últimos 4 dígitos.</summary>
    public string? Final { get; set; }
    /// <summary>Cor do cartão (#RRGGBB).</summary>
    public string Cor { get; set; } = "#6D28D9";
    public long LimiteCentavos { get; set; }
    public int DiaFechamento { get; set; } = 1;
    public int DiaVencimento { get; set; } = 10;
    public bool Ativo { get; set; } = true;
    /// <summary>Número completo, validade e nome impresso, SEMPRE criptografados (DPAPI do Windows: só este usuário, neste PC, lê). O código de segurança (CVV) nunca é guardado.</summary>
    public string? DadosProtegidos { get; set; }
}

/// <summary>Uma compra feita no cartão de crédito (entra na fatura do ciclo).</summary>
public class CompraCartao
{
    public int Id { get; set; }
    public int CartaoId { get; set; }
    public DateTime Data { get; set; }
    public long ValorCentavos { get; set; }
    public string Descricao { get; set; } = "";
    /// <summary>Quando a fatura foi paga (a compra sai da fatura aberta).</summary>
    public DateTime? PagaEm { get; set; }
}

/// <summary>Meta de vendas do mês: da loja inteira ("Loja") ou de um vendedor (o nome dele).</summary>
public class CarteiraMeta
{
    public int Id { get; set; }
    public string Escopo { get; set; } = "Loja";
    public long MetaCentavos { get; set; }
}

/// <summary>Despesa que se repete todo mês (aluguel, internet…). Com "lançar sozinho" vira conta a pagar no começo do mês.</summary>
public class DespesaFixa
{
    public int Id { get; set; }
    public string Nome { get; set; } = "";
    public long ValorCentavos { get; set; }
    /// <summary>Dia do vencimento (1 a 28).</summary>
    public int Dia { get; set; } = 5;
    public string? Categoria { get; set; }
    public bool Ativa { get; set; } = true;
    public bool LancarSozinho { get; set; } = true;
    /// <summary>Último mês em que virou conta a pagar ("2026-12"), para não lançar duas vezes.</summary>
    public string? UltimoMes { get; set; }
}
