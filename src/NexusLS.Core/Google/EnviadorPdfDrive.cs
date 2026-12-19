using System.Text.Json;
using NexusLS.Core.Data;
using NexusLS.Core.Diagnostico;

namespace NexusLS.Core.Google;

/// <summary>
/// Manda para o Google Drive os PDFs que o Nexus gera (ex.: fechamento de caixa em <c>Nexus/Caixa/2026-12</c>, ficha do cliente em
/// <c>Nexus/Clientes/Rogério</c>). Cada PDF primeiro entra numa fila em disco; se estiver sem internet ou sem conta Google ligada,
/// ele espera lá e vai na próxima tentativa (ao abrir o Nexus, a cada 5 minutos ou quando sair outro PDF). Nunca atrapalha quem gerou o PDF.
/// </summary>
public sealed class EnviadorPdfDrive
{
    public const string PastaRaiz = "Nexus";
    private readonly string _fila;
    private readonly Func<bool> _ligado;
    private readonly Func<bool> _conectado;
    private readonly Func<IReadOnlyList<string>, string, CancellationToken, Task> _enviar;
    private readonly SemaphoreSlim _trava = new(1, 1);

    public EnviadorPdfDrive(string pastaDaFila, Func<bool> ligado, Func<bool> conectado,
        Func<IReadOnlyList<string>, string, CancellationToken, Task> enviar)
    {
        _fila = pastaDaFila; _ligado = ligado; _conectado = conectado; _enviar = enviar;
    }

    /// <summary>Caminho padrão da fila (ao lado dos outros dados do Nexus).</summary>
    public static string PastaPadrao() => Path.Combine(PastasDoUsuario.LocalAppData, "NexusLS", "drive-pendentes");

    /// <summary>Liga o envio de verdade: cria as pastas no Drive (Nexus/…/…) e sobe o arquivo.</summary>
    public static Func<IReadOnlyList<string>, string, CancellationToken, Task> ViaDrive(DriveRest drive) => async (pastas, caminho, ct) =>
    {
        var id = await drive.ObterOuCriarPastaAsync(PastaRaiz, ct);
        foreach (var p in pastas) id = await drive.ObterOuCriarPastaFilhaAsync(p, id, ct);
        await drive.EnviarArquivoAsync(id, caminho, ct);
    };

    private static string Limpar(string s)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '-');
        s = s.Trim().Trim('.');
        return s.Length == 0 ? "Outros" : (s.Length > 80 ? s[..80] : s);
    }

    /// <summary>Guarda o PDF na fila e já tenta mandar. <paramref name="pastas"/> é o caminho dentro de "Nexus" (ex.: "Caixa", "2026-12").</summary>
    public void Enfileirar(IReadOnlyList<string> pastas, string nomeArquivo, byte[] conteudo, bool enviarAgora = true)
    {
        if (!_ligado() || conteudo.Length == 0) return;
        try
        {
            var dir = Path.Combine(_fila, DateTime.UtcNow.Ticks.ToString("D20") + "-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, Limpar(Path.GetFileNameWithoutExtension(nomeArquivo)) + Path.GetExtension(nomeArquivo)), conteudo);
            File.WriteAllText(Path.Combine(dir, "destino.json"), JsonSerializer.Serialize(pastas.Select(Limpar).ToArray()));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RegistroDeLog.Falha("guardar o PDF na fila do Drive", ex);
            return;
        }
        if (enviarAgora) _ = ProcessarAsync();
    }

    public int Pendentes => Directory.Exists(_fila) ? Directory.GetDirectories(_fila).Length : 0;

    /// <summary>Tenta mandar tudo o que está na fila. Devolve quantos subiram. Erros ficam para a próxima vez.</summary>
    public async Task<int> ProcessarAsync(CancellationToken ct = default)
    {
        if (!_ligado() || !_conectado() || !Directory.Exists(_fila)) return 0;
        if (!await _trava.WaitAsync(0, ct)) return 0;
        var enviados = 0;
        try
        {
            foreach (var dir in Directory.GetDirectories(_fila).OrderBy(d => Path.GetFileName(d), StringComparer.Ordinal))
            {
                try
                {
                    var destino = Path.Combine(dir, "destino.json");
                    var pdf = Directory.GetFiles(dir).FirstOrDefault(f => !f.EndsWith("destino.json", StringComparison.OrdinalIgnoreCase));
                    if (pdf is null || !File.Exists(destino)) { Directory.Delete(dir, true); continue; }
                    var pastas = JsonSerializer.Deserialize<string[]>(await File.ReadAllTextAsync(destino, ct)) ?? Array.Empty<string>();
                    await _enviar(pastas, pdf, ct);
                    Directory.Delete(dir, true);
                    enviados++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    RegistroDeLog.Falha("enviar PDF ao Drive (fica na fila)", ex);
                    break; // provavelmente sem internet ou sem login: tenta tudo de novo mais tarde, na ordem
                }
            }
        }
        finally { _trava.Release(); }
        return enviados;
    }
}
