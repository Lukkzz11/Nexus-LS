namespace NexusLS.Core.Sincronizacao.Operacional;

public sealed partial record DadosDePareamento
{
    public static string Montar(ConfiguracaoOperacional c)
    {
        if (!c.EstaCompleta) throw new InvalidOperationException("Configure a nuvem operacional antes de parear o celular.");
        return Montar(c.ProjectId, c.ApiKey, c.LojaId);
    }
}
