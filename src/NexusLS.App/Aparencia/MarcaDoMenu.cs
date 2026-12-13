using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusLS.Core.Data;
using NexusLS.Core.Services;

namespace NexusLS.App.Aparencia;

/// <summary>
/// Marca do topo do menu (seção 8.12): o nome, o subtítulo e a logo que a loja escolheu em Configurações › Aparência.
/// Sem nada escolhido, vale o padrão do Nexus ("N" + "Nexus LS" + nome da loja). A logo própria é copiada para a pasta
/// de dados do Nexus, para continuar valendo mesmo que o arquivo original saia do lugar.
/// </summary>
public static class MarcaDoMenu
{
    public const string NomePadrao = "Nexus LS";
    public static readonly string[] Extensoes = { ".png", ".jpg", ".jpeg", ".bmp" };
    public const long TamanhoMaximo = 5_000_000;

    public static string Nome { get; private set; } = NomePadrao;
    public static string Subtitulo { get; private set; } = "";
    public static bool TemLogoPropria { get; private set; }
    public static ImageSource Logo { get; private set; } = Padrao();

    /// <summary>Avisa o menu para se redesenhar.</summary>
    public static event Action? Mudou;

    public static string Pasta => Path.Combine(PastasDoUsuario.LocalAppData, "NexusLS", "marca");

    private static ImageSource Padrao()
    {
        try
        {
            var img = new BitmapImage(new Uri("pack://application:,,,/NexusLS;component/Assets/icone.png"));
            img.Freeze();
            return img;
        }
        catch (Exception ex) when (ex is IOException or UriFormatException or NotSupportedException) { return new DrawingImage(); }
    }

    /// <summary>Lê o que está nas preferências e avisa o menu.</summary>
    public static void Aplicar(Preferencias p)
    {
        Nome = string.IsNullOrWhiteSpace(p.MarcaNome) ? NomePadrao : p.MarcaNome.Trim();
        Subtitulo = (p.MarcaSubtitulo ?? "").Trim();
        TemLogoPropria = false;
        Logo = Padrao();
        if (!string.IsNullOrWhiteSpace(p.MarcaLogo))
        {
            try
            {
                var arquivo = Path.Combine(Pasta, Path.GetFileName(p.MarcaLogo));
                if (File.Exists(arquivo))
                {
                    var img = Ajustar(arquivo); // também ajusta logos guardadas antes: margem tirada e tamanho reduzido
                    Logo = img;
                    TemLogoPropria = true;
                }
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or InvalidOperationException or FileFormatException or ArgumentException) { /* volta ao padrão */ }
        }
        Mudou?.Invoke();
    }

    /// <summary>Confere e copia a imagem escolhida para a pasta da marca; devolve o nome do arquivo guardado.</summary>
    public static string GuardarLogo(string origem)
    {
        if (!File.Exists(origem)) throw new RegraDeNegocioException("Não achei esse arquivo.");
        var ext = Path.GetExtension(origem).ToLowerInvariant();
        if (!Extensoes.Contains(ext)) throw new RegraDeNegocioException("Escolha uma imagem PNG ou JPG.");
        if (new FileInfo(origem).Length > TamanhoMaximo) throw new RegraDeNegocioException("A imagem é grande demais (máximo 5 MB).");
        Directory.CreateDirectory(Pasta);
        var nome = "logo-" + DateTime.Now.ToString("yyyyMMddHHmmss") + ".png";
        try
        {
            var pronta = Ajustar(origem);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(pronta));
            using var saida = File.Create(Path.Combine(Pasta, nome));
            encoder.Save(saida);
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or InvalidOperationException or FileFormatException or ArgumentException)
        {
            throw new RegraDeNegocioException("Não consegui abrir essa imagem. Escolha outra.");
        }
        return nome;
    }

    /// <summary>O maior lado da logo guardada (pixels): sobra para o menu, mesmo em tela de alta resolução, e o arquivo fica leve.</summary>
    public const int LadoMaximo = 256;

    /// <summary>
    /// Deixa a logo pronta para o menu: tira a margem vazia em volta (transparente ou da cor do fundo da imagem), reduz
    /// para no máximo <see cref="LadoMaximo"/> mantendo a proporção e acrescenta uma pequena folga. Nunca estica nem corta o desenho.
    /// </summary>
    public static BitmapSource Ajustar(string origem)
    {
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        img.UriSource = new Uri(origem);
        img.EndInit();
        return Ajustar(img);
    }

    public static BitmapSource Ajustar(BitmapSource origem)
    {
        var bgra = new FormatConvertedBitmap(origem, PixelFormats.Bgra32, null, 0);
        int w = bgra.PixelWidth, h = bgra.PixelHeight;
        if (w < 1 || h < 1) throw new InvalidOperationException("Imagem vazia.");
        var px = new byte[w * h * 4];
        bgra.CopyPixels(px, w * 4, 0);

        // Fundo = transparente, ou a cor do canto de cima à esquerda quando a imagem é opaca (ex.: logo em fundo branco).
        byte bb = px[0], bg = px[1], br = px[2], ba = px[3];
        bool Vazio(int x, int y)
        {
            var i = (y * w + x) * 4;
            if (px[i + 3] < 12) return true;
            if (ba < 12) return false; // canto transparente: só o transparente conta como vazio
            return Math.Abs(px[i] - bb) < 14 && Math.Abs(px[i + 1] - bg) < 14 && Math.Abs(px[i + 2] - br) < 14;
        }

        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (!Vazio(x, y))
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
        if (maxX < 0) { minX = 0; minY = 0; maxX = w - 1; maxY = h - 1; } // imagem toda "vazia": usa inteira

        var folga = Math.Max(1, (int)Math.Round(Math.Max(maxX - minX + 1, maxY - minY + 1) * 0.04));
        minX = Math.Max(0, minX - folga); minY = Math.Max(0, minY - folga);
        maxX = Math.Min(w - 1, maxX + folga); maxY = Math.Min(h - 1, maxY + folga);

        BitmapSource corte = new CroppedBitmap(bgra, new System.Windows.Int32Rect(minX, minY, maxX - minX + 1, maxY - minY + 1));
        var maior = Math.Max(corte.PixelWidth, corte.PixelHeight);
        if (maior > LadoMaximo)
        {
            var f = (double)LadoMaximo / maior;
            corte = new TransformedBitmap(corte, new ScaleTransform(f, f));
        }
        var pronta = BitmapFrame.Create(corte);
        pronta.Freeze();
        return pronta;
    }

    /// <summary>Apaga as logos antigas, deixando só a que está valendo.</summary>
    public static void LimparAntigas(string? manter)
    {
        try
        {
            if (!Directory.Exists(Pasta)) return;
            foreach (var f in Directory.EnumerateFiles(Pasta, "logo-*"))
                if (!string.Equals(Path.GetFileName(f), manter, StringComparison.OrdinalIgnoreCase)) File.Delete(f);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
