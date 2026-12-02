namespace NexusLS.Core.Sincronizacao.Operacional;

public sealed partial record DadosDePareamento
{
    /// <summary>Pareamento com o Firebase do ERP (o mesmo do PDV Life): o celular só LÊ. O "código da loja" leva a empresa do ERP.</summary>
    public static string Montar(NexusLS.Core.Importacao.Erp.ConfiguracaoErp c)
    {
        if (!c.EstaCompleta) throw new InvalidOperationException("Configure a conexão com o ERP antes de parear o celular.");
        return Montar(c.ProjectId, c.ApiKey, c.EmpresaId);
    }

    public static string Montar(ConfiguracaoOperacional c)
    {
        if (!c.EstaCompleta) throw new InvalidOperationException("Configure a nuvem operacional antes de parear o celular.");
        return Montar(c.ProjectId, c.ApiKey, c.LojaId);
    }
}
