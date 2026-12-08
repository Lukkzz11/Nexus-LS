using Microsoft.Data.Sqlite;
using NexusLS.Core.Data;

namespace NexusLS.Core.Simulacao;

/// <summary>
/// Modo Simulação / Treinamento (seção 8.11 do VISUAL_NOVO): o Nexus abre numa CÓPIA dos dados da loja, numa pasta temporária,
/// para vender, cancelar e mexer em estoque e caixa sem nada de verdade ser gravado. Ao sair, a pasta temporária é apagada
/// e tudo o que foi feito some. As configurações de conexão (nuvem, ERP, Pix, Google Drive, backup, WhatsApp) NÃO vão na
/// cópia: sem elas, a simulação não sobe nada para a internet nem cobra ninguém.
/// O que sai da cópia aponta para <see cref="PastasDoUsuario.RaizSubstituta"/>, o mesmo mecanismo dos testes.
/// </summary>
public static class PreparadorDeSimulacao
{
    public const string Prefixo = "NexusSimulacao-";

    /// <summary>Arquivos de conexão com o mundo de fora: ficam de fora da cópia (nada de enviar ou cobrar de verdade).</summary>
    public static readonly string[] ArquivosDeConexao =
    {
        "erp.json", "sessao_erp.json", "firebase.json", "google.json", "operacional.json", "nuvem_loja.json",
        "pagamentos.json", "backup.json", "whatsapp.json", "catalogo-apps.json", "movel.json", "atualizacao.json", "sessao.json"
    };

    /// <summary>Pastas pequenas que a loja usa no dia a dia (fotos, anexos, chaves, segurança) e vão na cópia. O resto (backups, logs, navegadores) fica.</summary>
    public static readonly string[] PastasCopiadas = { "anexos", "fotos", "chaves", "seguranca", "vitrine-imagens", "EtiquetasProdutos", "LicenseProfile" };

    /// <summary>Faz a cópia e devolve a pasta raiz temporária (a que deve virar a <see cref="PastasDoUsuario.RaizSubstituta"/>).</summary>
    public static string Preparar() => Preparar(Path.Combine(PastasDoUsuario.LocalAppData, "NexusLS"));

    /// <summary>O mesmo, a partir de uma pasta de dados escolhida (os testes usam uma pasta de mentira).</summary>
    public static string Preparar(string origem)
    {
        LimparAntigas();
        var raiz = Path.Combine(Path.GetTempPath(), Prefixo + Guid.NewGuid().ToString("N")[..10]);
        var destino = Path.Combine(raiz, "Local", "NexusLS");
        Directory.CreateDirectory(destino);
        Directory.CreateDirectory(Path.Combine(raiz, "Documentos"));
        try
        {
            CopiarBanco(Path.Combine(origem, "nexus.db"), Path.Combine(destino, "nexus.db"));
            if (Directory.Exists(origem))
            {
                foreach (var arquivo in Directory.EnumerateFiles(origem))
                {
                    var nome = Path.GetFileName(arquivo);
                    if (nome.StartsWith("nexus.db", StringComparison.OrdinalIgnoreCase)) continue; // o banco vai pelo SQLite, não por cópia de arquivo
                    if (ArquivosDeConexao.Contains(nome, StringComparer.OrdinalIgnoreCase)) continue;
                    if (new FileInfo(arquivo).Length > 20_000_000) continue;
                    try { File.Copy(arquivo, Path.Combine(destino, nome), overwrite: true); }
                    catch (IOException) { /* arquivo em uso: a simulação segue sem ele */ }
                }
                foreach (var pasta in PastasCopiadas)
                    CopiarPasta(Path.Combine(origem, pasta), Path.Combine(destino, pasta));
            }
        }
        catch
        {
            Limpar(raiz);
            throw;
        }
        return raiz;
    }

    /// <summary>Copia o banco pelo próprio SQLite: sai uma foto inteira e coerente, mesmo com o Nexus de verdade aberto.</summary>
    private static void CopiarBanco(string origem, string destino)
    {
        if (!File.Exists(origem)) return; // loja nova: a simulação começa vazia
        using var de = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = origem, Pooling = false, DefaultTimeout = 30 }.ToString());
        using var para = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = destino, Pooling = false }.ToString());
        de.Open();
        para.Open();
        de.BackupDatabase(para);
    }

    private static void CopiarPasta(string origem, string destino)
    {
        if (!Directory.Exists(origem)) return;
        Directory.CreateDirectory(destino);
        foreach (var arquivo in Directory.EnumerateFiles(origem))
        {
            try { File.Copy(arquivo, Path.Combine(destino, Path.GetFileName(arquivo)), overwrite: true); }
            catch (IOException) { }
        }
        foreach (var sub in Directory.EnumerateDirectories(origem))
            CopiarPasta(sub, Path.Combine(destino, Path.GetFileName(sub)));
    }

    /// <summary>Apaga a pasta temporária da simulação (tudo o que foi feito nela some). Nunca falha para quem chama.</summary>
    public static void Limpar(string? raiz)
    {
        if (string.IsNullOrWhiteSpace(raiz)) return;
        if (!Path.GetFileName(raiz.TrimEnd(Path.DirectorySeparatorChar)).StartsWith(Prefixo, StringComparison.Ordinal)) return; // só apaga o que é nosso
        try
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(raiz)) Directory.Delete(raiz, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* o Windows limpa a pasta temporária mais tarde */ }
    }

    /// <summary>Sobras de simulações que fecharam à força, com mais de um dia.</summary>
    public static void LimparAntigas()
    {
        try
        {
            foreach (var pasta in Directory.EnumerateDirectories(Path.GetTempPath(), Prefixo + "*"))
                if (DateTime.UtcNow - Directory.GetCreationTimeUtc(pasta) > TimeSpan.FromDays(1)) Limpar(pasta);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
