namespace NexusLS.Movel.Celular;

/// <summary>
/// Liga o modo "Nexus do PC no celular" (docs/NEXUS_MOBILE.md seção 24). Com isto, o servidor aceita só
/// sessão aberta pelo QR (sem PIN) e mapeia as rotas novas. Sem isto, é o NexusMovel.exe de sempre (PIN).
/// </summary>
public sealed class OpcoesCelular
{
    public OpcoesCelular(IOrigemDaPessoa origem, CodigosDeEntrada? codigos = null, SessoesCelular? sessoes = null)
    {
        Origem = origem;
        Codigos = codigos ?? new CodigosDeEntrada();
        Sessoes = sessoes ?? new SessoesCelular();
    }

    public IOrigemDaPessoa Origem { get; }
    public CodigosDeEntrada Codigos { get; }
    public SessoesCelular Sessoes { get; }

    /// <summary>Impressora e desligamento do computador; null no NexusMovel.exe e em testes que não usam.</summary>
    public IPcDaLoja? Pc { get; set; }
}
