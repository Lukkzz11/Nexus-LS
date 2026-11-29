using NexusLS.Core.Services;
using NexusLS.Core.Sincronizacao.Firebase;

namespace NexusLS.Core.Backup;

/// <summary>
/// A senha que protege os backups, guardada neste computador de forma protegida pelo Windows para o backup automático
/// não precisar perguntar nada. Em outro computador (ou Windows reinstalado) é a pessoa que digita a senha.
/// </summary>
public class SenhaDosBackups
{
    private readonly string _arquivo;
    private readonly IProtetorSegredo _protetor;

    public SenhaDosBackups(string arquivo, IProtetorSegredo protetor)
    {
        _arquivo = arquivo;
        _protetor = protetor;
    }

    public static string CaminhoPadrao() => Path.Combine(
        NexusLS.Core.Data.PastasDoUsuario.LocalAppData, "NexusLS", "backup-senha.dat");

    public bool Ligada => File.Exists(_arquivo);

    public void Definir(string senha)
    {
        if (string.IsNullOrEmpty(senha) || senha.Length < PacoteCompleto.MinimoSenha)
            throw new RegraDeNegocioException($"A senha do backup precisa ter pelo menos {PacoteCompleto.MinimoSenha} caracteres.");
        Directory.CreateDirectory(Path.GetDirectoryName(_arquivo)!);
        File.WriteAllText(_arquivo, _protetor.Proteger(senha));
    }

    public void Desligar() => File.Delete(_arquivo);

    /// <summary>Nulo = backups sem senha. Se há senha mas o Windows não a abre, é erro: nunca grava sem proteção calado.</summary>
    public string? Obter()
    {
        if (!Ligada) return null;
        return _protetor.Desproteger(File.ReadAllText(_arquivo))
            ?? throw new RegraDeNegocioException("A senha dos backups precisa ser digitada de novo neste computador (Configurações > Backup > Definir senha).");
    }
}
