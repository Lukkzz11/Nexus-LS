using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using NexusLS.Core.Services;

namespace NexusLS.BarTender.Aparencia;

/// <summary>
/// Desempenho do Nexus Etiquetas: lê a mesma escolha do Nexus LS e do Nexus Hub (preferencias.json, campo "Desempenho").
/// No modo leve as sombras saem; no muito leve a busca e a conferência do banco ficam mais calmas.
/// </summary>
public static class DesempenhoEtiquetas
{
    private static FileSystemWatcher? _vigia;
    private static System.Threading.Timer? _espera;

    public static bool Leve { get; private set; }
    public static bool MuitoLeve { get; private set; }

    /// <summary>Espera da busca de produtos depois da última tecla.</summary>
    public static int AtrasoDaBuscaMs => MuitoLeve ? 600 : 250;

    /// <summary>De quanto em quanto tempo confere se o Nexus gravou o banco.</summary>
    public static TimeSpan IntervaloDoBanco => MuitoLeve ? TimeSpan.FromSeconds(45) : TimeSpan.FromSeconds(15);

    public static void Iniciar()
    {
        Aplicar(Ler());
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent, new RoutedEventHandler(AoCarregar));
        try
        {
            var caminho = PreferenciasStore.CaminhoPadrao();
            var pasta = Path.GetDirectoryName(caminho)!;
            Directory.CreateDirectory(pasta);
            _vigia = new FileSystemWatcher(pasta, Path.GetFileName(caminho)) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
            FileSystemEventHandler mudou = (_, _) =>
            {
                _espera?.Dispose();
                _espera = new System.Threading.Timer(_ => { try { Aplicar(Ler()); } catch (IOException) { } }, null, 400, System.Threading.Timeout.Infinite);
            };
            _vigia.Changed += mudou;
            _vigia.Created += mudou;
            _vigia.EnableRaisingEvents = true;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { }
    }

    private static ModoDesempenho Ler() =>
        RegrasDeDesempenho.Ler(new PreferenciasStore(PreferenciasStore.CaminhoPadrao()).Carregar().Desempenho);

    public static void Aplicar(ModoDesempenho modo)
    {
        var pc = Detectar();
        Leve = RegrasDeDesempenho.UsarLeve(modo, pc);
        MuitoLeve = RegrasDeDesempenho.UsarMuitoLeve(modo, pc);
    }

    /// <summary>No modo leve, tira a sombra de cada elemento que aparece (sombra desfocada é cara para o vídeo de PC simples).</summary>
    private static void AoCarregar(object sender, RoutedEventArgs e)
    {
        if (Leve && sender is FrameworkElement { Effect: DropShadowEffect } el) el.Effect = null;
    }

    private static InfoComputador Detectar()
    {
        var memoria = 8.0;
        try
        {
            var m = new MemoriaStatus { Tamanho = (uint)Marshal.SizeOf<MemoriaStatus>() };
            if (GlobalMemoryStatusEx(ref m)) memoria = m.TotalFisica / 1024.0 / 1024.0 / 1024.0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
        var video = RenderCapability.Tier >> 16 >= 2;
        return new InfoComputador(Environment.ProcessorCount, Math.Round(memoria, 1), video);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoriaStatus
    {
        public uint Tamanho, CargaMemoria;
        public ulong TotalFisica, DisponivelFisica, TotalPaginacao, DisponivelPaginacao, TotalVirtual, DisponivelVirtual, DisponivelVirtualExtendida;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoriaStatus buffer);
}
