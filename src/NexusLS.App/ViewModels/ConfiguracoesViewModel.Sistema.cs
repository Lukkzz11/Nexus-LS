using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Data;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

public record OpcaoZoom(string Texto, int Percentual)
{
    /// <summary>Nome curto do segmento (Menor, Normal, Maior…).</summary>
    public string Titulo => Percentual switch { < 100 => "Menor", 100 => "Normal", <= 110 => "Maior", <= 125 => "Bem maior", _ => "Enorme" };
}

public record OpcaoTema(string Texto, ModoTema Modo, string Titulo = "", string Descricao = "");

public record OpcaoDesempenho(string Texto, ModoDesempenho Modo, string Titulo = "", string Descricao = "");

public record AtalhoDeTeclado(string Tecla, string Funcao);

/// <summary>Abas Aparência, Vendas (preferências deste computador) e Sistema (onde ficam os dados, licença, atalhos).</summary>
public partial class ConfiguracoesViewModel
{
    private PreferenciasStore? _preferencias;
    private Action<double>? _aoMudarZoom;
    private bool _carregandoPreferencias;

    public IReadOnlyList<OpcaoZoom> Zooms { get; } = Preferencias.ZoomsPermitidos
        .Select(z => new OpcaoZoom(z == 100 ? "100% (normal)" : $"{z}%", z)).ToList();

    public IReadOnlyList<AtalhoDeTeclado> Atalhos { get; } = new AtalhoDeTeclado[]
    {
        new("F1", "Abrir o PDV (de qualquer tela)"),
        new("F2", "PDV: ir para a busca de produto"),
        new("Enter", "PDV: escolher o produto / fechar a venda (busca vazia)"),
        new("F10", "PDV: fechar a venda"),
        new("← →", "PDV: trocar tamanho, forma de pagamento ou tipo de desconto"),
        new("↑ ↓", "PDV: quantidade, parcelas ou linha de opções"),
        new("Espaço", "PDV (busca vazia): alternar varejo e atacado"),
        new("Del", "PDV: remover o item selecionado"),
        new("Esc", "Fechar a janela aberta"),
        new("Ctrl+S", "Salvar (nas Configurações)")
    };

    public IReadOnlyList<OpcaoTema> Temas { get; } = new OpcaoTema[]
    {
        new("Automático (segue o Windows)", ModoTema.Automatico, "Automático", "Segue o Windows (claro de dia, escuro se o Windows estiver escuro)."),
        new("Claro", ModoTema.Claro, "Claro", "Fundo claro. Melhor em loja bem iluminada."),
        new("Escuro", ModoTema.Escuro, "Escuro", "Fundo escuro, cansa menos a vista à noite.")
    };

    public IReadOnlyList<OpcaoDesempenho> Desempenhos { get; } = new OpcaoDesempenho[]
    {
        new("Automático (recomendado)", ModoDesempenho.Automatico, "Automático", "O Nexus olha o computador e escolhe. Recomendado."),
        new("Sempre leve", ModoDesempenho.Leve, "Sempre leve", "Sem animações, sombras e efeitos. Para computador fraco ou antigo."),
        new("Muito leve", ModoDesempenho.MuitoLeve, "Muito leve", "Tudo do leve, mais busca mais calma e listas menores. Para computador bem fraco (4 GB ou menos)."),
        new("Completo", ModoDesempenho.Completo, "Completo", "Com todas as animações. Para computador bom.")
    };

    /// <summary>A tela de verdade liga isto ao GerenciadorDeDesempenho; nos testes fica vazio.</summary>
    public Action<ModoDesempenho> AoMudarDesempenho { get; set; } = _ => { };

    /// <summary>"Computador: 4 núcleos, 8 GB, vídeo com aceleração → completo". A tela de verdade preenche; nos testes fica vazio.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SituacaoDesempenho))] private string _descricaoComputador = "";

    /// <summary>"Este computador: 4 núcleos · 8 GB de memória" (caixa da página Aparência).</summary>
    [ObservableProperty] private string _tituloComputador = "";

    [ObservableProperty] private OpcaoDesempenho? _desempenhoSelecionado;

    /// <summary>Menu lateral só com ícones. A tela de verdade liga <see cref="AoMudarMenuRecolhido"/> ao menu; nos testes fica vazio.</summary>
    [ObservableProperty] private bool _menuRecolhido;
    public Action<bool> AoMudarMenuRecolhido { get; set; } = _ => { };

    partial void OnMenuRecolhidoChanged(bool value)
    {
        if (_carregandoPreferencias || _preferencias is null) return;
        try
        {
            var p = _preferencias.Carregar();
            p.MenuRecolhido = value;
            _preferencias.Salvar(p);
            AoMudarMenuRecolhido(value);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MensagemPreferencias = "Não foi possível guardar o menu: " + ex.Message;
            MensagemPreferenciasEhErro = true;
        }
    }

    /// <summary>Mostra de verdade o que o modo leve está fazendo agora (usado na caixa "Este computador").</summary>
    public string SituacaoDesempenho => DesempenhoSelecionado?.Modo switch
    {
        ModoDesempenho.Leve => "Você escolheu manualmente. Agora: modo leve ligado.",
        ModoDesempenho.MuitoLeve => "Você escolheu manualmente. Agora: modo muito leve ligado.",
        ModoDesempenho.Completo => "Você escolheu manualmente. Agora: modo completo.",
        _ => DescricaoComputador.Contains("→ leve") ? "O Automático escolheu o modo leve para este computador." : "O Automático deixou completo: este computador aguenta."
    };

    /// <summary>A tela de verdade liga isto ao GerenciadorDeTema; nos testes fica vazio.</summary>
    public Action<ModoTema> AoMudarTema { get; set; } = _ => { };

    [ObservableProperty] private OpcaoTema? _temaSelecionado;
    [ObservableProperty] private OpcaoZoom? _zoomSelecionado;
    [ObservableProperty] private string _descontoPorPeca = "";
    [ObservableProperty] private string _mensagemPreferencias = "";
    [ObservableProperty] private bool _mensagemPreferenciasEhErro;

    public string PastaDeDados { get; private set; } = "";
    [ObservableProperty] private string _tamanhoDoBanco = "";
    [ObservableProperty] private string _licencaTexto = "";
    public bool TemPreferencias => _preferencias is not null;

    // ----- Marca do topo do menu (8.12) -----
    [ObservableProperty] private string _marcaNome = "";
    [ObservableProperty] private string _marcaSubtitulo = "";
    [ObservableProperty] private string _marcaLogoArquivo = "";
    [ObservableProperty] private string _mensagemMarca = "";
    [ObservableProperty] private bool _mensagemMarcaEhErro;
    public string MarcaLogoTexto => string.IsNullOrEmpty(MarcaLogoArquivo) ? "Logo do Nexus (padrão)" : "Logo da loja escolhida";
    partial void OnMarcaLogoArquivoChanged(string value) => OnPropertyChanged(nameof(MarcaLogoTexto));

    /// <summary>A tela escolheu um arquivo de imagem: confere, guarda e já mostra no menu.</summary>
    public void DefinirLogoMarca(string arquivo)
    {
        try
        {
            MarcaLogoArquivo = NexusLS.App.Aparencia.MarcaDoMenu.GuardarLogo(arquivo);
            SalvarMarca();
        }
        catch (RegraDeNegocioException ex) { MensagemMarcaEhErro = true; MensagemMarca = ex.Message; }
    }

    [RelayCommand]
    private void SalvarMarca()
    {
        if (_preferencias is null) return;
        try
        {
            var p = _preferencias.Carregar();
            p.MarcaNome = (MarcaNome ?? "").Trim();
            p.MarcaSubtitulo = (MarcaSubtitulo ?? "").Trim();
            p.MarcaLogo = MarcaLogoArquivo;
            _preferencias.Salvar(p);
            NexusLS.App.Aparencia.MarcaDoMenu.LimparAntigas(MarcaLogoArquivo);
            NexusLS.App.Aparencia.MarcaDoMenu.Aplicar(p);
            MensagemMarcaEhErro = false;
            MensagemMarca = "Marca do menu salva.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RegraDeNegocioException)
        {
            MensagemMarcaEhErro = true;
            MensagemMarca = "Não consegui salvar: " + ex.Message;
        }
    }

    [RelayCommand]
    private void UsarMarcaPadrao()
    {
        MarcaNome = "";
        MarcaSubtitulo = "";
        MarcaLogoArquivo = "";
        SalvarMarca();
        MensagemMarca = "Voltou para a marca padrão do Nexus.";
    }

    /// <summary>A tela abre a pasta no Explorer (o ViewModel não conhece processos do Windows).</summary>
    public Action<string> AbrirPasta { get; set; } = _ => { };

    /// <summary>Liga as preferências e os dados do sistema. <paramref name="aoMudarZoom"/> recebe o fator (1,0 = normal).</summary>
    public void UsarPreferencias(PreferenciasStore store, Action<double> aoMudarZoom, Func<string>? licenca = null, string? pastaDados = null)
    {
        _preferencias = store;
        _aoMudarZoom = aoMudarZoom;
        var p = store.Carregar();
        _carregandoPreferencias = true;
        ZoomSelecionado = Zooms.FirstOrDefault(z => z.Percentual == p.ZoomPercentual) ?? Zooms.First(z => z.Percentual == 100);
        TemaSelecionado = Temas.First(t => t.Modo == RegrasDeTema.Ler(p.Tema));
        DesempenhoSelecionado = Desempenhos.First(d => d.Modo == RegrasDeDesempenho.Ler(p.Desempenho));
        MenuRecolhido = p.MenuRecolhido;
        CarregarCores(p);
        MarcaNome = p.MarcaNome ?? "";
        MarcaSubtitulo = p.MarcaSubtitulo ?? "";
        MarcaLogoArquivo = p.MarcaLogo ?? "";
        DescontoPorPeca = Dinheiro.FormatarParaEdicao(p.DescontoPorPecaCentavos);
        _carregandoPreferencias = false;
        OnPropertyChanged(nameof(TemPreferencias));

        LicencaTexto = licenca?.Invoke() ?? "";
        try
        {
            var banco = CaminhoBanco.Padrao();
            PastaDeDados = pastaDados ?? Path.GetDirectoryName(banco)!;
            TamanhoDoBanco = File.Exists(banco) ? FormatarTamanho(new FileInfo(banco).Length) : "ainda não criado";
        }
        catch (IOException) { PastaDeDados = pastaDados ?? ""; }
        OnPropertyChanged(nameof(PastaDeDados));
    }

    public static string FormatarTamanho(long bytes) =>
        bytes < 1024 * 1024 ? $"{Math.Max(1, bytes / 1024)} KB" : $"{TextoBr.Numero(bytes / 1024.0 / 1024.0, "0.#")} MB";

    /// <summary>O zoom vale na hora e fica guardado; o resto das preferências só com o botão Salvar.</summary>
    partial void OnTemaSelecionadoChanged(OpcaoTema? value)
    {
        if (_carregandoPreferencias || value is null || _preferencias is null) return;
        try
        {
            var p = _preferencias.Carregar();
            p.Tema = value.Modo.ToString();
            _preferencias.Salvar(p);
            AoMudarTema(value.Modo);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MensagemPreferencias = "Não foi possível guardar o tema: " + ex.Message;
            MensagemPreferenciasEhErro = true;
        }
    }

    partial void OnDesempenhoSelecionadoChanged(OpcaoDesempenho? value)
    {
        OnPropertyChanged(nameof(SituacaoDesempenho));
        if (_carregandoPreferencias || value is null || _preferencias is null) return;
        try
        {
            var p = _preferencias.Carregar();
            p.Desempenho = value.Modo.ToString();
            _preferencias.Salvar(p);
            AoMudarDesempenho(value.Modo);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MensagemPreferencias = "Não foi possível guardar o desempenho: " + ex.Message;
            MensagemPreferenciasEhErro = true;
        }
    }

    partial void OnZoomSelecionadoChanged(OpcaoZoom? value)
    {
        if (_carregandoPreferencias || value is null || _preferencias is null) return;
        try
        {
            var p = _preferencias.Carregar();
            p.ZoomPercentual = value.Percentual;
            _preferencias.Salvar(p);
            _aoMudarZoom?.Invoke(value.Percentual / 100.0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MensagemPreferencias = "Não foi possível guardar o tamanho das telas: " + ex.Message;
            MensagemPreferenciasEhErro = true;
        }
    }

    [RelayCommand]
    private void SalvarPreferencias()
    {
        if (_preferencias is null) return;
        try
        {
            if (!Dinheiro.TentarConverter(DescontoPorPeca, out var centavos))
                throw new RegraDeNegocioException("Informe o desconto por peça em reais (ex.: 2,00).");
            var p = _preferencias.Carregar();
            p.DescontoPorPecaCentavos = centavos;
            _preferencias.Salvar(p);
            DescontoPorPeca = Dinheiro.FormatarParaEdicao(centavos);
            MensagemPreferencias = "Preferências salvas.";
            MensagemPreferenciasEhErro = false;
        }
        catch (RegraDeNegocioException ex)
        {
            MensagemPreferencias = ex.Message;
            MensagemPreferenciasEhErro = true;
        }
    }

    [RelayCommand]
    private void AbrirPastaDeDados()
    {
        if (!string.IsNullOrEmpty(PastaDeDados)) AbrirPasta(PastaDeDados);
    }

    /// <summary>Abre um programa do Windows; os testes trocam para não abrir o Hub de verdade.</summary>
    public Action<string> IniciarPrograma { get; set; } = exe => System.Diagnostics.Process.Start(
        new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! });

    [RelayCommand]
    public void AbrirAtualizador()
    {
        try
        {
            var pastaApp = AppContext.BaseDirectory;
            var caminhos = new[]
            {
                Path.Combine(pastaApp, "atualizador.exe"),
                @"C:\NexusLS\publicar\atualizador.exe"
            };
            var exe = caminhos.FirstOrDefault(File.Exists);
            if (exe != null)
            {
                IniciarPrograma(exe);
                return;
            }
            MensagemPreferencias = "O executável atualizador.exe não foi encontrado na pasta do sistema.";
            MensagemPreferenciasEhErro = true;
        }
        catch (Exception ex)
        {
            MensagemPreferencias = "Não foi possível abrir o atualizador: " + ex.Message;
            MensagemPreferenciasEhErro = true;
        }
    }

    [RelayCommand]
    public void AbrirPortalWeb()
    {
        MensagemPreferencias = "Utilize o botão 'Abrir Atualizador / Ativador' para gerenciar sua licença e atualizações.";
        MensagemPreferenciasEhErro = false;
    }
}
