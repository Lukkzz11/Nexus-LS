namespace NexusLS.Core.Etiquetas;

/// <summary>Reconhece as "impressoras" do Windows que não põem nada no papel (só geram arquivo ou mandam para outro lugar).</summary>
public static class ImpressoraVirtual
{
    private static readonly string[] Marcas = { "PDF", "XPS", "OneNote", "Fax", "AnyDesk" };

    public static bool EhVirtual(string? nome) =>
        !string.IsNullOrWhiteSpace(nome) && Marcas.Any(m => nome.Contains(m, StringComparison.OrdinalIgnoreCase));
}
