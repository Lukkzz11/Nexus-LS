namespace NexusLS.Core.Models;

public enum SituacaoDefeito
{
    /// <summary>Separada na loja, esperando decidir o que fazer.</summary>
    Aguardando = 0,
    /// <summary>Consertada: voltou para o estoque de venda.</summary>
    Consertada = 1,
    Descartada = 2,
    DevolvidaAoFornecedor = 3,
    /// <summary>A troca que a trouxe foi cancelada.</summary>
    Cancelada = 4
}

/// <summary>
/// Peça que voltou numa troca com defeito. Não vai para o estoque de venda: fica nesta lista, com a descrição do
/// problema, até alguém decidir o destino. A etiqueta impressa leva o código <c>DEF{Id}</c>.
/// Fica só neste computador (não sincroniza), como os orçamentos.
/// </summary>
public class PecaDefeito
{
    public int Id { get; set; }
    public int DevolucaoId { get; set; }
    public int VendaId { get; set; }
    public int ProdutoId { get; set; }
    public string NomeProduto { get; set; } = string.Empty;
    public string Tamanho { get; set; } = Tamanhos.SemTamanho;
    public int Quantidade { get; set; }

    /// <summary>O que está com defeito.</summary>
    public string Defeito { get; set; } = string.Empty;

    /// <summary>A peça saiu do estoque na venda, então pode voltar a ele se for consertada.</summary>
    public bool PodeVoltarAoEstoque { get; set; }

    public DateTime CriadoEm { get; set; }
    public string? Operador { get; set; }

    public SituacaoDefeito Situacao { get; set; }
    public DateTime? ResolvidoEm { get; set; }
    public string? ResolvidoPor { get; set; }
}
