using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using NexusLS.Catalogo.Aparencia;
using NexusLS.Catalogo.Models;
using NexusLS.Catalogo.Services;

namespace NexusLS.Catalogo.ViewModels;

public sealed class PendenciaSaude
{
    public bool Ok { get; init; }
    public string Texto { get; init; } = "";
    public string RotuloAcao { get; init; } = "";
    public string Destino { get; init; } = "";
}

public sealed class BarraVisitaDia
{
    public string Dia { get; init; } = "";
    public int Visitas { get; init; }
    public double AlturaPx { get; init; }
}

public partial class MainViewModel : ObservableObject
{
    private readonly EstudioCatalogoService _servico;
    private readonly Stack<string> _pilhaDesfazer = new();

    public IReadOnlyList<ModeloVisualPreset> Modelos => EstudioCatalogoService.ModelosPadrao;
    public IReadOnlyList<string> StatusPedidoOpcoes { get; } = new[] { "Novo", "Em separação", "Pronto", "Enviado ao PDV" };
    public IReadOnlyList<string> SelosProdutoOpcoes { get; } = new[] { "", "Mais vendido", "Novo", "Últimas peças" };
    public IReadOnlyList<string> FontesOpcoes { get; } = new[] { "Segoe UI", "Georgia", "Trebuchet MS", "Calibri" };
    public IReadOnlyList<string> ProvedoresHospedagem { get; } = new[] { "Vercel", "Netlify", "Exportar ZIP (manual)" };
    public IReadOnlyList<string> PaletaDestaques { get; } = new[] { "#0067B8", "#0F766E", "#15803D", "#9A3412", "#DC2626", "#7C3AED", "#111827", "#0284C7" };

    [ObservableProperty] private ConfiguracaoHospedagem _hospedagem = new();
    [ObservableProperty] private string _statusDeployTexto = "";
    private readonly DeployNuvemService _deploy = new();

    [ObservableProperty] private string _telaAtual = "Inicio";
    [ObservableProperty] private string _tituloTela = "Painel do Catálogo";
    [ObservableProperty] private string _subtituloTela = "Saúde da vitrine, acessos da semana e ações rápidas";
    [ObservableProperty] private string _abaEditor = "Modelos";
    [ObservableProperty] private string _dispositivoPrevia = "PC";
    [ObservableProperty] private double _larguraPrevia = 860;
    [ObservableProperty] private bool _visaoAtacadoPrevia;
    [ObservableProperty] private string _abaMateriais = "Pdf";
    [ObservableProperty] private string _formatoArte = "Story";
    [ObservableProperty] private string _modoProdutos = "Lista";
    [ObservableProperty] private string _filtroProdutos = "Todos";
    [ObservableProperty] private string _buscaProdutos = "";
    [ObservableProperty] private bool _ocultarZerados = true;
    [ObservableProperty] private bool _temaEscuro;
    [ObservableProperty] private bool _bancoConectado;
    [ObservableProperty] private bool _temAlteracoesPendentes;
    [ObservableProperty] private bool _publicando;
    [ObservableProperty] private int _progressoPublicacao;
    [ObservableProperty] private string _mensagemToast = "";
    [ObservableProperty] private bool _mostrarToast;
    [ObservableProperty] private string _modeloAtivoId = "clean";
    [ObservableProperty] private string _novoSnapshotNome = "";
    [ObservableProperty] private BitmapSource? _qrCodeImagem;

    [ObservableProperty] private CoresVitrine _cores = new();
    [ObservableProperty] private LayoutVitrine _layout = new();
    [ObservableProperty] private IdentidadeLoja _loja = new();
    [ObservableProperty] private ConfiguracaoAtacado _atacado = new();
    [ObservableProperty] private ConfiguracaoPdf _pdf = new();

    [ObservableProperty] private PedidoCatalogo? _pedidoSelecionado;
    [ObservableProperty] private ProdutoCatalogoItem? _produtoArteSelecionado;

    public ObservableCollection<BlocoVitrine> Blocos { get; } = new();
    public ObservableCollection<CampanhaCatalogo> Campanhas { get; } = new();
    public ObservableCollection<CupomCatalogo> Cupons { get; } = new();
    public ObservableCollection<PedidoCatalogo> Pedidos { get; } = new();
    public ObservableCollection<SnapshotVitrine> Snapshots { get; } = new();
    public ObservableCollection<RegistroPublicacao> HistoricoPublicacoes { get; } = new();
    public ObservableCollection<ProdutoCatalogoItem> TodosProdutos { get; } = new();
    public ObservableCollection<ProdutoCatalogoItem> ProdutosFiltrados { get; } = new();
    public ObservableCollection<ProdutoCatalogoItem> ProdutosPrevia { get; } = new();
    public ObservableCollection<ProdutoCatalogoItem> TopProdutos { get; } = new();
    public ObservableCollection<string> MudancasPendentes { get; } = new();
    public ObservableCollection<PendenciaSaude> PendenciasSaude { get; } = new();
    public ObservableCollection<BarraVisitaDia> VisitasSemana { get; } = new()
    {
        new() { Dia = "Seg", Visitas = 142, AlturaPx = 44 },
        new() { Dia = "Ter", Visitas = 188, AlturaPx = 58 },
        new() { Dia = "Qua", Visitas = 164, AlturaPx = 51 },
        new() { Dia = "Qui", Visitas = 219, AlturaPx = 68 },
        new() { Dia = "Sex", Visitas = 275, AlturaPx = 86 },
        new() { Dia = "Sáb", Visitas = 318, AlturaPx = 100 },
        new() { Dia = "Dom", Visitas = 246, AlturaPx = 77 }
    };

    public bool PodeDesfazer => _pilhaDesfazer.Count > 0;
    public int SaudePercentual => PendenciasSaude.Count == 0 ? 100 : (int)Math.Round(PendenciasSaude.Count(p => p.Ok) * 100.0 / PendenciasSaude.Count);
    public int TotalPedidosNovos => Pedidos.Count(p => p.Status == "Novo");
    public int TotalSelecionados => TodosProdutos.Count(p => p.Selecionado);
    public bool TemSelecionados => TotalSelecionados > 0;
    public string VersaoApp { get; } =
        System.Reflection.Assembly.GetExecutingAssembly().GetName().Version is { } v
            ? $"v{v.Major}.{v.Minor}.{v.Build}"
            : "v1.2.158";
    public string TituloJanela => $"Nexus Catálogo {VersaoApp} · Construtor de Site, Vitrine & Deploy";
    public string RotuloTema => TemaEscuro ? "Tema escuro" : "Tema claro";
    public string StatusBancoTexto => BancoConectado ? "Banco local do Nexus LS conectado" : "Modo demonstração (sem nexus.db)";
    public string LinkPublico => string.IsNullOrWhiteSpace(Loja.Dominio)
        ? "https://catalogo.minhaloja.com.br"
        : (Loja.Dominio.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? Loja.Dominio.Trim() : $"https://{Loja.Dominio.Trim()}");

    public MainViewModel() : this(new EstudioCatalogoService()) { }

    public MainViewModel(EstudioCatalogoService servico)
    {
        _servico = servico;
        CarregarEstadoInicial();
    }

    private void CarregarEstadoInicial()
    {
        var salvo = _servico.CarregarEstado();
        ModeloAtivoId = salvo.ModeloId;
        OcultarZerados = salvo.OcultarZerados;
        TemaEscuro = salvo.TemaEscuro;
        Cores = salvo.Cores;
        Layout = salvo.Layout;
        Loja = salvo.Loja;
        Hospedagem = salvo.Hospedagem ?? new ConfiguracaoHospedagem();
        Atacado = salvo.Atacado;
        Pdf = salvo.Pdf;

        Blocos.Clear(); foreach (var b in salvo.Blocos) Blocos.Add(b);
        Campanhas.Clear(); foreach (var c in salvo.Campanhas) Campanhas.Add(c);
        Cupons.Clear(); foreach (var c in salvo.Cupons) Cupons.Add(c);
        Pedidos.Clear(); foreach (var p in salvo.Pedidos) Pedidos.Add(p);
        Snapshots.Clear(); foreach (var s in salvo.Snapshots) Snapshots.Add(s);
        HistoricoPublicacoes.Clear(); foreach (var h in salvo.HistoricoPublicacoes) HistoricoPublicacoes.Add(h);
        PedidoSelecionado = Pedidos.FirstOrDefault();

        Loja.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IdentidadeLoja.Dominio))
            {
                OnPropertyChanged(nameof(LinkPublico));
                AtualizarQrCode();
            }
        };

        GerenciadorDeTema.Aplicar(TemaEscuro);
        AtualizarQrCode();
        _ = CarregarProdutosAsync(salvo.SelosPorProduto);
    }

    public async Task CarregarProdutosAsync(Dictionary<string, string>? selos = null)
    {
        var (produtos, conectado, nomeBanco, telBanco, endBanco) = await _servico.CarregarDoBancoLocalAsync(selos ?? new());
        BancoConectado = conectado;
        OnPropertyChanged(nameof(StatusBancoTexto));

        if (!string.IsNullOrWhiteSpace(nomeBanco) && Loja.Nome == "Minha Loja")
            Loja.Nome = nomeBanco;
        if (!string.IsNullOrWhiteSpace(telBanco) && string.IsNullOrWhiteSpace(Loja.Telefone))
            Loja.Telefone = telBanco;
        if (!string.IsNullOrWhiteSpace(endBanco) && string.IsNullOrWhiteSpace(Loja.Endereco))
            Loja.Endereco = endBanco;

        TodosProdutos.Clear();
        foreach (var p in produtos)
        {
            p.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ProdutoCatalogoItem.Selecionado))
                {
                    OnPropertyChanged(nameof(TotalSelecionados));
                    OnPropertyChanged(nameof(TemSelecionados));
                }
                else if (e.PropertyName is nameof(ProdutoCatalogoItem.Visivel) or nameof(ProdutoCatalogoItem.Destaque)
                         or nameof(ProdutoCatalogoItem.PrecoPromocional) or nameof(ProdutoCatalogoItem.Selo))
                {
                    MarcarPendencia($"Produto \"{p.Nome}\" atualizado");
                    AtualizarListasDerivadas();
                }
            };
            TodosProdutos.Add(p);
        }

        ProdutoArteSelecionado = TodosProdutos.FirstOrDefault();
        AtualizarListasDerivadas();
    }

    partial void OnBuscaProdutosChanged(string value) => AtualizarListasDerivadas();
    partial void OnFiltroProdutosChanged(string value) => AtualizarListasDerivadas();
    partial void OnOcultarZeradosChanged(bool value)
    {
        MarcarPendencia("Regra de estoque zerado alterada");
        AtualizarListasDerivadas();
    }

    public void AtualizarListasDerivadas()
    {
        ProdutosFiltrados.Clear();
        foreach (var p in TodosProdutos)
        {
            if (FiltroProdutos == "Destaques" && !p.Destaque) continue;
            if (FiltroProdutos == "Promocao" && !p.TemPromocao) continue;
            if (FiltroProdutos == "SemFoto" && p.TemFoto) continue;
            if (FiltroProdutos == "Zerados" && p.Estoque > 0) continue;
            if (!string.IsNullOrWhiteSpace(BuscaProdutos) &&
                !p.Nome.Contains(BuscaProdutos, StringComparison.OrdinalIgnoreCase) &&
                !p.Referencia.Contains(BuscaProdutos, StringComparison.OrdinalIgnoreCase))
                continue;
            ProdutosFiltrados.Add(p);
        }

        ProdutosPrevia.Clear();
        foreach (var p in TodosProdutos
            .Where(p => p.Visivel && (!OcultarZerados || p.Estoque > 0))
            .OrderByDescending(p => p.Destaque)
            .Take(8))
        {
            ProdutosPrevia.Add(p);
        }

        TopProdutos.Clear();
        foreach (var p in TodosProdutos.OrderByDescending(p => p.Cliques).Take(4))
            TopProdutos.Add(p);

        RecalcularSaude();
    }

    private void RecalcularSaude()
    {
        PendenciasSaude.Clear();
        var semFoto = TodosProdutos.Count(p => p.Visivel && !p.TemFoto);
        var zeradosVis = TodosProdutos.Count(p => p.Visivel && p.Estoque == 0 && !OcultarZerados);

        PendenciasSaude.Add(new PendenciaSaude
        {
            Ok = semFoto == 0,
            Texto = semFoto == 0 ? "Todos os produtos visíveis têm foto" : $"{semFoto} produto(s) visível(is) sem foto",
            RotuloAcao = "Ver produtos",
            Destino = "SemFoto"
        });
        PendenciasSaude.Add(new PendenciaSaude
        {
            Ok = zeradosVis == 0,
            Texto = zeradosVis == 0 ? "Peças sem estoque ocultadas automaticamente" : $"{zeradosVis} peça(s) com estoque zero na vitrine",
            RotuloAcao = "Ocultar zerados",
            Destino = "OcultarZerados"
        });
        PendenciasSaude.Add(new PendenciaSaude
        {
            Ok = !string.IsNullOrWhiteSpace(Loja.Dominio),
            Texto = "Domínio próprio e Placa QR Code prontos",
            RotuloAcao = "Configurar",
            Destino = "Loja"
        });
        PendenciasSaude.Add(new PendenciaSaude
        {
            Ok = !TemAlteracoesPendentes,
            Texto = TemAlteracoesPendentes ? $"{Math.Max(1, MudancasPendentes.Count)} alteração(ões) aguardando publicação" : "Catálogo online sincronizado",
            RotuloAcao = "Publicar",
            Destino = "Publicacao"
        });
        OnPropertyChanged(nameof(SaudePercentual));
    }

    private void EmpilharDesfazer()
    {
        _pilhaDesfazer.Push(JsonSerializer.Serialize(new { ModeloAtivoId, Cores, Layout }));
        OnPropertyChanged(nameof(PodeDesfazer));
    }

    private void MarcarPendencia(string descricao)
    {
        TemAlteracoesPendentes = true;
        if (!MudancasPendentes.Contains(descricao))
            MudancasPendentes.Insert(0, descricao);
        RecalcularSaude();
    }

    private void AtualizarQrCode()
    {
        try { QrCodeImagem = QrCodeService.GerarBitmap(LinkPublico, 260); }
        catch { /* fallback */ }
    }

    private async void ExibirToast(string texto)
    {
        MensagemToast = texto;
        MostrarToast = true;
        await Task.Delay(2600);
        if (MensagemToast == texto) MostrarToast = false;
    }

    [RelayCommand]
    private void Navegar(string tela)
    {
        TelaAtual = tela;
        (TituloTela, SubtituloTela) = tela switch
        {
            "Pedidos" => ("Pedidos recebidos", "Orçamentos e pedidos vindos do catálogo prontos para separar ou enviar ao PDV"),
            "Editor" => ("Estúdio visual", "Modelos, cores, layout, blocos e versões com pré-visualização ao vivo"),
            "Campanhas" => ("Campanhas e coleções", "Liquidações agendadas, descontos por categoria e links exclusivos"),
            "Produtos" => ("Produtos e fotos", "Gestão em massa, regra de estoque zerado e visualização em lista ou grade"),
            "Materiais" => ("PDF e Artes (WhatsApp / Stories)", "Exporte o catálogo em PDF e gere cards PNG prontos para postar"),
            "Vendas" => ("Atacado, cupons e regras", "Tabela progressiva de atacado, cupons e proteção por senha"),
            "Loja" => ("Loja, domínio e Placa QR Code", "Identidade da loja, endereço público e display pronto para o balcão"),
            "Publicacao" => ("Hospedagem, Domínio e Deploy", "Gere o site completo e suba com 1 clique na Vercel, Netlify ou ZIP"),
            _ => ("Painel do Catálogo", "Saúde da vitrine, acessos da semana e ações rápidas")
        };
    }

    [RelayCommand]
    private void ExecutarPendencia(string destino)
    {
        if (destino == "SemFoto") { FiltroProdutos = "SemFoto"; Navegar("Produtos"); }
        else if (destino == "OcultarZerados") { OcultarZerados = true; ExibirToast("Peças zeradas ocultadas automaticamente."); }
        else Navegar(destino);
    }

    [RelayCommand]
    private void AlternarTema()
    {
        TemaEscuro = !TemaEscuro;
        GerenciadorDeTema.Aplicar(TemaEscuro);
        OnPropertyChanged(nameof(RotuloTema));
        SalvarLocalSilencioso();
    }

    [RelayCommand]
    private void TrocarAbaEditor(string aba) => AbaEditor = aba;

    [RelayCommand]
    private void TrocarDispositivo(string disp)
    {
        DispositivoPrevia = disp;
        LarguraPrevia = disp switch { "Celular" => 380, "Tablet" => 680, _ => 880 };
    }

    [RelayCommand]
    private void TrocarVisaoPrevia(string visao) => VisaoAtacadoPrevia = visao == "Atacado";

    [RelayCommand]
    private void TrocarAbaMateriais(string aba) => AbaMateriais = aba;

    [RelayCommand]
    private void TrocarFormatoArte(string fmt) => FormatoArte = fmt;

    [RelayCommand]
    private void TrocarModoProdutos(string modo) => ModoProdutos = modo;

    [RelayCommand]
    private void FiltrarProdutos(string filtro) => FiltroProdutos = filtro;

    [RelayCommand]
    private void AplicarModelo(string modeloId)
    {
        var preset = Modelos.FirstOrDefault(m => m.Id == modeloId);
        if (preset is null) return;
        EmpilharDesfazer();
        ModeloAtivoId = preset.Id;
        Cores = preset.Cores.Clonar();
        Layout.Raio = preset.Raio;
        Layout.ColunasPc = preset.ColunasPc;
        Layout.Espacamento = preset.Espacamento;
        Layout.Fonte = preset.Fonte;
        MarcarPendencia($"Modelo visual \"{preset.Nome}\" aplicado");
        ExibirToast($"Modelo \"{preset.Nome}\" aplicado.");
    }

    [RelayCommand]
    private void Desfazer()
    {
        if (_pilhaDesfazer.Count == 0) return;
        var snap = JsonDocument.Parse(_pilhaDesfazer.Pop()).RootElement;
        ModeloAtivoId = snap.GetProperty(nameof(ModeloAtivoId)).GetString() ?? "clean";
        Cores = JsonSerializer.Deserialize<CoresVitrine>(snap.GetProperty(nameof(Cores)).GetRawText()) ?? new();
        Layout = JsonSerializer.Deserialize<LayoutVitrine>(snap.GetProperty(nameof(Layout)).GetRawText()) ?? new();
        OnPropertyChanged(nameof(PodeDesfazer));
        ExibirToast("Última alteração desfeita.");
    }

    [RelayCommand]
    private void MoverBlocoCima(BlocoVitrine? bloco)
    {
        if (bloco is null) return;
        var idx = Blocos.IndexOf(bloco);
        if (idx <= 0) return;
        Blocos.Move(idx, idx - 1);
        MarcarPendencia("Ordem dos blocos da vitrine alterada");
    }

    [RelayCommand]
    private void MoverBlocoBaixo(BlocoVitrine? bloco)
    {
        if (bloco is null) return;
        var idx = Blocos.IndexOf(bloco);
        if (idx < 0 || idx >= Blocos.Count - 1) return;
        Blocos.Move(idx, idx + 1);
        MarcarPendencia("Ordem dos blocos da vitrine alterada");
    }

    [RelayCommand]
    private void SalvarSnapshot()
    {
        var nome = string.IsNullOrWhiteSpace(NovoSnapshotNome) ? $"Versão {DateTime.Now:dd/MM HH:mm}" : NovoSnapshotNome.Trim();
        Snapshots.Insert(0, new SnapshotVitrine
        {
            Nome = nome,
            CriadoEm = DateTime.Now.ToString("dd/MM HH:mm"),
            ModeloId = ModeloAtivoId,
            Cores = Cores.Clonar()
        });
        NovoSnapshotNome = "";
        SalvarLocalSilencioso();
        ExibirToast($"Versão \"{nome}\" salva.");
    }

    [RelayCommand]
    private void RestaurarSnapshot(SnapshotVitrine? snap)
    {
        if (snap is null) return;
        EmpilharDesfazer();
        ModeloAtivoId = snap.ModeloId;
        Cores = snap.Cores.Clonar();
        MarcarPendencia($"Versão \"{snap.Nome}\" restaurada");
        ExibirToast($"Versão \"{snap.Nome}\" restaurada.");
    }

    [RelayCommand]
    private void NovaCampanha()
    {
        var n = Campanhas.Count + 1;
        Campanhas.Insert(0, new CampanhaCatalogo
        {
            Nome = $"Oferta Relâmpago #{n}",
            Slug = $"oferta-{n}",
            Ativa = true,
            DescontoPercentual = 20,
            Categoria = "Todas",
            Periodo = $"{DateTime.Today:dd/MM/yyyy} → {DateTime.Today.AddDays(5):dd/MM/yyyy}",
            Selo = "-20% Hoje"
        });
        MarcarPendencia("Nova campanha criada");
        ExibirToast("Campanha criada!");
    }

    [RelayCommand]
    private void NovoCupom()
    {
        var cod = $"NEXUS{Random.Shared.Next(10, 99)}";
        Cupons.Insert(0, new CupomCatalogo
        {
            Codigo = cod,
            Descricao = "10% OFF promocional",
            ValorMinimo = 150m,
            Ativo = true
        });
        MarcarPendencia($"Cupom {cod} criado");
        ExibirToast($"Cupom {cod} criado!");
    }

    [RelayCommand]
    private void AcaoMassa(string acao)
    {
        var alvos = TodosProdutos.Where(p => p.Selecionado).ToList();
        if (alvos.Count == 0) return;
        foreach (var p in alvos)
        {
            if (acao == "Promo10") p.PrecoPromocional = Math.Round(p.PrecoVarejo * 0.90m, 2);
            else if (acao == "LimparPromo") p.PrecoPromocional = 0m;
            else if (acao == "Destaque") p.Destaque = true;
            else if (acao == "Ocultar") p.Visivel = false;
            p.Selecionado = false;
        }
        OnPropertyChanged(nameof(TotalSelecionados));
        OnPropertyChanged(nameof(TemSelecionados));
        SalvarLocalSilencioso();
        ExibirToast($"Alteração aplicada em {alvos.Count} produto(s).");
    }

    [RelayCommand]
    private void CriarArteDoProduto(ProdutoCatalogoItem? prod)
    {
        if (prod is not null) ProdutoArteSelecionado = prod;
        AbaMateriais = "Story";
        Navegar("Materiais");
    }

    [RelayCommand]
    private void AbrirWhatsAppPedido()
    {
        if (PedidoSelecionado is null) return;
        var nums = new string(PedidoSelecionado.WhatsApp.Where(char.IsDigit).ToArray());
        if (string.IsNullOrWhiteSpace(nums)) { ExibirToast("Pedido sem número de WhatsApp."); return; }
        if (!nums.StartsWith("55")) nums = "55" + nums;
        try { Process.Start(new ProcessStartInfo($"https://wa.me/{nums}") { UseShellExecute = true }); }
        catch { ExibirToast("Não foi possível abrir o WhatsApp."); }
    }

    [RelayCommand]
    private void EnviarPedidoParaPdv()
    {
        if (PedidoSelecionado is null) return;
        PedidoSelecionado.Status = "Enviado ao PDV";
        OnPropertyChanged(nameof(TotalPedidosNovos));
        SalvarLocalSilencioso();
        ExibirToast($"Pedido {PedidoSelecionado.Codigo} marcado como enviado ao PDV!");
    }

    [RelayCommand]
    private void CopiarLink(string? slug = null)
    {
        var url = string.IsNullOrWhiteSpace(slug) ? LinkPublico : $"{LinkPublico.TrimEnd('/')}/{slug}";
        try { Clipboard.SetText(url); } catch { /* sem área de transferência */ }
        ExibirToast($"Link copiado: {url}");
    }

    [RelayCommand]
    private void BaixarQrCodePng()
    {
        if (QrCodeImagem is null) AtualizarQrCode();
        if (QrCodeImagem is null) return;
        var dlg = new SaveFileDialog
        {
            Filter = "Imagem PNG (*.png)|*.png",
            FileName = $"qrcode-{(string.IsNullOrWhiteSpace(Loja.Slug) ? "catalogo" : Loja.Slug)}.png"
        };
        if (dlg.ShowDialog() != true) return;
        QrCodeService.SalvarPng(QrCodeImagem, dlg.FileName);
        ExibirToast("QR Code salvo em PNG!");
    }

    [RelayCommand]
    private void SalvarLocal()
    {
        SalvarLocalSilencioso();
        ExibirToast("Alterações salvas neste computador.");
    }

    public void SalvarLocalSilencioso()
    {
        var estado = new EstadoEstudioPersistido
        {
            ModeloId = ModeloAtivoId,
            OcultarZerados = OcultarZerados,
            TemaEscuro = TemaEscuro,
            Cores = Cores,
            Layout = Layout,
            Loja = Loja,
            Hospedagem = Hospedagem,
            Atacado = Atacado,
            Pdf = Pdf,
            Blocos = Blocos.ToList(),
            Campanhas = Campanhas.ToList(),
            Cupons = Cupons.ToList(),
            Pedidos = Pedidos.ToList(),
            Snapshots = Snapshots.ToList(),
            HistoricoPublicacoes = HistoricoPublicacoes.ToList(),
            SelosPorProduto = TodosProdutos.Where(p => !string.IsNullOrWhiteSpace(p.Selo))
                .ToDictionary(p => p.GuidId, p => p.Selo)
        };
        _servico.SalvarEstado(estado);
        _servico.SalvarAjustesProdutos(TodosProdutos);
    }

    [RelayCommand]
    private async Task PublicarAsync(string? modo)
    {
        if (Publicando) return;
        Navegar("Publicacao");
        Publicando = true;
        ProgressoPublicacao = 15;
        SalvarLocalSilencioso();

        for (var p = 35; p <= 100; p += 22)
        {
            await Task.Delay(220);
            ProgressoPublicacao = Math.Min(100, p);
        }

        Publicando = false;
        TemAlteracoesPendentes = false;
        MudancasPendentes.Clear();
        var vis = TodosProdutos.Count(x => x.Visivel && (!OcultarZerados || x.Estoque > 0));
        HistoricoPublicacoes.Insert(0, new RegistroPublicacao
        {
            DataHora = DateTime.Now.ToString("dd/MM/yyyy HH:mm"),
            Status = "Sucesso",
            Resumo = modo == "Precos"
                ? $"Preços e estoque de {vis} produto(s) sincronizados."
                : $"Vitrine v2, campanhas e {vis} produto(s) publicados."
        });
        SalvarLocalSilencioso();
        RecalcularSaude();
        ExibirToast("Catálogo publicado com sucesso!");
    }

    [RelayCommand]
    private void DefinirCorDestaque(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return;
        EmpilharDesfazer();
        Cores.Destaque = hex;
        Cores.Botao = hex;
        MarcarPendencia($"Cor de destaque alterada para {hex}");
    }

    private EstadoEstudioPersistido MontarSnapshotEstado() => new()
    {
        ModeloId = ModeloAtivoId,
        OcultarZerados = OcultarZerados,
        TemaEscuro = TemaEscuro,
        Cores = Cores,
        Layout = Layout,
        Loja = Loja,
        Hospedagem = Hospedagem,
        Atacado = Atacado,
        Pdf = Pdf,
        Blocos = Blocos.ToList(),
        Campanhas = Campanhas.ToList(),
        Cupons = Cupons.ToList(),
        Pedidos = Pedidos.ToList(),
        Snapshots = Snapshots.ToList(),
        HistoricoPublicacoes = HistoricoPublicacoes.ToList()
    };

    [RelayCommand]
    private void TestarSiteNoNavegador()
    {
        SalvarLocalSilencioso();
        var res = GeradorSiteEstaticoService.GerarSite(MontarSnapshotEstado(), TodosProdutos);
        try
        {
            Process.Start(new ProcessStartInfo(res.ArquivoIndex) { UseShellExecute = true });
            ExibirToast($"Site gerado ({res.TotalProdutos} produtos) e aberto no navegador!");
        }
        catch
        {
            ExibirToast($"Site gerado em: {res.PastaSaida}");
        }
    }

    [RelayCommand]
    private void ExportarSiteZip()
    {
        SalvarLocalSilencioso();
        var res = GeradorSiteEstaticoService.GerarSite(MontarSnapshotEstado(), TodosProdutos);
        var dlg = new SaveFileDialog
        {
            Filter = "Pacote ZIP do site (*.zip)|*.zip",
            FileName = $"site-{(string.IsNullOrWhiteSpace(Loja.Slug) ? "catalogo" : Loja.Slug)}.zip"
        };
        if (dlg.ShowDialog() != true) return;
        GeradorSiteEstaticoService.ExportarZip(res.PastaSaida, dlg.FileName);
        ExibirToast("Site exportado em ZIP! Arraste na Vercel, Netlify ou Cloudflare.");
    }

    [RelayCommand]
    private async Task PublicarHospedagemAsync()
    {
        if (Publicando) return;
        Publicando = true;
        ProgressoPublicacao = 20;
        StatusDeployTexto = "Gerando arquivos do site (HTML, CSS, JS e fotos)...";
        SalvarLocalSilencioso();

        try
        {
            var gerado = GeradorSiteEstaticoService.GerarSite(MontarSnapshotEstado(), TodosProdutos);
            ProgressoPublicacao = 45;

            ResultadoDeployNuvem resultado;
            var prog = new Progress<string>(msg => StatusDeployTexto = msg);

            if (Hospedagem.Provedor == "Vercel")
            {
                resultado = await _deploy.PublicarVercelAsync(
                    gerado.PastaSaida,
                    Hospedagem.TokenVercel,
                    Hospedagem.ProjetoVercel,
                    Loja.Dominio,
                    prog);
            }
            else if (Hospedagem.Provedor == "Netlify")
            {
                var zipTmp = Path.Combine(Path.GetTempPath(), $"nexus-site-{Guid.NewGuid():N}.zip");
                GeradorSiteEstaticoService.ExportarZip(gerado.PastaSaida, zipTmp);
                try
                {
                    resultado = await _deploy.PublicarNetlifyAsync(zipTmp, Hospedagem.TokenNetlify, Hospedagem.SiteIdNetlify, prog);
                }
                finally
                {
                    try { File.Delete(zipTmp); } catch { /* ignora */ }
                }
            }
            else
            {
                Publicando = false;
                ProgressoPublicacao = 100;
                StatusDeployTexto = "";
                ExportarSiteZip();
                return;
            }

            ProgressoPublicacao = 100;
            StatusDeployTexto = resultado.Mensagem;
            if (resultado.Sucesso)
            {
                if (!string.IsNullOrWhiteSpace(resultado.UrlPublicada))
                    Hospedagem.UltimaUrlPublicada = resultado.UrlPublicada;
                if (!string.IsNullOrWhiteSpace(resultado.InstrucaoDns))
                    Hospedagem.InstrucaoDns = resultado.InstrucaoDns;

                TemAlteracoesPendentes = false;
                MudancasPendentes.Clear();
                HistoricoPublicacoes.Insert(0, new RegistroPublicacao
                {
                    DataHora = DateTime.Now.ToString("dd/MM/yyyy HH:mm"),
                    Status = "Sucesso",
                    Resumo = $"{Hospedagem.Provedor}: {resultado.UrlPublicada ?? resultado.Mensagem}"
                });
                SalvarLocalSilencioso();
                RecalcularSaude();
                ExibirToast($"Site no ar via {Hospedagem.Provedor}!");
            }
            else
            {
                ExibirToast(resultado.Mensagem);
            }
        }
        catch (Exception ex)
        {
            StatusDeployTexto = "Falha no deploy: " + ex.Message;
            ExibirToast("Erro ao publicar: " + ex.Message);
        }
        finally
        {
            Publicando = false;
        }
    }

    [RelayCommand]
    private void AbrirUrlPublicada()
    {
        var url = !string.IsNullOrWhiteSpace(Hospedagem.UltimaUrlPublicada) ? Hospedagem.UltimaUrlPublicada : LinkPublico;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { ExibirToast("Não foi possível abrir o navegador."); }
    }

    [RelayCommand]
    private void AbrirPainelTokenVercel()
    {
        var url = Hospedagem.Provedor == "Netlify"
            ? "https://app.netlify.com/user/applications#personal-access-tokens"
            : "https://vercel.com/account/tokens";
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { /* ignora */ }
    }
}
