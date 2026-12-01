using NexusLS.Core.Diagnostico;

namespace NexusLS.Core.Backup;

/// <summary>
/// Junta o <see cref="BackupService"/> com as preferências: faz o backup na pasta escolhida, aplica o limite de
/// arquivos e anota o horário do último backup. Também decide se já está na hora do backup automático.
/// </summary>
public class GestorBackup
{
    private readonly BackupService _servico;
    private readonly ConfiguracaoBackupStore _store;
    private readonly Func<DateTime> _agora;

    public GestorBackup(BackupService servico, ConfiguracaoBackupStore store, Func<DateTime>? agora = null)
    {
        _servico = servico;
        _store = store;
        _agora = agora ?? (() => DateTime.Now);
    }

    public BackupService Servico => _servico;

    public ConfiguracaoBackup Configuracao => _store.Carregar();

    public void SalvarConfiguracao(ConfiguracaoBackup nova)
    {
        // O horário do último backup pertence ao gestor, não ao formulário: não pode ser apagado ao salvar a tela.
        var atual = _store.Carregar();
        nova.UltimoBackup = atual.UltimoBackup;
        nova.FalhaEnvioDrive = nova.EnviarAoDrive ? atual.FalhaEnvioDrive : "";
        // Trocou (ou desligou) a segunda pasta: o aviso era sobre a antiga.
        nova.FalhaSegundaCopia = string.Equals(nova.SegundaPasta, atual.SegundaPasta, StringComparison.OrdinalIgnoreCase)
            ? atual.FalhaSegundaCopia
            : "";
        _store.Salvar(nova);
    }

    /// <summary>Faz um backup agora. Manual e automático contam como "último backup"; os de segurança não.</summary>
    public async Task<InfoBackup> FazerAsync(MotivoBackup motivo)
    {
        var config = _store.Carregar();
        var momento = _agora();
        var info = await _servico.FazerAsync(config.Pasta, motivo, config.Manter, momento).ConfigureAwait(false);
        if (motivo is MotivoBackup.Manual or MotivoBackup.Automatico)
        {
            config.UltimoBackup = momento;
            config.FalhaSegundaCopia = await Task.Run(() => CopiarParaSegundaPasta(info, config)).ConfigureAwait(false);
            _store.Salvar(config);
        }
        return info;
    }

    /// <summary>
    /// Copia o backup (e o zip dos anexos) para a segunda pasta e aplica lá o mesmo limite de arquivos. A falha
    /// não derruba o backup principal: volta como texto, para a tela avisar. Vazio = deu certo ou está desligada.
    /// </summary>
    private string CopiarParaSegundaPasta(InfoBackup info, ConfiguracaoBackup config)
    {
        if (string.IsNullOrWhiteSpace(config.SegundaPasta)) return "";
        try
        {
            Directory.CreateDirectory(config.SegundaPasta);
            var destino = Path.Combine(config.SegundaPasta, Path.GetFileName(info.Caminho));
            var anexos = BackupService.CaminhoAnexosDoBackup(info.Caminho);
            if (File.Exists(anexos)) Copiar(anexos, BackupService.CaminhoAnexosDoBackup(destino));
            Copiar(info.Caminho, destino);
            _servico.AplicarRetencao(config.SegundaPasta, config.Manter);
            return "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            RegistroDeLog.Falha("fazer a segunda cópia do backup", ex);
            return ex.Message;
        }
    }

    /// <summary>Copia com nome temporário: pen drive retirado no meio não deixa um backup pela metade.</summary>
    private static void Copiar(string origem, string destino)
    {
        var tmp = destino + ".tmp";
        try
        {
            File.Copy(origem, tmp, overwrite: true);
            if (new FileInfo(tmp).Length != new FileInfo(origem).Length)
                throw new IOException("A cópia saiu incompleta.");
            File.Move(tmp, destino, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    /// <summary>Guarda o resultado do envio ao Google Drive (null = deu certo), para o Início avisar.</summary>
    public void AnotarEnvioDrive(string? falha)
    {
        var config = _store.Carregar();
        if (config.FalhaEnvioDrive == (falha ?? "")) return;
        config.FalhaEnvioDrive = falha ?? "";
        _store.Salvar(config);
    }

    /// <summary>Está na hora do backup automático (e ele está ligado)?</summary>
    public bool EstaNaHora() =>
        RegrasBackup.Devido(_store.Carregar().UltimoBackup, _agora(), _store.Carregar().IntervaloHoras);

    /// <summary>Faz o backup automático se estiver na hora. Devolve o backup feito, ou null se não era a hora.</summary>
    public async Task<InfoBackup?> FazerSeEstiverNaHoraAsync() =>
        EstaNaHora() ? await FazerAsync(MotivoBackup.Automatico).ConfigureAwait(false) : null;
}
