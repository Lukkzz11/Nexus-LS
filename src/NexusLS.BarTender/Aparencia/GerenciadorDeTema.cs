using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using NexusLS.Core.Services;
using Wpf.Ui.Appearance;

namespace NexusLS.BarTender.Aparencia;

/// <summary>
/// Tema Claro / Escuro / Automático. As telas usam os pincéis do Tokens.xaml (StaticResource), então o tema muda
/// a COR de cada pincel no lugar: tudo que já está na tela troca na hora, sem reabrir janelas. Os controles da
/// biblioteca WPF-UI trocam pelo ApplicationThemeManager. No Automático, acompanha o Windows e reage a mudança
/// feita enquanto o programa está aberto (SystemEvents.UserPreferenceChanged).
/// </summary>
public static class GerenciadorDeTema
{
    private static readonly Color Destaque = Color.FromRgb(0x00, 0x67, 0xB8);

    /// <summary>Paleta do modo escuro: chave do Tokens.xaml → cor. As chaves que não estão aqui ficam iguais nos dois temas.</summary>
    public static readonly IReadOnlyDictionary<string, string> PaletaEscura = new Dictionary<string, string>
    {
        ["CorFundo"] = "#10151D",
        ["CorPainel"] = "#161C25",
        ["CorMenu"] = "#0B1017",
        ["CorTexto"] = "#DDE3EA",
        ["CorTextoSuave"] = "#A9B2BF",
        ["CorBorda"] = "#262E3A",
        ["CorBordaCampo"] = "#353F4D",
        ["CorBordaForte"] = "#4B5563",
        ["CorLinhaGrade"] = "#1F2631",
        ["CorHover"] = "#1E2530",
        ["CorCabecalho"] = "#1A2029",
        ["CorPrimaria"] = "#2F7FC8",
        ["CorPrimariaHover"] = "#3A8BD4",
        ["CorPrimariaPressionada"] = "#2770B3",
        ["CorSelecao"] = "#1D3349",
        ["CorSelecaoSuave"] = "#18232F",
        ["CorFoco"] = "#3A8BD4",
        ["CorSobrePrimariaSuave"] = "#DBEAFE",
        ["CorMenuAtivo"] = "#18232F",
        ["CorMenuAtivoTexto"] = "#7DB6EA",
        ["CorSucesso"] = "#6DBE8A",
        ["CorPositivo"] = "#6DBE8A",
        ["CorPerigo"] = "#C2453D",
        ["CorPerigoHover"] = "#D0544B",
        ["CorPerigoPressionado"] = "#A93B34",
        ["CorNegativo"] = "#E07A74",
        ["CorAlerta"] = "#4A3A10",
        ["CorAviso"] = "#D9A55A",
        ["CorAvisoFundo"] = "#3A2D12",
        ["CorAtencaoFundo"] = "#40291A",
        ["CorAtencaoBorda"] = "#F97316",
        ["CorAtencaoTexto"] = "#FDBA74",
        ["CorSobreposicao"] = "#B305080D",
        ["CorBolhaWhats"] = "#005C4B",
        ["CorBolhaWhatsTexto"] = "#E9EDEF",
        ["CorColunaFundo"] = "#0D1218",
        // Paleta dos gráficos no escuro (web aprovada, rodada 3).
        ["CorSerieOutros"] = "#4A5463",
        ["CorSerie1"] = "#2F7FC8",
        ["CorSerie2"] = "#6FA3D6",
        ["CorSerie3"] = "#4FA79B",
        ["CorSerie4"] = "#C99A4E",
        ["CorSerie5"] = "#8391A5",
        ["CorSerie6"] = "#5C7F9E",
        ["CorSerie7"] = "#B57F87",
        // Menu lateral: já é escuro no tema claro; no escuro fica um tom mais fundo, igual ao Hub.
        ["CorMenuBorda"] = "#1A212C",
        ["CorMenuTexto"] = "#C3CCD8",
        ["CorMenuSuave"] = "#7A8699",
        ["CorMenuHover"] = "#0AFFFFFF",
        ["CorMenuItemAtivo"] = "#12FFFFFF",
        ["CorBarraTitulo"] = "#0B1017",
        // Pedidos: as cores das etapas são texto e faixa; no escuro precisam clarear para manter o contraste.
        ["CorEtapaNovo"] = "#5FA0DC",
        ["CorEtapaSeparacao"] = "#F59E0B",
        ["CorEtapaSeparado"] = "#A78BFA",
        ["CorEtapaPronto"] = "#2DD4BF",
        ["CorEtapaEntregue"] = "#4ADE80",
        // Cores só do Nexus Etiquetas.
        ["CorAvisoBorda"] = "#6B4F1D",
        ["CorAvisoTexto"] = "#D9A55A",
        ["CorDestaqueFundo"] = "#18232F",
        ["CorDestaqueBorda"] = "#2A4560",
        ["CorDestaqueTexto"] = "#7DB6EA",
        ["CorFundoMesa"] = "#0D1218",
        ["CorInformacaoFundo"] = "#14232E",
        ["CorInformacaoBorda"] = "#25465A",
        ["CorInformacaoTexto"] = "#6CB6E0",
        ["CorInformacaoTitulo"] = "#8CC4EA",
        ["CorSucessoFundo"] = "#15281D",
        ["CorSucessoBorda"] = "#2D5A3E",
        ["CorSucessoTexto"] = "#6DBE8A",
        ["CorSuperficieSuave"] = "#1A2029",
        ["CorSuperficieSubtil"] = "#1D2530",
        ["CorSuperficieHover"] = "#1E2530",
        ["CorSuperficieDestaque"] = "#212A36",
        ["CorTagExclusivaFundo"] = "#261C33",
        ["CorTagExclusivaBorda"] = "#6B4C8C",
        ["CorTagExclusivaTexto"] = "#C4A5E6",
    };

    private static readonly Dictionary<string, Color> _claras = new();
    private static ModoTema _modo = ModoTema.Automatico;
    private static CoresDaEmpresa _cores = CoresDaEmpresa.Padrao;
    private static bool _ouvindoWindows;

    /// <summary>As cores da empresa em uso (as mesmas do Nexus LS; vazio = padrão do Nexus).</summary>
    public static CoresDaEmpresa Cores => _cores;

    /// <summary>Azul do Nexus, ou a cor principal que a empresa escolheu (foco dos campos, abas da biblioteca).</summary>
    private static Color DestaqueDaEmpresa() =>
        TemaDaEmpresa.Normalizar(_cores.Principal) is { } hex ? (Color)ColorConverter.ConvertFromString(hex) : Destaque;

    /// <summary>Muda as cores da empresa e aplica na hora, no claro e no escuro.</summary>
    public static void DefinirCores(CoresDaEmpresa cores)
    {
        _cores = cores ?? CoresDaEmpresa.Padrao;
        Aplicar(EscuroAtivo);
    }

    /// <summary>Verdadeiro quando as cores escuras estão aplicadas agora.</summary>
    public static bool EscuroAtivo { get; private set; }

    public static ModoTema Modo => _modo;

    /// <summary>Avisa (na thread da tela) depois que o tema aplicado mudou.</summary>
    public static event Action<bool>? Mudou;

    /// <summary>Lê no registro se o Windows está com aplicativos no tema escuro (HKCU ... Themes\Personalize, AppsUseLightTheme).</summary>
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

    /// <summary>Chamado ao abrir o programa: aplica o tema guardado e passa a acompanhar o Windows.</summary>
    public static void Iniciar(ModoTema modo, CoresDaEmpresa? cores = null)
    {
        _cores = cores ?? CoresDaEmpresa.Padrao;
        if (!_ouvindoWindows)
        {
            _ouvindoWindows = true;
            SystemEvents.UserPreferenceChanged += AoMudarPreferenciaDoWindows;
            // Janelas novas (diálogos, relatórios) já nascem com a barra de título do tema atual.
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                new RoutedEventHandler((s, _) => PrepararJanela((Window)s)));
            if (Application.Current is { } app) app.Exit += (_, _) => SystemEvents.UserPreferenceChanged -= AoMudarPreferenciaDoWindows;
        }
        Definir(modo);
    }

    /// <summary>Muda o modo (escolha em Configurações > Aparência) e aplica na hora.</summary>
    public static void Definir(ModoTema modo)
    {
        _modo = modo;
        Reaplicar();
    }

    private static void AoMudarPreferenciaDoWindows(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (_modo != ModoTema.Automatico) return;
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)) return;
        // O evento chega numa thread de segundo plano: a troca de cores precisa rodar na thread da tela.
        Application.Current?.Dispatcher.BeginInvoke(new Action(Reaplicar));
    }

    private static void Reaplicar()
    {
        var escuro = RegrasDeTema.UsarEscuro(_modo, _modo == ModoTema.Automatico && WindowsEstaEscuro());
        Aplicar(escuro);
    }

    /// <summary>Aplica a paleta clara ou escura. Público para os testes (que escolhem o lado sem passar pelo Windows).</summary>
    public static void Aplicar(bool escuro)
    {
        var app = Application.Current;
        if (app is null) { EscuroAtivo = escuro; return; }

        var mudou = escuro != EscuroAtivo;
        EscuroAtivo = escuro;
        TrocarPinceis(app.Resources, escuro);
        try
        {
            var tema = escuro ? ApplicationTheme.Dark : ApplicationTheme.Light;
            ApplicationThemeManager.Apply(tema, Wpf.Ui.Controls.WindowBackdropType.None, updateAccent: false);
            ApplicationAccentColorManager.Apply(DestaqueDaEmpresa(), tema);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NullReferenceException)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Info("Tema: a biblioteca de controles não aceitou a troca: " + e.Message);
        }
        foreach (Window janela in app.Windows) AplicarBarraDeTitulo(janela, escuro);
        if (mudou) Mudou?.Invoke(escuro);
    }

    /// <summary>
    /// Troca cada pincel do Tokens.xaml por um novo com a cor do tema. As telas usam DynamicResource, então acompanham
    /// a troca na hora. (Não dá para só mudar a cor do pincel antigo: os estilos congelam os pincéis que usam.)
    /// O Tokens.xaml é mesclado em mais de um dicionário, por isso a troca vale para todas as cópias.
    /// </summary>
    private static void TrocarPinceis(ResourceDictionary raiz, bool escuro)
    {
        // Cada pincel: cor clara original → (escuro, se houver) → (cor da empresa, se houver). A da empresa vence.
        var empresa = TemaDaEmpresa.Derivar(_cores, escuro);
        foreach (var chave in PaletaEscura.Keys.Concat(empresa.Keys).Distinct())
        {
            if (!_claras.ContainsKey(chave))
            {
                if (Procurar(raiz, chave) is not SolidColorBrush original) continue;
                _claras[chave] = original.Color;
            }
            Color cor;
            if (empresa.TryGetValue(chave, out var daEmpresa)) cor = (Color)ColorConverter.ConvertFromString(daEmpresa);
            else if (escuro && PaletaEscura.TryGetValue(chave, out var hexEscuro)) cor = (Color)ColorConverter.ConvertFromString(hexEscuro);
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


    /// <summary>
    /// Toda janela nova ganha barra de título do tema e, se ninguém definiu fundo e cor de texto (os diálogos montados
    /// no código), passa a usar os do tema: assim não sobra janela branca no meio do tema escuro.
    /// </summary>
    private static void PrepararJanela(Window janela)
    {
        if (janela.ReadLocalValue(Window.BackgroundProperty) == DependencyProperty.UnsetValue)
            janela.SetResourceReference(Window.BackgroundProperty, "CorFundo");
        if (janela.ReadLocalValue(Window.ForegroundProperty) == DependencyProperty.UnsetValue)
            janela.SetResourceReference(Window.ForegroundProperty, "CorTexto");
        AplicarBarraDeTitulo(janela, EscuroAtivo);
    }

    // ---- Barra de título escura nas janelas comuns (a FluentWindow da biblioteca já cuida da dela) ----

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int atributo, ref int valor, int tamanho);

    private const int ModoEscuroImersivo = 20;

    public static void AplicarBarraDeTitulo(Window janela, bool escuro)
    {
        try
        {
            var hwnd = new WindowInteropHelper(janela).Handle;
            if (hwnd == IntPtr.Zero) return;
            var valor = escuro ? 1 : 0;
            _ = DwmSetWindowAttribute(hwnd, ModoEscuroImersivo, ref valor, sizeof(int));
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { /* Windows antigo: fica a barra clara */ }
    }
}
