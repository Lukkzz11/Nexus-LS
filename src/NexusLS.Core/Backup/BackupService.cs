using NexusLS.Core.Diagnostico;
using System.IO.Compression;
using Microsoft.Data.Sqlite;
using NexusLS.Core.Services;

namespace NexusLS.Core.Backup;

/// <summary>
/// Copia e restaura o banco SQLite com segurança, mesmo com o programa aberto.
/// Copiar o arquivo .db "no braço" NÃO serve: com o modo WAL parte dos dados fica no arquivo -wal e a cópia sai
/// incompleta. Aqui se usa a API de backup do próprio SQLite, que entrega uma cópia coerente.
/// </summary>
public class BackupService
{
    private readonly string _caminhoBanco;
    private readonly string _pastaAnexos;

    /// <summary>Sufixo do arquivo com os anexos de um backup: "nexus_..._manual.db" ganha "nexus_..._manual.db.anexos.zip".</summary>
    public const string SufixoAnexos = ".anexos.zip";

    /// <summary>Começo dos arquivos de backup protegidos por senha (o banco e o zip de anexos).</summary>
    private static readonly byte[] MagiaComSenha = "NXBD1"u8.ToArray();

    /// <summary>Senha dos backups; nulo (ou devolvendo nulo) = gravar sem senha.</summary>
    public Func<string?>? Senha { get; set; }

    /// <param name="pastaAnexos">Pasta dos anexos dos lançamentos. Nulo = a pasta "anexos" ao lado do banco.</param>
    public BackupService(string caminhoBanco, string? pastaAnexos = null)
    {
        _caminhoBanco = caminhoBanco;
        _pastaAnexos = pastaAnexos ?? AnexoService.PastaPadrao(caminhoBanco);
    }

    /// <summary>O arquivo (zip) dos anexos que acompanha um backup do banco.</summary>
    public static string CaminhoAnexosDoBackup(string arquivoBackup) => arquivoBackup + SufixoAnexos;

    /// <summary>
    /// Faz um backup na pasta. Passo a passo: copia para um arquivo .tmp, confere a integridade da CÓPIA
    /// e só então dá o nome final. Backup que falha na conferência é descartado e o erro aparece.
    /// </summary>
    public Task<InfoBackup> FazerAsync(string pasta, MotivoBackup motivo, int manter = 0, DateTime? agora = null) =>
        Task.Run(() => Fazer(pasta, motivo, manter, agora));

    public InfoBackup Fazer(string pasta, MotivoBackup motivo, int manter = 0, DateTime? agora = null)
    {
        var momento = agora ?? DateTime.Now;
        if (!File.Exists(_caminhoBanco))
            throw new RegraDeNegocioException("Ainda não existe banco de dados para copiar.");
        if (string.IsNullOrWhiteSpace(pasta))
            throw new RegraDeNegocioException("Escolha a pasta dos backups.");

        var senha = Senha?.Invoke();
        return Fazer(pasta, motivo, manter, momento, senha);
    }

    private InfoBackup Fazer(string pasta, MotivoBackup motivo, int manter, DateTime momento, string? senha)
    {
        var destino = ProximoNomeLivre(pasta, momento, motivo);
        var tmp = destino + ".tmp";
        var zipTmp = CaminhoAnexosDoBackup(destino) + ".tmp";
        // Com senha, a cópia aberta nunca passa pela pasta dos backups (que pode ser um pen drive ou uma pasta na nuvem).
        var base_ = senha is null ? destino : Path.Combine(Path.GetTempPath(), "nexus-bkp-" + Guid.NewGuid().ToString("N"));
        var copia = base_ + ".tmp";
        var anexos = CaminhoAnexosDoBackup(base_) + ".tmp";
        try
        {
            Directory.CreateDirectory(pasta);
            CopiarComApiDoSqlite(_caminhoBanco, copia);
            var (ok, detalhe) = Conferir(copia);
            if (!ok) throw new RegraDeNegocioException("A cópia não passou na conferência: " + detalhe);
            CompactarAnexos(anexos);
            if (senha is not null)
            {
                Proteger(copia, tmp, senha);
                if (File.Exists(anexos)) Proteger(anexos, zipTmp, senha);
                var conferencia = ConferirBackup(tmp, senha);
                if (!conferencia.Ok) throw new RegraDeNegocioException("O backup com senha não abriu de volta: " + conferencia.Detalhe);
            }
            File.Move(tmp, destino);
            if (File.Exists(zipTmp)) File.Move(zipTmp, CaminhoAnexosDoBackup(destino), overwrite: true);
        }
        catch (Exception ex)
        {
            ApagarSeExistir(tmp);
            ApagarSeExistir(zipTmp);
            if (ex is RegraDeNegocioException) throw;
            throw new RegraDeNegocioException("Não foi possível fazer o backup: " + ex.Message);
        }
        finally
        {
            if (senha is not null)
            {
                ApagarSeExistir(copia);
                ApagarSeExistir(anexos);
            }
        }

        var info = new InfoBackup(destino, momento, motivo, new FileInfo(destino).Length);
        if (manter > 0) AplicarRetencao(pasta, manter);
        return info;
    }

    /// <summary>Os backups da pasta (só arquivos com o nome do Nexus LS), do mais novo para o mais antigo.</summary>
    public IReadOnlyList<InfoBackup> Listar(string pasta)
    {
        if (!Directory.Exists(pasta)) return Array.Empty<InfoBackup>();
        var lista = new List<InfoBackup>();
        foreach (var arquivo in Directory.EnumerateFiles(pasta, "nexus_*.db"))
            if (RegrasBackup.TentarLerNome(Path.GetFileName(arquivo), out var data, out var motivo))
                lista.Add(new InfoBackup(arquivo, data, motivo, new FileInfo(arquivo).Length));
        return lista.OrderByDescending(b => b.Data).ToList();
    }

    /// <summary>Apaga os backups comuns que passaram do limite. Só toca em arquivos com o nome padrão do Nexus LS.</summary>
    public int AplicarRetencao(string pasta, int manter)
    {
        var apagar = RegrasBackup.SelecionarParaApagar(Listar(pasta), manter);
        foreach (var b in apagar)
        {
            ApagarSeExistir(b.Caminho);
            ApagarSeExistir(CaminhoAnexosDoBackup(b.Caminho));
        }
        return apagar.Count;
    }

    /// <summary>
    /// Confere se o arquivo é um banco do Nexus LS íntegro (PRAGMA integrity_check e as tabelas principais).
    /// Devolve (true, "ok") ou (false, o motivo).
    /// </summary>
    public static (bool Ok, string Detalhe) Conferir(string arquivo)
    {
        try
        {
            if (!File.Exists(arquivo)) return (false, "arquivo não encontrado");
            var cs = new SqliteConnectionStringBuilder { DataSource = arquivo, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString();
            using var con = new SqliteConnection(cs);
            con.Open();

            using (var cmd = con.CreateCommand())
            {
                cmd.CommandText = "PRAGMA integrity_check";
                var resultado = cmd.ExecuteScalar()?.ToString();
                if (resultado != "ok") return (false, "o banco está danificado (" + resultado + ")");
            }

            using (var cmd = con.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('Produtos','Vendas','__EFMigrationsHistory')";
                if (Convert.ToInt32(cmd.ExecuteScalar()) != 3)
                    return (false, "não parece um banco do Nexus LS");
            }
            return (true, "ok");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>
    /// Conferência rápida do banco em uso (PRAGMA quick_check): pega páginas trocadas e tabelas sumidas
    /// sem travar o programa. Devolve (true, "ok") ou (false, o motivo).
    /// </summary>
    public static (bool Ok, string Detalhe) ConferirRapido(string arquivo)
    {
        try
        {
            if (!File.Exists(arquivo)) return (false, "arquivo não encontrado");
            var cs = new SqliteConnectionStringBuilder { DataSource = arquivo, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString();
            using var con = new SqliteConnection(cs);
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "PRAGMA quick_check";
            var resultado = cmd.ExecuteScalar()?.ToString();
            return resultado == "ok" ? (true, "ok") : (false, "o banco está danificado (" + resultado + ")");
        }
        catch (SqliteException ex) { return (false, ex.Message); }
    }

    /// <summary>O backup mais novo da pasta que passa na conferência (o que dá para restaurar com segurança).</summary>
    public InfoBackup? UltimoBackupBom(string pasta) => Listar(pasta).FirstOrDefault(b => ConferirBackup(b.Caminho).Ok);

    /// <summary>Guarda uma cópia crua do banco com defeito (e dos diários -wal/-shm) ao lado dele, antes de trocar.</summary>
    public string GuardarDanificado(DateTime? agora = null)
    {
        var destino = _caminhoBanco + ".danificado-" + (agora ?? DateTime.Now).ToString("yyyyMMdd-HHmmss");
        SqliteConnection.ClearAllPools();
        foreach (var sufixo in new[] { "", "-wal", "-shm" })
            if (File.Exists(_caminhoBanco + sufixo)) File.Copy(_caminhoBanco + sufixo, destino + sufixo, overwrite: true);
        return destino;
    }

    /// <summary>O arquivo está protegido por senha?</summary>
    public static bool ProtegidoPorSenha(string arquivo)
    {
        try
        {
            using var s = File.OpenRead(arquivo);
            var inicio = new byte[MagiaComSenha.Length];
            return s.Read(inicio, 0, inicio.Length) == inicio.Length && inicio.AsSpan().SequenceEqual(MagiaComSenha);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>A pessoa precisa digitar a senha? Sim se o arquivo tem senha e a guardada neste computador não o abre.</summary>
    public bool PrecisaDeSenha(string arquivo)
    {
        if (!ProtegidoPorSenha(arquivo)) return false;
        var guardada = SenhaGuardada();
        return guardada is null || !ConferirBackup(arquivo, guardada).Ok;
    }

    private string? SenhaGuardada()
    {
        try { return Senha?.Invoke(); }
        catch (RegraDeNegocioException) { return null; }
    }

    /// <summary>Como <see cref="Conferir"/>, abrindo antes o arquivo com senha (a digitada ou a guardada).</summary>
    public (bool Ok, string Detalhe) ConferirBackup(string arquivo, string? senha = null)
    {
        if (!ProtegidoPorSenha(arquivo)) return Conferir(arquivo);
        senha ??= SenhaGuardada();
        if (senha is null) return (false, "o backup tem senha");
        var aberto = Path.Combine(Path.GetTempPath(), "nexus-conf-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            PacoteCompleto.Descriptografar(arquivo, aberto, senha, MagiaComSenha);
            return Conferir(aberto);
        }
        catch (RegraDeNegocioException ex) { return (false, ex.Message); }
        finally { ApagarSeExistir(aberto); }
    }

    private static void Proteger(string claro, string protegido, string senha)
    {
        using var entrada = File.OpenRead(claro);
        using var saida = new FileStream(protegido, FileMode.Create, FileAccess.Write, FileShare.None);
        PacoteCompleto.Criptografar(entrada, saida, senha, MagiaComSenha);
    }

    /// <summary>
    /// Troca o banco atual pelo backup. Antes: confere o backup e guarda uma cópia do banco atual
    /// (motivo "pre-restauracao"), para a restauração poder ser desfeita. O programa precisa ser reiniciado depois.
    /// Devolve o backup de segurança (ou null se não havia banco atual).
    /// </summary>
    public Task<InfoBackup?> RestaurarAsync(string arquivoBackup, string pastaBackups, string? senha = null) =>
        Task.Run(() => Restaurar(arquivoBackup, pastaBackups, senha));

    public InfoBackup? Restaurar(string arquivoBackup, string pastaBackups, string? senha = null)
    {
        var abertos = new List<string>();
        try
        {
            var zip = CaminhoAnexosDoBackup(arquivoBackup);
            var senhaDoArquivo = senha ?? SenhaGuardada();

            // Arquivo com senha é aberto numa cópia temporária antes de qualquer mudança.
            string Abrir(string arquivo)
            {
                if (!ProtegidoPorSenha(arquivo)) return arquivo;
                if (senhaDoArquivo is null) throw new RegraDeNegocioException("Esse backup tem senha. Digite a senha para restaurar.");
                var aberto = Path.Combine(Path.GetTempPath(), "nexus-rest-" + Guid.NewGuid().ToString("N"));
                abertos.Add(aberto);
                PacoteCompleto.Descriptografar(arquivo, aberto, senhaDoArquivo, MagiaComSenha);
                return aberto;
            }

            var banco = Abrir(arquivoBackup);
            return RestaurarAberto(banco, File.Exists(zip) ? Abrir(zip) : zip, pastaBackups, senhaDoArquivo);
        }
        finally
        {
            foreach (var a in abertos) ApagarSeExistir(a);
        }
    }

    private InfoBackup? RestaurarAberto(string arquivoBackup, string zipAnexos, string pastaBackups, string? senhaDoArquivo)
    {
        var (ok, detalhe) = Conferir(arquivoBackup);
        if (!ok) throw new RegraDeNegocioException("Esse backup não pode ser restaurado: " + detalhe);

        InfoBackup? seguranca = null;
        if (File.Exists(_caminhoBanco))
        {
            // A cópia de segurança sai com a senha guardada; se o Windows não a abre mais, com a que foi digitada.
            string? atual;
            try { atual = Senha?.Invoke(); }
            catch (RegraDeNegocioException) { atual = senhaDoArquivo; }
            // Banco com defeito não passa na conferência do backup: guarda o arquivo cru ao lado (para não perder nada) e segue.
            if (Conferir(_caminhoBanco).Ok) seguranca = Fazer(pastaBackups, MotivoBackup.PreRestauracao, 0, DateTime.Now, atual);
            else
            {
                try { GuardarDanificado(); }
                catch (IOException ex) { throw new RegraDeNegocioException("Não foi possível restaurar (seu banco atual foi mantido): " + ex.Message); }
            }
        }

        var novo = _caminhoBanco + ".restaurando";
        var antigo = _caminhoBanco + ".antes";
        var temAnexos = File.Exists(zipAnexos);
        var anexosNovos = _pastaAnexos.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + ".restaurando";
        try
        {
            SqliteConnection.ClearAllPools(); // solta o arquivo, caso o programa ainda tenha conexões abertas
            File.Copy(arquivoBackup, novo, overwrite: true);
            if (temAnexos) ExtrairAnexos(zipAnexos, anexosNovos); // antes de trocar o banco: se falhar, nada mudou

            var havia = File.Exists(_caminhoBanco);
            // Se o banco estiver em uso, este Move falha e NADA foi alterado.
            if (havia) File.Move(_caminhoBanco, antigo, overwrite: true);
            try
            {
                // Os arquivos -wal e -shm do banco antigo não podem sobrar: misturados ao banco novo, estragariam o arquivo.
                ApagarSeExistir(_caminhoBanco + "-wal");
                ApagarSeExistir(_caminhoBanco + "-shm");
                File.Move(novo, _caminhoBanco);
            }
            catch
            {
                if (havia && !File.Exists(_caminhoBanco)) File.Move(antigo, _caminhoBanco);
                throw;
            }
            ApagarSeExistir(antigo);
        }
        catch (Exception ex)
        {
            ApagarSeExistir(novo);
            ApagarPastaSeExistir(anexosNovos);
            throw new RegraDeNegocioException("Não foi possível restaurar (seu banco atual foi mantido): " + ex.Message);
        }

        // O banco já foi trocado. Backups antigos (sem zip de anexos) deixam a pasta de anexos como está.
        if (temAnexos)
        {
            var antes = anexosNovos[..^".restaurando".Length] + ".antes";
            try
            {
                ApagarPastaSeExistir(antes);
                var havia = Directory.Exists(_pastaAnexos);
                if (havia) MoverPastaComPaciencia(_pastaAnexos, antes);
                try { MoverPastaComPaciencia(anexosNovos, _pastaAnexos); }
                catch
                {
                    if (havia && !Directory.Exists(_pastaAnexos)) MoverPastaComPaciencia(antes, _pastaAnexos);
                    throw;
                }
                ApagarPastaSeExistir(antes);
            }
            catch (Exception ex)
            {
                ApagarPastaSeExistir(anexosNovos);
                throw new RegraDeNegocioException("O banco foi restaurado, mas não foi possível restaurar a pasta de anexos (ela foi mantida como estava): " + ex.Message);
            }
        }
        return seguranca;
    }

    /// <summary>
    /// Move a pasta tentando de novo por alguns segundos: antivírus e o indexador do Windows seguram por instantes
    /// os arquivos recém-extraídos e o Move falha com "acesso negado".
    /// </summary>
    private static void MoverPastaComPaciencia(string origem, string destino)
    {
        for (var tentativa = 1; ; tentativa++)
        {
            try { Directory.Move(origem, destino); return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && tentativa < 15) { Thread.Sleep(200); }
        }
    }

    /// <summary>Zip com a pasta de anexos (caminhos relativos, com "/"). Não cria nada se a pasta não existe ou está vazia.</summary>
    private void CompactarAnexos(string zip)
    {
        if (!Directory.Exists(_pastaAnexos)) return;
        var raiz = Path.GetFullPath(_pastaAnexos).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var arquivos = Directory.EnumerateFiles(raiz, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)).ToList();
        if (arquivos.Count == 0) return;
        ApagarSeExistir(zip);
        using var fs = new FileStream(zip, FileMode.Create, FileAccess.Write, FileShare.None);
        using var arq = new ZipArchive(fs, ZipArchiveMode.Create);
        foreach (var f in arquivos)
        {
            var nome = Path.GetRelativePath(raiz, f).Replace(Path.DirectorySeparatorChar, '/');
            arq.CreateEntryFromFile(f, nome, CompressionLevel.Fastest);
        }
    }

    /// <summary>Extrai o zip na pasta indicada (recriada). Recusa entrada que escape da pasta ("zip slip").</summary>
    private static void ExtrairAnexos(string zip, string destino)
    {
        ApagarPastaSeExistir(destino);
        Directory.CreateDirectory(destino);
        var raiz = Path.GetFullPath(destino).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        using var arq = ZipFile.OpenRead(zip);
        foreach (var e in arq.Entries)
        {
            if (e.FullName.EndsWith('/') || e.Name.Length == 0) continue;
            var alvo = Path.GetFullPath(Path.Combine(raiz, e.FullName));
            if (!alvo.StartsWith(raiz, StringComparison.OrdinalIgnoreCase))
                throw new RegraDeNegocioException("O arquivo de anexos do backup tem um caminho inválido.");
            Directory.CreateDirectory(Path.GetDirectoryName(alvo)!);
            e.ExtractToFile(alvo, overwrite: true);
        }
    }

    private static void ApagarPastaSeExistir(string pasta)
    {
        try { if (Directory.Exists(pasta)) Directory.Delete(pasta, recursive: true); }
        catch (IOException erro) { /* pasta presa: não derruba a operação */ RegistroDeLog.Falha("apagar a pasta temporária do backup", erro); }
    }

    private static void CopiarComApiDoSqlite(string origem, string destino)
    {
        ApagarSeExistir(destino);
        var csOrigem = new SqliteConnectionStringBuilder { DataSource = origem, Pooling = false }.ToString();
        var csDestino = new SqliteConnectionStringBuilder { DataSource = destino, Pooling = false }.ToString();
        using var src = new SqliteConnection(csOrigem);
        using var dst = new SqliteConnection(csDestino);
        src.Open();
        dst.Open();
        src.BackupDatabase(dst);
        // A cópia sai em um único arquivo (sem -wal/-shm).
        using var cmd = dst.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode=DELETE";
        cmd.ExecuteNonQuery();
    }

    private static string ProximoNomeLivre(string pasta, DateTime momento, MotivoBackup motivo)
    {
        var nome = RegrasBackup.NomeArquivo(momento, motivo);
        var caminho = Path.Combine(pasta, nome);
        for (var i = 2; File.Exists(caminho); i++)
            caminho = Path.Combine(pasta, nome.Replace(".db", $"_{i}.db"));
        return caminho;
    }

    private static void ApagarSeExistir(string caminho)
    {
        try { if (File.Exists(caminho)) File.Delete(caminho); }
        catch (IOException erro) { /* arquivo temporário preso: não derruba a operação */ RegistroDeLog.Falha("apagar o arquivo temporário do backup", erro); }
    }
}
