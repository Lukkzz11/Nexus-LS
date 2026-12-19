namespace NexusLS.Core.Models;

/// <summary>Um documento guardado em Gestão › Comprovantes (PDF, foto de nota, boleto, contrato…), numa pasta/categoria.</summary>
public class Comprovante
{
    public int Id { get; set; }
    public string Nome { get; set; } = "";
    /// <summary>Nome da pasta: Pagamentos, Notas fiscais, Boletos… ou uma pasta criada pelo dono.</summary>
    public string Categoria { get; set; } = "Outros";
    public DateTime Data { get; set; } = DateTime.Today;
    public long? ValorCentavos { get; set; }
    /// <summary>A que o comprovante se liga: Conta a pagar, Compra, Fornecedor, Funcionário, Venda, Cliente (ou vazio).</summary>
    public string? LigadoTipo { get; set; }
    /// <summary>Texto livre do que foi ligado (ex.: "Compra 142", "Rogério").</summary>
    public string? LigadoTexto { get; set; }
    public string? Observacao { get; set; }
    public string ArquivoNome { get; set; } = "";
    public long Tamanho { get; set; }
    public byte[] Conteudo { get; set; } = Array.Empty<byte>();
    public DateTime CriadoEm { get; set; } = DateTime.Now;

    public string Extensao => string.IsNullOrEmpty(System.IO.Path.GetExtension(ArquivoNome)) ? "ARQ" : System.IO.Path.GetExtension(ArquivoNome).TrimStart('.').ToUpperInvariant();
}

/// <summary>Pasta de comprovantes criada pelo dono (além das que já vêm prontas).</summary>
public class ComprovantePasta
{
    public int Id { get; set; }
    public string Nome { get; set; } = "";
}
