namespace NexusLS.Core.Models;

/// <summary>
/// Uma anotação no caderno do cliente ("pegou as peças", "ficou de buscar sexta"): texto, quem anotou, quando e, se for o caso,
/// a venda a que se refere. Só se acrescenta; não se edita.
/// </summary>
public class AnotacaoCliente : EntidadeSincronizavel
{
    public int Id { get; set; }
    public int ClienteId { get; set; }
    public Cliente? Cliente { get; set; }
    public string Texto { get; set; } = string.Empty;
    public string? Operador { get; set; }
    public DateTime CriadoEm { get; set; }

    /// <summary>Venda a que a anotação se refere (opcional).</summary>
    public int? VendaId { get; set; }
}
