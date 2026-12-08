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
                    var img = new BitmapImage();
                    img.BeginInit();
                    img.CacheOption = BitmapCacheOption.OnLoad; // não prende o arquivo
                    img.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    img.UriSource = new Uri(arquivo);
                    img.EndInit();
                    img.Freeze();
                    Logo = img;
                    TemLogoPropria = true;
                }
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or InvalidOperationException) { /* volta ao padrão */ }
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
        try
        {
            var teste = new BitmapImage();
            teste.BeginInit();
            teste.CacheOption = BitmapCacheOption.OnLoad;
            teste.UriSource = new Uri(origem);
            teste.EndInit();
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or InvalidOperationException)
        {
            throw new RegraDeNegocioException("Não consegui abrir essa imagem. Escolha outra.");
        }
        Directory.CreateDirectory(Pasta);
        var nome = "logo-" + DateTime.Now.ToString("yyyyMMddHHmmss") + ext;
        File.Copy(origem, Path.Combine(Pasta, nome), overwrite: true);
        return nome;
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
