using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using NexusLS.Core.Services;

namespace NexusLS.Atualizador;

/// <summary>
/// Tema do Hub: claro, escuro ou automático (segue o Windows), mais as cores da empresa, lidas do mesmo
/// preferencias.json do Nexus LS. As telas usam DynamicResource nos pincéis do Tokens.xaml, então a troca
/// vale na hora. Mesmo desenho do gerenciador do Nexus Etiquetas.
/// </summary>
public static class GerenciadorDeTema
{
    /// <summary>Paleta escura: chave do Tokens.xaml → cor. O que não está aqui fica igual nos dois temas.</summary>
    private static readonly IReadOnlyDictionary<string, string> PaletaEscura = new Dictionary<string, string>
    {
        ["CorFundo"] = "#10151D", ["CorPainel"] = "#161C25", ["CorMenu"] = "#161C25", ["CorMenuLateral"] = "#0B1017",
        ["CorTexto"] = "#DDE3EA", ["CorTextoSuave"] = "#A9B2BF", ["CorTextoMedio"] = "#C3CCD8",
        ["CorBorda"] = "#262E3A", ["CorBordaCampo"] = "#353F4D", ["CorBordaForte"] = "#4B5563", ["CorLinhaGrade"] = "#1F2631",
        ["CorHover"] = "#1E2530", ["CorCabecalho"] = "#1A2029", ["CorColunaFundo"] = "#0D1218", ["CorBarraTitulo"] = "#0B1017",
        ["CorPrimaria"] = "#2F7FC8", ["CorPrimariaHover"] = "#3A8BD4", ["CorPrimariaPressionada"] = "#2770B3",
        ["CorSelecao"] = "#1D3349", ["CorSelecaoSuave"] = "#18232F", ["CorFoco"] = "#3A8BD4",
        ["CorMenuAtivo"] = "#18232F", ["CorMenuAtivoTexto"] = "#7DB6EA",
        ["CorSucesso"] = "#6DBE8A", ["CorPositivo"] = "#6DBE8A", ["CorSucessoFundo"] = "#15281D", ["CorSucessoBorda"] = "#2D5A3E",
        ["CorPerigo"] = "#C2453D", ["CorPerigoHover"] = "#D0544B", ["CorPerigoPressionado"] = "#A93B34", ["CorNegativo"] = "#E07A74", ["CorPerigoFundo"] = "#3A1B1A",
        ["CorAviso"] = "#D9A55A", ["CorAvisoFundo"] = "#3A2D12", ["CorAvisoBorda"] = "#6B4F1D",
        ["CorAtencaoFundo"] = "#40291A", ["CorAtencaoBorda"] = "#F97316", ["CorAtencaoTexto"] = "#FDBA74",
        ["CorDestaqueFundo"] = "#18232F", ["CorDestaqueBorda"] = "#2A4560", ["CorDestaqueTexto"] = "#7DB6EA",
    };

    private static readonly Dictionary<string, Color> _claras = new();
    private static ModoTema _modo = ModoTema.Automatico;
    private static CoresDaEmpresa _cores = CoresDaEmpresa.Padrao;
    private static bool _ouvindoWindows;

    public static bool EscuroAtivo { get; private set; }

    /// <summary>Lê o preferencias.json e aplica tema e cores. Chamado ao abrir o Hub.</summary>
    public static void IniciarDasPreferencias()
    {
        try
        {
            var prefs = new PreferenciasStore(PreferenciasStore.CaminhoPadrao()).Carregar();
            Iniciar(RegrasDeTema.Ler(prefs.Tema), prefs.Cores);
            Vigiar(PreferenciasStore.CaminhoPadrao());
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Iniciar(ModoTema.Automatico, null);
        }
    }

    private static System.IO.FileSystemWatcher? _vigia;
    private static System.Windows.Threading.DispatcherTimer? _espera;

    /// <summary>Quando o Nexus LS muda tema/cores, o Hub acompanha sem reabrir.</summary>
    private static void Vigiar(string caminho)
    {
        try
        {
            var pasta = System.IO.Path.GetDirectoryName(caminho);
            if (_vigia is not null || string.IsNullOrEmpty(pasta) || !System.IO.Directory.Exists(pasta)) return;
            _vigia = new System.IO.FileSystemWatcher(pasta, System.IO.Path.GetFileName(caminho)) { NotifyFilter = System.IO.NotifyFilters.LastWrite | System.IO.NotifyFilters.FileName | System.IO.NotifyFilters.Size };
            System.IO.FileSystemEventHandler aoMudar = (_, _) => Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                // Espera o arquivo terminar de ser gravado (vários eventos seguidos viram um só).
                _espera ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                _espera.Tick -= Recarregar; _espera.Tick += Recarregar;
                _espera.Stop(); _espera.Start();
            }));
            _vigia.Changed += aoMudar; _vigia.Created += aoMudar; _vigia.Renamed += (s, e) => aoMudar(s, e);
            _vigia.EnableRaisingEvents = true;
        }
        catch (Exception e) when (e is ArgumentException or System.IO.IOException or UnauthorizedAccessException) { }
    }

    private static void Recarregar(object? sender, EventArgs e)
    {
        _espera?.Stop();
        try
        {
            var prefs = new PreferenciasStore(PreferenciasStore.CaminhoPadrao()).Carregar();
            _cores = prefs.Cores;
            _modo = RegrasDeTema.Ler(prefs.Tema);
            Reaplicar();
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
    }

    public static void Iniciar(ModoTema modo, CoresDaEmpresa? cores = null)
    {
        _cores = cores ?? CoresDaEmpresa.Padrao;
        if (!_ouvindoWindows)
        {
            _ouvindoWindows = true;
            SystemEvents.UserPreferenceChanged += AoMudarPreferenciaDoWindows;
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                new RoutedEventHandler((s, _) => PrepararJanela((Window)s)));
            if (Application.Current is { } app) app.Exit += (_, _) => SystemEvents.UserPreferenceChanged -= AoMudarPreferenciaDoWindows;
        }
        _modo = modo;
        Reaplicar();
    }

    public static bool WindowsEstaEscuro()
    {
        try
        {
            using var chave = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return RegrasDeTema.WindowsEscuroPeloRegistro(chave?.GetValue("AppsUseLightTheme"));
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return false;
        }
    }

    private static void AoMudarPreferenciaDoWindows(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (_modo != ModoTema.Automatico) return;
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)) return;
        Application.Current?.Dispatcher.BeginInvoke(new Action(Reaplicar));
    }

    private static void Reaplicar() =>
        Aplicar(RegrasDeTema.UsarEscuro(_modo, _modo == ModoTema.Automatico && WindowsEstaEscuro()));

    /// <summary>Aplica a paleta clara ou escura (público para os testes e para a captura de prints).</summary>
    public static void Aplicar(bool escuro)
    {
        var app = Application.Current;
        if (app is null) { EscuroAtivo = escuro; return; }
        EscuroAtivo = escuro;
        TrocarPinceis(app.Resources, escuro);
        foreach (Window janela in app.Windows) AplicarBarraDeTitulo(janela, escuro);
    }

    private static void TrocarPinceis(ResourceDictionary raiz, bool escuro)
    {
        var empresa = TemaDaEmpresa.Derivar(_cores, escuro).ToDictionary(p => p.Key, p => p.Value);
        // A cor de menu da empresa vale para o menu lateral escuro do Hub.
        if (empresa.TryGetValue("CorMenu", out var menu)) empresa["CorMenuLateral"] = menu;
        empresa.Remove("CorMenu");   // CorMenu no Hub é o fundo das caixinhas claras, não o menu lateral

        foreach (var chave in PaletaEscura.Keys.Concat(empresa.Keys).Distinct())
        {
            if (!_claras.ContainsKey(chave))
            {
                if (Procurar(raiz, chave) is not SolidColorBrush original) continue;
                _claras[chave] = original.Color;
            }
            Color cor;
            if (empresa.TryGetValue(chave, out var daEmpresa)) cor = (Color)ColorConverter.ConvertFromString(daEmpresa);
            else if (escuro && PaletaEscura.TryGetValue(chave, out var hex)) cor = (Color)ColorConverter.ConvertFromString(hex);
            else cor = _claras[chave];
            var novo = new SolidColorBrush(cor);
            novo.Freeze();
            Substituir(raiz, chave, novo, new HashSet<ResourceDictionary>());
        }
    }

    private static object? Procurar(ResourceDictionary recursos, string chave)
    {
        if (recursos.Contains(chave)) return recursos[chave];
        foreach (var filho in recursos.MergedDictionaries)
            if (Procurar(filho, chave) is { } achou) return achou;
        return null;
    }

    private static void Substituir(ResourceDictionary recursos, string chave, Brush novo, HashSet<ResourceDictionary> vistos)
    {
        if (!vistos.Add(recursos)) return;
        if (recursos.Contains(chave) && recursos[chave] is SolidColorBrush) recursos[chave] = novo;
        foreach (var filho in recursos.MergedDictionaries) Substituir(filho, chave, novo, vistos);
    }

    private static void PrepararJanela(Window janela)
    {
        if (janela.ReadLocalValue(Window.BackgroundProperty) == DependencyProperty.UnsetValue)
            janela.SetResourceReference(Window.BackgroundProperty, "CorFundo");
        AplicarBarraDeTitulo(janela, EscuroAtivo);
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int atributo, ref int valor, int tamanho);

    public static void AplicarBarraDeTitulo(Window janela, bool escuro)
    {
        try
        {
            var hwnd = new WindowInteropHelper(janela).Handle;
            if (hwnd == IntPtr.Zero) return;
            var valor = escuro ? 1 : 0;
            _ = DwmSetWindowAttribute(hwnd, 20, ref valor, sizeof(int));
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
    }
}
