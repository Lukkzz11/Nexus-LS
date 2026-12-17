using System.Text.Json;
using System.Text.RegularExpressions;
using NexusLS.Core.Data;

namespace NexusLS.Core.Documentos;

/// <summary>Um documento escaneado pelo celular e guardado no computador da loja.</summary>
public sealed class DocumentoDoCelular
{
    public string Id { get; set; } = "";
    public string Titulo { get; set; } = "";
    /// <summary>Documento, Nota fiscal, Comprovante, Contrato ou Outro.</summary>
    public string Tipo { get; set; } = "Documento";
    public string Observacao { get; set; } = "";
    public DateTime RecebidoEm { get; set; }
    public int Paginas { get; set; }
    /// <summary>Texto lido da folha pelo celular (pode estar vazio se a folha não tinha texto legível).</summary>
    public string Texto { get; set; } = "";
    public string Aparelho { get; set; } = "";
    public long TamanhoBytes { get; set; }
}

/// <summary>
/// Pasta dos documentos que chegam do celular (<c>%LOCALAPPDATA%\NexusLS\documentos-celular</c>).
/// Cada documento vira três tipos de arquivo: <c>{id}.pdf</c>, <c>{id}.json</c> (título, tipo, texto lido)
/// e <c>{id}-{n}.jpg</c> (uma imagem por página, para mostrar na tela). Nada aqui toca o banco do Nexus.
/// </summary>
public sealed class ArmazemDocumentosCelular
{
    public const int MaxPaginas = 40;
    public const long MaxPdfBytes = 40L * 1024 * 1024;
    public const int MaxTexto = 200_000;

    private static readonly Regex IdValido = new("^[0-9a-f]{32}$", RegexOptions.Compiled);
    private static readonly string[] TiposConhecidos = ["Documento", "Nota fiscal", "Comprovante", "Contrato", "Outro"];
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly string _pasta;
    private readonly object _trava = new();

    public ArmazemDocumentosCelular(string? pasta = null)
    {
        _pasta = pasta ?? PastaPadrao();
    }

    public static string PastaPadrao() => Path.Combine(PastasDoUsuario.LocalAppData, "NexusLS", "documentos-celular");

    public string Pasta => _pasta;

    public static bool IdEhValido(string? id) => id is not null && IdValido.IsMatch(id);

    public static bool EhPdf(ReadOnlySpan<byte> bytes) =>
        bytes.Length > 8 && bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46 && bytes[4] == 0x2D;

    public static bool EhJpeg(ReadOnlySpan<byte> bytes) =>
        bytes.Length > 4 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;

    /// <summary>Guarda o documento. Devolve o erro em português, ou <c>null</c> se deu certo (e o documento em <paramref name="salvo"/>).</summary>
    public string? Salvar(
        string? titulo, string? tipo, string? observacao, string? texto, string? aparelho,
        byte[] pdf, IReadOnlyList<byte[]> paginas, out DocumentoDoCelular? salvo)
    {
        salvo = null;

        if (pdf.Length == 0 || !EhPdf(pdf))
        {
            return "O arquivo enviado não é um PDF válido.";
        }

        if (pdf.LongLength > MaxPdfBytes)
        {
            return "O documento é grande demais (limite de 40 MB).";
        }

        if (paginas.Count > MaxPaginas)
        {
            return $"O documento tem páginas demais (limite de {MaxPaginas}).";
        }

        if (paginas.Any(p => !EhJpeg(p)))
        {
            return "Uma das páginas enviadas não é uma imagem válida.";
        }

        var textoLimpo = (texto ?? "").Replace("\0", "").Trim();
        if (textoLimpo.Length > MaxTexto)
        {
            textoLimpo = textoLimpo[..MaxTexto];
        }

        var id = Guid.NewGuid().ToString("N");
        var agora = DateTime.Now;
        var doc = new DocumentoDoCelular
        {
            Id = id,
            Titulo = Limpar(titulo, 120) is { Length: > 0 } t ? t : $"Documento de {agora:dd/MM/yyyy HH:mm}",
            Tipo = TiposConhecidos.FirstOrDefault(x => x.Equals(tipo?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "Documento",
            Observacao = Limpar(observacao, 500),
            Texto = textoLimpo,
            Aparelho = Limpar(aparelho, 80),
            RecebidoEm = agora,
            Paginas = Math.Max(paginas.Count, 1),
            TamanhoBytes = pdf.LongLength + paginas.Sum(p => (long)p.Length)
        };

        lock (_trava)
        {
            Directory.CreateDirectory(_pasta);
            File.WriteAllBytes(Path.Combine(_pasta, id + ".pdf"), pdf);
            for (var i = 0; i < paginas.Count; i++)
            {
                File.WriteAllBytes(Path.Combine(_pasta, $"{id}-{i + 1}.jpg"), paginas[i]);
            }

            // O .json é o último a ser escrito: só aparece na lista um documento completo.
            var temporario = Path.Combine(_pasta, id + ".json.tmp");
            File.WriteAllText(temporario, JsonSerializer.Serialize(doc, Json));
            File.Move(temporario, Path.Combine(_pasta, id + ".json"));
        }

        salvo = doc;
        return null;
    }

    /// <summary>Todos os documentos, do mais novo para o mais antigo.</summary>
    public IReadOnlyList<DocumentoDoCelular> Listar()
    {
        if (!Directory.Exists(_pasta))
        {
            return [];
        }

        var lista = new List<DocumentoDoCelular>();
        foreach (var arquivo in Directory.EnumerateFiles(_pasta, "*.json"))
        {
            var id = Path.GetFileNameWithoutExtension(arquivo);
            if (!IdEhValido(id))
            {
                continue;
            }

            try
            {
                var doc = JsonSerializer.Deserialize<DocumentoDoCelular>(File.ReadAllText(arquivo));
                if (doc is not null && doc.Id == id && File.Exists(Path.Combine(_pasta, id + ".pdf")))
                {
                    lista.Add(doc);
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                // Arquivo quebrado não derruba a lista.
            }
        }

        return lista.OrderByDescending(d => d.RecebidoEm).ToList();
    }

    public string? CaminhoPdf(string id) => IdEhValido(id) && File.Exists(Path.Combine(_pasta, id + ".pdf"))
        ? Path.Combine(_pasta, id + ".pdf")
        : null;

    public string? CaminhoPagina(string id, int numero) => IdEhValido(id) && numero >= 1 && File.Exists(Path.Combine(_pasta, $"{id}-{numero}.jpg"))
        ? Path.Combine(_pasta, $"{id}-{numero}.jpg")
        : null;

    /// <summary>Troca título, tipo e observação (o texto lido e o PDF não mudam).</summary>
    public bool Atualizar(string id, string titulo, string tipo, string observacao)
    {
        if (!IdEhValido(id))
        {
            return false;
        }

        lock (_trava)
        {
            var caminho = Path.Combine(_pasta, id + ".json");
            if (!File.Exists(caminho))
            {
                return false;
            }

            var doc = JsonSerializer.Deserialize<DocumentoDoCelular>(File.ReadAllText(caminho));
            if (doc is null)
            {
                return false;
            }

            doc.Titulo = Limpar(titulo, 120) is { Length: > 0 } t ? t : doc.Titulo;
            doc.Tipo = TiposConhecidos.FirstOrDefault(x => x.Equals(tipo?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? doc.Tipo;
            doc.Observacao = Limpar(observacao, 500);
            File.WriteAllText(caminho, JsonSerializer.Serialize(doc, Json));
            return true;
        }
    }

    /// <summary>Apaga o documento e suas páginas. Só o Nexus do PC apaga; o celular não consegue.</summary>
    public bool Excluir(string id)
    {
        if (!IdEhValido(id))
        {
            return false;
        }

        lock (_trava)
        {
            var existia = File.Exists(Path.Combine(_pasta, id + ".json"));
            foreach (var arquivo in Directory.Exists(_pasta) ? Directory.EnumerateFiles(_pasta, id + "*") : [])
            {
                var nome = Path.GetFileName(arquivo);
                if (nome == id + ".pdf" || nome == id + ".json" || Regex.IsMatch(nome, "^" + id + @"-\d+\.jpg$"))
                {
                    File.Delete(arquivo);
                }
            }

            return existia;
        }
    }

    /// <summary>Procura em título, tipo, observação e no texto lido, ignorando maiúsculas e acentos.</summary>
    public static bool Combina(DocumentoDoCelular doc, string? busca)
    {
        if (string.IsNullOrWhiteSpace(busca))
        {
            return true;
        }

        var alvo = SemAcento($"{doc.Titulo} {doc.Tipo} {doc.Observacao} {doc.Texto}");
        return busca.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(p => alvo.Contains(SemAcento(p), StringComparison.Ordinal));
    }

    private static string SemAcento(string texto)
    {
        var d = texto.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(d.Length);
        foreach (var c in d)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                sb.Append(char.ToLowerInvariant(c));
            }
        }

        return sb.ToString();
    }

    private static string Limpar(string? texto, int max)
    {
        var t = new string((texto ?? "").Where(c => !char.IsControl(c) || c == '\n').ToArray()).Trim();
        return t.Length > max ? t[..max] : t;
    }
}
