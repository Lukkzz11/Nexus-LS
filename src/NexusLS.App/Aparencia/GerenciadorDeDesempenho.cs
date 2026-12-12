using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using NexusLS.Core.Services;

namespace NexusLS.App.Aparencia;

/// <summary>
/// Modo leve: Automático, Sempre leve ou Completo. No leve o Leve.xaml entra por cima do Animacoes.xaml (durações
/// zeradas, sem sombras nem brilhos) e as animações escritas em código perguntam <see cref="AnimacoesAtivas"/>.
/// As telas usam DynamicResource nessas chaves, então a troca vale na hora, sem reabrir janelas.
/// </summary>
public static class GerenciadorDeDesempenho
{
    // Criado só quando preciso: o esquema "pack:" só existe depois que há um Application (sem isso, o inicializador estático quebrava).
    private static Uri CaminhoLeve => new("pack://application:,,,/NexusLS;component/Resources/Leve.xaml", UriKind.Absolute);
    private static ResourceDictionary? _leve;
    private static InfoComputador? _info;

    /// <summary>Avisa depois que o visual leve/completo mudou (os efeitos se reaplicam).</summary>
    public static event Action? Mudou;

    public static ModoDesempenho Modo { get; private set; } = ModoDesempenho.Automatico;

    /// <summary>Verdadeiro quando o visual leve está aplicado agora.</summary>
    public static bool Leve { get; private set; }

    /// <summary>Verdadeiro no "muito leve" (PC bem fraco): além do visual leve, a busca do PDV espera mais e as listas vêm menores.</summary>
    public static bool MuitoLeve { get; private set; }

    /// <summary>Quanto o PDV espera depois da última tecla para buscar (mais longo no muito leve: menos buscas no banco).</summary>
    public static int AtrasoDaBuscaMs => MuitoLeve ? 600 : 120;

    /// <summary>Quantos produtos a busca do PDV mostra (menos no muito leve).</summary>
    public static int LimiteDaBusca => MuitoLeve ? 40 : 200;

    /// <summary>A tela de descanso (vitrine) só roda fora do muito leve.</summary>
    public static bool DescansoPermitido => !MuitoLeve;

    /// <summary>Largura máxima (pixels) para decodificar uma foto: no muito leve, miniatura pequena (menos memória e processador).</summary>
    public static int LarguraDeFoto(int normal) => MuitoLeve ? Math.Min(normal, 180) : normal;

    /// <summary>O PDV avisa se há venda em andamento (itens no carrinho).</summary>
    public static bool VendaEmAndamento { get; set; }

    /// <summary>Quanto tempo no máximo uma tarefa de fundo pode ser adiada por causa da venda (para o backup e a licença nunca ficarem sem rodar).</summary>
    public static readonly TimeSpan AdiamentoMaximo = TimeSpan.FromMinutes(30);
    private static readonly Dictionary<string, DateTime> _adiadas = new();

    /// <summary>
    /// Verdadeiro se a tarefa de fundo (sincronização, backup, envio ao ERP, licença) deve esperar a próxima volta:
    /// só no muito leve, com venda em andamento, e por no máximo <see cref="AdiamentoMaximo"/> seguidos.
    /// </summary>
    public static bool AdiarTarefaDeFundo(string tarefa, DateTime? agora = null)
    {
        var hora = agora ?? DateTime.Now;
        lock (_adiadas)
        {
            if (!MuitoLeve || !VendaEmAndamento) { _adiadas.Remove(tarefa); return false; }
            if (!_adiadas.TryGetValue(tarefa, out var desde)) { _adiadas[tarefa] = hora; return true; }
            if (hora - desde < AdiamentoMaximo) return true;
            _adiadas.Remove(tarefa);   // passou do limite: roda agora
            return false;
        }
    }

    /// <summary>Animações em código só rodam no visual completo e com os "efeitos de animação" do Windows ligados.</summary>
    public static bool AnimacoesAtivas => !Leve && !Pausadas && SystemParameters.ClientAreaAnimation;

    /// <summary>Desliga as animações por um momento sem mudar o modo (capturas de tela mostram o estado final).</summary>
    public static bool Pausadas { get; set; }

    /// <summary>O que foi achado neste computador (lido uma vez).</summary>
    public static InfoComputador Computador => _info ??= Detectar();

    /// <summary>Chamado ao abrir o programa e quando a pessoa troca a opção nas Configurações.</summary>
    public static void Aplicar(ModoDesempenho modo)
    {
        Modo = modo;
        Leve = RegrasDeDesempenho.UsarLeve(modo, Computador);
        MuitoLeve = RegrasDeDesempenho.UsarMuitoLeve(modo, Computador);
        lock (_adiadas) _adiadas.Clear();
        if (Application.Current is not { } app) { Mudou?.Invoke(); return; }

        var mesclados = app.Resources.MergedDictionaries;
        if (Leve && _leve is null)
        {
            _leve = new ResourceDictionary { Source = CaminhoLeve };
            mesclados.Add(_leve);
        }
        else if (!Leve && _leve is not null)
        {
            mesclados.Remove(_leve);
            _leve = null;
        }
        Mudou?.Invoke();
    }

    private static FileSystemWatcher? _vigia;
    private static System.Threading.Timer? _espera;

    /// <summary>
    /// Fica de olho no arquivo de preferências: se o Nexus Hub (ou outra janela) trocar o desempenho, o modo novo vale na hora,
    /// sem reabrir o programa.
    /// </summary>
    /// <param name="caminho">O preferencias.json.</param>
    /// <param name="ler">Lê o modo gravado no arquivo.</param>
    public static void Vigiar(string caminho, Func<ModoDesempenho> ler)
    {
        try
        {
            var pasta = Path.GetDirectoryName(caminho)!;
            Directory.CreateDirectory(pasta);
            _vigia = new FileSystemWatcher(pasta, Path.GetFileName(caminho)) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
            void Mudou(object? _, FileSystemEventArgs __)
            {
                // o arquivo é gravado em duas etapas (temporário + troca): espera um instante e lê uma vez só
                _espera?.Dispose();
                _espera = new System.Threading.Timer(_ =>
                {
                    try
                    {
                        var modo = ler();
                        if (modo != Modo) Application.Current?.Dispatcher.BeginInvoke(() => Aplicar(modo));
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                }, null, 400, System.Threading.Timeout.Infinite);
            }
            _vigia.Changed += Mudou;
            _vigia.Created += Mudou;
            _vigia.Renamed += (s, e) => Mudou(s, e);
            _vigia.EnableRaisingEvents = true;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { }
    }

    private static InfoComputador Detectar()
    {
        var nucleos = Environment.ProcessorCount;
        var memoria = 8.0;
        try
        {
            var m = new MemoriaStatus { Tamanho = (uint)Marshal.SizeOf<MemoriaStatus>() };
            if (GlobalMemoryStatusEx(ref m)) memoria = m.TotalFisica / 1024.0 / 1024.0 / 1024.0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }

        // RenderCapability.Tier: 0 = sem aceleração de vídeo, 1 = parcial, 2 = completa.
        var video = RenderCapability.Tier >> 16 >= 2;
        return new InfoComputador(nucleos, Math.Round(memoria, 1), video);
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
