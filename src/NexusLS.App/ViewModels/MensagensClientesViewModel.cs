using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Seguranca;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Uma linha da lista da aba Mensagens: o cliente e a marcação para abrir no WhatsApp.</summary>
public partial class LinhaMensagemCliente : ObservableObject
{
    public LinhaMensagemCliente(DestinatarioMensagem destinatario) => Destinatario = destinatario;

    public DestinatarioMensagem Destinatario { get; }
    public string Nome => Destinatario.Nome;
    public string Telefone => string.IsNullOrWhiteSpace(Destinatario.Telefone) ? "—" : Destinatario.Telefone!;
    public string Deve => Dinheiro.Formatar(Destinatario.DevidoCentavos);

    [ObservableProperty] private bool _marcado = true;
}

/// <summary>
/// Aba "Mensagens (WhatsApp)" da tela Clientes, igual à web aprovada: grupos Cobrança, Aniversário e Novidades
/// (e Sumidos, que o app já tinha), mensagem com {nome} e {divida}, lista com marcação, "Abrir no WhatsApp"
/// (uma conversa de cada vez, nada é enviado sozinho) e "Como fica" com o balão.
/// </summary>
public partial class MensagensClientesViewModel : ViewModelBase
{
    private readonly MensagensClientesService _servico;
    private readonly ModelosMensagensStore _modelosStore;
    private readonly ConfiguracaoSegurancaStore? _seguranca;
    private readonly Func<Task<string>> _obterNomeLoja;

    private IReadOnlyList<DestinatarioMensagem> _aniversariantes = [];
    private IReadOnlyList<DestinatarioMensagem> _cobrancas = [];
    private IReadOnlyList<DestinatarioMensagem> _sumidos = [];
    private IReadOnlyList<DestinatarioMensagem> _novidades = [];
    private string _nomeLoja = "nossa loja";

    /// <summary>Texto de cada grupo; nulo = o texto padrão (com o nome da loja).</summary>
    private readonly Dictionary<TipoMensagemCliente, string?> _textos = new();
    private bool _trocandoTipo;

    public MensagensClientesViewModel(
        MensagensClientesService servico,
        ModelosMensagensStore modelosStore,
        ConfiguracaoSegurancaStore? seguranca = null,
        Func<Task<string>>? obterNomeLoja = null)
    {
        _servico = servico;
        _modelosStore = modelosStore;
        _seguranca = seguranca;
        _obterNomeLoja = obterNomeLoja ?? (() => Task.FromResult("nossa loja"));

        CarregarModelosSalvos();
        _ = AtualizarAsync();
    }

    /// <summary>A janela define: abre o WhatsApp Web interno com o telefone e o texto prontos. Nada é enviado sozinho.</summary>
    public Action<string, string>? AbrirWhatsApp { get; set; }

    public ObservableCollection<DestinatarioMensagem> Destinatarios { get; } = new();
    public ObservableCollection<LinhaMensagemCliente> Linhas { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AbaAniversario))]
    [NotifyPropertyChangedFor(nameof(AbaCobranca))]
    [NotifyPropertyChangedFor(nameof(AbaSumido))]
    [NotifyPropertyChangedFor(nameof(AbaNovidade))]
    [NotifyPropertyChangedFor(nameof(MostrarDeve))]
    [NotifyPropertyChangedFor(nameof(MostrarFiltroSumidos))]
    private TipoMensagemCliente _tipoAtivo = TipoMensagemCliente.Cobranca;

    [ObservableProperty] private string _modeloAtual = "";
    [ObservableProperty] private string _previaMensagem = "";

    /// <summary>
    /// 8.3 (✓ do WhatsApp): a última conversa já foi aberta no WhatsApp. O balão troca o relógio por um ✓. Entregue e
    /// lida (✓✓ e azul) o Nexus não tem como saber: o envio é feito pela pessoa, no WhatsApp.
    /// </summary>
    [ObservableProperty] private bool _previaAberta;

    partial void OnPreviaMensagemChanged(string value) => PreviaAberta = false;
    [ObservableProperty] private int _diasSumido = NexusLS.Core.Consultor.RegraClientesSumidos.DiasSumido;
    [ObservableProperty] private int _totalAniversario;
    [ObservableProperty] private int _totalCobranca;
    [ObservableProperty] private int _totalSumido;
    [ObservableProperty] private int _totalNovidade;

    public bool AbaAniversario { get => TipoAtivo == TipoMensagemCliente.Aniversario; set { if (value) TipoAtivo = TipoMensagemCliente.Aniversario; } }
    public bool AbaCobranca { get => TipoAtivo == TipoMensagemCliente.Cobranca; set { if (value) TipoAtivo = TipoMensagemCliente.Cobranca; } }
    public bool AbaNovidade { get => TipoAtivo == TipoMensagemCliente.Novidade; set { if (value) TipoAtivo = TipoMensagemCliente.Novidade; } }
    public bool AbaSumido { get => TipoAtivo == TipoMensagemCliente.Sumido; set { if (value) TipoAtivo = TipoMensagemCliente.Sumido; } }

    /// <summary>A coluna "Deve" só aparece na cobrança (como na web).</summary>
    public bool MostrarDeve => AbaCobranca;
    public bool MostrarFiltroSumidos => AbaSumido;
    public bool ListaVazia => Linhas.Count == 0;
    public bool TemPrevia => Linhas.Count > 0;
    public bool PodeAbrir => Linhas.Count > 0;

    partial void OnTipoAtivoChanged(TipoMensagemCliente value)
    {
        _trocandoTipo = true;
        ModeloAtual = TextoDe(value);
        _trocandoTipo = false;
        AplicarLista();
        AtualizarPrevia();
    }

    partial void OnModeloAtualChanged(string value)
    {
        if (!_trocandoTipo)
            _textos[TipoAtivo] = value == TextoPadrao(TipoAtivo) ? null : value;
        AtualizarPrevia();
    }

    private string PadraoBruto(TipoMensagemCliente tipo) => tipo switch
    {
        TipoMensagemCliente.Aniversario => MensagensCliente.AniversarioTela,
        TipoMensagemCliente.Cobranca => MensagensCliente.CobrancaTela,
        TipoMensagemCliente.Novidade => MensagensCliente.NovidadePadrao,
        _ => MensagensCliente.SumidoTela
    };

    /// <summary>O texto padrão já com o nome da loja (na web aparece "Life Surf" direto no texto).</summary>
    private string TextoPadrao(TipoMensagemCliente tipo) => PadraoBruto(tipo).Replace("{loja}", _nomeLoja);

    private string TextoDe(TipoMensagemCliente tipo) =>
        _textos.TryGetValue(tipo, out var t) && !string.IsNullOrWhiteSpace(t) ? t! : TextoPadrao(tipo);

    private void CarregarModelosSalvos()
    {
        var modelos = _modelosStore.Carregar();
        _textos[TipoMensagemCliente.Aniversario] = Vazio(modelos.MensagemAniversario);
        _textos[TipoMensagemCliente.Sumido] = Vazio(modelos.MensagemSumido);
        _textos[TipoMensagemCliente.Novidade] = Vazio(modelos.MensagemNovidade);
        _textos[TipoMensagemCliente.Cobranca] = Vazio(_seguranca?.Carregar().MensagemCobranca);
        DiasSumido = modelos.DiasSumido;

        _trocandoTipo = true;
        ModeloAtual = TextoDe(TipoAtivo);
        _trocandoTipo = false;
        AtualizarPrevia();
    }

    private static string? Vazio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    [RelayCommand] private void IrAniversario() => TipoAtivo = TipoMensagemCliente.Aniversario;
    [RelayCommand] private void IrCobranca() => TipoAtivo = TipoMensagemCliente.Cobranca;
    [RelayCommand] private void IrSumido() => TipoAtivo = TipoMensagemCliente.Sumido;
    [RelayCommand] private void IrNovidade() => TipoAtivo = TipoMensagemCliente.Novidade;

    [RelayCommand]
    public Task AtualizarAsync() => ExecutarAsync(async () =>
    {
        var nome = await _obterNomeLoja();
        if (!string.IsNullOrWhiteSpace(nome)) _nomeLoja = nome.Trim();

        var modelos = _modelosStore.Carregar();
        _aniversariantes = await _servico.AniversariantesAsync();
        _cobrancas = await _servico.CobrancasAsync();
        _sumidos = await _servico.SumidosAsync(DiasSumido, modelos.ComprasMinimasSumido);
        _novidades = await _servico.NovidadesAsync();

        TotalAniversario = _aniversariantes.Count;
        TotalCobranca = _cobrancas.Count;
        TotalSumido = _sumidos.Count;
        TotalNovidade = _novidades.Count;

        _trocandoTipo = true;
        ModeloAtual = TextoDe(TipoAtivo);
        _trocandoTipo = false;
        AplicarLista();
        AtualizarPrevia();
    });

    /// <summary>Guarda o texto de cada grupo (o de cobrança é o mesmo de Configurações › Comunicação) e os dias de "sumido".</summary>
    [RelayCommand]
    private Task SalvarModeloAsync() => ExecutarAsync(async () =>
    {
        foreach (var (tipo, texto) in _textos)
            if (texto is { Length: > MensagensCliente.MaximoCaracteres })
                throw new RegraDeNegocioException($"A mensagem pode ter no máximo {MensagensCliente.MaximoCaracteres} caracteres.");

        if (_seguranca is not null)
        {
            var c = _seguranca.Carregar();
            c.MensagemCobranca = _textos.GetValueOrDefault(TipoMensagemCliente.Cobranca)?.Trim();
            _seguranca.Salvar(c);
        }

        var modelos = _modelosStore.Carregar();
        modelos.MensagemAniversario = _textos.GetValueOrDefault(TipoMensagemCliente.Aniversario)?.Trim();
        modelos.MensagemSumido = _textos.GetValueOrDefault(TipoMensagemCliente.Sumido)?.Trim();
        modelos.MensagemNovidade = _textos.GetValueOrDefault(TipoMensagemCliente.Novidade)?.Trim();
        var diasMudou = modelos.DiasSumido != DiasSumido;
        modelos.DiasSumido = DiasSumido;
        _modelosStore.Salvar(modelos);
        DiasSumido = modelos.DiasSumido;

        if (diasMudou)
        {
            _sumidos = await _servico.SumidosAsync(DiasSumido, modelos.ComprasMinimasSumido);
            TotalSumido = _sumidos.Count;
            if (AbaSumido) { AplicarLista(); AtualizarPrevia(); }
        }
    });

    /// <summary>Recalcula a lista de sumidos com os dias digitados.</summary>
    [RelayCommand]
    private Task AplicarDiasSumidoAsync() => SalvarModeloAsync();

    /// <summary>Monta o texto final para o cliente, usando o texto do grupo escolhido.</summary>
    public string MontarMensagemPara(DestinatarioMensagem item)
    {
        var modelo = TextoDe(TipoAtivo);
        return TipoAtivo switch
        {
            TipoMensagemCliente.Aniversario => MensagensCliente.MontarAniversario(modelo, item.Nome, _nomeLoja, item.Idade),
            TipoMensagemCliente.Cobranca => MensagensCliente.Montar(modelo, item.Nome, _nomeLoja, item.DevidoCentavos, item.VencidoCentavos, item.Vencimento),
            TipoMensagemCliente.Novidade => MensagensCliente.MontarNovidade(modelo, item.Nome, _nomeLoja),
            _ => MensagensCliente.MontarSumido(modelo, item.Nome, _nomeLoja, item.DiasSemComprar)
        };
    }

    /// <summary>Abre a conversa de um cliente (usado também pelo teste).</summary>
    [RelayCommand]
    private void ChamarCliente(DestinatarioMensagem? item)
    {
        if (item is null) return;
        if (!item.TemWhatsApp || string.IsNullOrWhiteSpace(item.Telefone))
        {
            MostrarErro($"O cliente {item.Nome} está sem telefone válido para WhatsApp.");
            return;
        }

        var texto = MontarMensagemPara(item);
        if (AbrirWhatsApp is not null)
        {
            AbrirWhatsApp(item.Telefone, texto);
        }
        else
        {
            var link = MensagensCliente.LinkWhatsApp(item.Telefone, texto);
            if (link is null) { MostrarErro("Telefone inválido para WhatsApp."); return; }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link) { UseShellExecute = true });
        }
        MostrarSucesso($"WhatsApp aberto para {item.Nome}. Confira a mensagem antes de enviar.");
        PreviaAberta = true;
    }

    /// <summary>"Abrir no WhatsApp": abre a conversa do próximo cliente marcado (uma de cada vez) e tira a marcação dele.</summary>
    [RelayCommand]
    private async Task AbrirNoWhatsAppAsync()
    {
        var marcados = Linhas.Where(l => l.Marcado).ToList();
        if (marcados.Count == 0) { MostrarErro("Marque pelo menos um cliente na lista."); return; }

        await SalvarModeloAsync();

        var proximo = marcados.FirstOrDefault(l => l.Destinatario.TemWhatsApp);
        if (proximo is null)
        {
            MostrarErro("Os clientes marcados estão sem telefone válido para WhatsApp.");
            return;
        }

        ChamarCliente(proximo.Destinatario);
        proximo.Marcado = false;
        var faltam = Linhas.Count(l => l.Marcado && l.Destinatario.TemWhatsApp);
        if (faltam > 0)
            MostrarSucesso($"WhatsApp aberto para {proximo.Nome}. Confira e envie; faltam {faltam}: clique de novo para o próximo.");
    }

    private void AplicarLista()
    {
        var origem = TipoAtivo switch
        {
            TipoMensagemCliente.Aniversario => _aniversariantes,
            TipoMensagemCliente.Cobranca => _cobrancas,
            TipoMensagemCliente.Novidade => _novidades,
            _ => _sumidos
        };

        Destinatarios.Clear();
        Linhas.Clear();
        foreach (var item in origem)
        {
            Destinatarios.Add(item);
            Linhas.Add(new LinhaMensagemCliente(item));
        }
        OnPropertyChanged(nameof(ListaVazia));
        OnPropertyChanged(nameof(TemPrevia));
        OnPropertyChanged(nameof(PodeAbrir));
    }

    /// <summary>"Como fica": a mensagem do primeiro cliente da lista, como ele vai ler.</summary>
    private void AtualizarPrevia()
    {
        var exemplo = Destinatarios.FirstOrDefault();
        PreviaMensagem = exemplo is null ? "" : MontarMensagemPara(exemplo);
    }
}
