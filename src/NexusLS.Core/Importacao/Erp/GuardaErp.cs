#if !ANDROID
using NexusLS.Core.Services;
#endif

namespace NexusLS.Core.Importacao.Erp;

/// <summary>
/// Trava de segurança do Firebase do ERP PDV Life (projeto de produção da loja). O Nexus só LÊ esse projeto
/// (<see cref="FirestoreErpFonte"/>). Os destinos de gravação do Nexus (catálogo online, nuvem operacional, vitrine e
/// fotos) se recusam a apontar para ele, para que uma configuração errada nunca grave nada na base real da loja.
/// A gravação no formato do ERP está especificada em docs/FIREBASE_MESMO_BANCO_DO_ERP.md e fica desligada
/// (<see cref="ConfiguracaoErp.GravacaoAtivada"/> = falso por padrão).
/// </summary>
public static class GuardaErp
{
    /// <summary>Projeto Firebase de produção do ERP PDV Life.</summary>
    public const string ProjetoDoErp = "pdv---lifesurf";

    /// <summary>Empresa padrão do ERP da loja.</summary>
    public const string EmpresaPadrao = "lifesurf-principal";

    /// <summary>Web API Key do projeto do ERP (pública por natureza; o instalador grava a mesma no erp.json).</summary>
    public const string ChaveApiPadrao = "AIzaSyA6L0L-aPIe6SxqjRz-lWZPdv1bcRJD3zg";

#if !ANDROID
    /// <summary>Completa o que estiver vazio com os dados do ERP da loja, para o usuário só precisar de e-mail e senha.</summary>
    public static void CompletarComPadrao(ConfiguracaoErp c)
    {
        if (string.IsNullOrWhiteSpace(c.ProjectId)) c.ProjectId = ProjetoDoErp;
        if (string.IsNullOrWhiteSpace(c.ApiKey)) c.ApiKey = ChaveApiPadrao;
        if (string.IsNullOrWhiteSpace(c.EmpresaId)) c.EmpresaId = EmpresaPadrao;
    }
#endif

    public static bool EhProjetoDoErp(string? projectId) =>
        string.Equals((projectId ?? "").Trim(), ProjetoDoErp, StringComparison.OrdinalIgnoreCase);

    /// <summary>O bucket padrão do Storage do ERP começa pelo id do projeto (<c>pdv---lifesurf.firebasestorage.app</c>).</summary>
    public static bool EhBucketDoErp(string? bucket)
    {
        var b = (bucket ?? "").Trim();
        return b.StartsWith(ProjetoDoErp + ".", StringComparison.OrdinalIgnoreCase)
            || b.StartsWith(ProjetoDoErp + "/", StringComparison.OrdinalIgnoreCase)
            || string.Equals(b, ProjetoDoErp, StringComparison.OrdinalIgnoreCase);
    }

    public const string MensagemSomenteLeitura =
        "Este é o banco do ERP PDV Life (somente leitura no Nexus). Para importar do ERP use a seção \"ERP PDV Life\"; " +
        "o catálogo online e a nuvem operacional precisam de outro projeto Firebase.";

#if !ANDROID
    /// <summary>Falha (regra de negócio) se o projeto for o do ERP. Usada ao salvar configurações.</summary>
    public static void ExigirNaoSerOErp(string? projectId)
    {
        if (EhProjetoDoErp(projectId)) throw new RegraDeNegocioException(MensagemSomenteLeitura);
    }
#endif
}
