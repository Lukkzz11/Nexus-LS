namespace NexusLS.Core.Data;

/// <summary>
/// De onde saem as pastas do usuário que o Nexus usa (banco, configurações, logs, backups, documentos).
/// Todo o programa passa por aqui para que os testes possam apontar tudo para uma pasta temporária e
/// nunca tocar nos dados reais da loja.
/// </summary>
public static class PastasDoUsuario
{
    /// <summary>Só os testes preenchem. Não há variável de ambiente nem opção de linha de comando.</summary>
    public static string? RaizSubstituta { get; set; }

    public static string LocalAppData => Resolver(Environment.SpecialFolder.LocalApplicationData, "Local");

    public static string Documentos => Resolver(Environment.SpecialFolder.MyDocuments, "Documentos");

    private static string Resolver(Environment.SpecialFolder pasta, string substituta) =>
        RaizSubstituta is null ? Environment.GetFolderPath(pasta) : Path.Combine(RaizSubstituta, substituta);
}
