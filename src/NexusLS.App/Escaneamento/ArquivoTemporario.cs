using System.IO;

namespace NexusLS.App.Escaneamento;

/// <summary>
/// Guarda um arquivo na pasta temporária para abrir no programa do Windows. Se o arquivo já está lá e está aberto
/// (o leitor de PDF segura o arquivo), não dá erro: se for igual, abre o que já existe; se for diferente, usa outro nome.
/// </summary>
public static class ArquivoTemporario
{
    public static async Task<string> GravarAsync(string pasta, string nome, byte[] conteudo)
    {
        Directory.CreateDirectory(pasta);
        var destino = Path.Combine(pasta, nome);
        for (var tentativa = 0; tentativa < 20; tentativa++)
        {
            if (File.Exists(destino) && new FileInfo(destino).Length == conteudo.Length)
            {
                try { if ((await File.ReadAllBytesAsync(destino)).AsSpan().SequenceEqual(conteudo)) return destino; }
                catch (IOException) { /* aberto por outro programa: segue para tentar gravar / trocar o nome */ }
            }
            try
            {
                await File.WriteAllBytesAsync(destino, conteudo);
                return destino;
            }
            catch (IOException)
            {
                destino = Path.Combine(pasta, $"{Path.GetFileNameWithoutExtension(nome)} ({tentativa + 2}){Path.GetExtension(nome)}");
            }
            catch (UnauthorizedAccessException)
            {
                destino = Path.Combine(pasta, $"{Path.GetFileNameWithoutExtension(nome)} ({tentativa + 2}){Path.GetExtension(nome)}");
            }
        }
        throw new IOException("Não consegui preparar o arquivo para abrir. Feche o leitor de PDF e tente de novo.");
    }
}
