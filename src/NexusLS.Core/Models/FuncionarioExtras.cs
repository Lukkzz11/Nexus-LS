namespace NexusLS.Core.Models;

/// <summary>Como o funcionário é pago (uma linha por funcionário). Tudo opcional; o salário combinado fica na ficha.</summary>
public class FuncionarioPagamento
{
    public int Id { get; set; }
    public int FuncionarioId { get; set; }

    /// <summary>Mensal, Quinzenal ou Semanal.</summary>
    public string Frequencia { get; set; } = "Mensal";

    /// <summary>Salário fixo, Fixo + comissão, Só comissão ou Por hora.</summary>
    public string Tipo { get; set; } = "Fixo + comissão";

    /// <summary>Texto livre: "5" (mensal) ou "5 e 20" (quinzenal).</summary>
    public string? DiaPagamento { get; set; }

    public long ValeTransporteCentavos { get; set; }
    public long ValeAlimentacaoCentavos { get; set; }
    public long MetaMensalCentavos { get; set; }
    public long BonusMetaCentavos { get; set; }

    /// <summary>Pix, Transferência ou Dinheiro.</summary>
    public string FormaRecebimento { get; set; } = "Pix";
    public string? ChavePix { get; set; }
}

public enum TipoLancamentoFuncionario
{
    Vale = 1,
    Bonus = 2,
    Desconto = 3,
    Pagamento = 4
}

/// <summary>Vale, bônus, falta/desconto ou um pagamento já feito ao funcionário.</summary>
public class FuncionarioLancamento
{
    public int Id { get; set; }
    public int FuncionarioId { get; set; }
    public TipoLancamentoFuncionario Tipo { get; set; }
    public DateTime Data { get; set; }
    public long ValorCentavos { get; set; }
    public string? Motivo { get; set; }

    /// <summary>Texto do período a que se refere (ex.: "Dezembro/2026" ou "2ª quinzena"). Só para exibir.</summary>
    public string? Periodo { get; set; }

    public bool EhCredito => Tipo == TipoLancamentoFuncionario.Bonus;
}

/// <summary>Arquivo guardado na ficha do funcionário (folha assinada, contrato, documento...). Fica no banco, então entra no backup.</summary>
public class FuncionarioArquivo
{
    public int Id { get; set; }
    public int FuncionarioId { get; set; }
    public string Nome { get; set; } = "";

    /// <summary>Folha de pagamento, Contrato, Documento pessoal, Atestado, Comprovante ou Outro.</summary>
    public string Tipo { get; set; } = "Outro";
    public DateTime Data { get; set; }
    public long Tamanho { get; set; }
    public byte[] Conteudo { get; set; } = Array.Empty<byte>();

    public string Extensao => System.IO.Path.GetExtension(Nome).TrimStart('.').ToUpperInvariant();
    public string TamanhoTexto => Tamanho >= 1_000_000 ? $"{Tamanho / 1_000_000d:0.0} MB" : $"{Math.Max(1, Tamanho / 1000)} KB";
}
