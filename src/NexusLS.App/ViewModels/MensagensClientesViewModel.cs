using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Seguranca;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>
/// Tela "Mensagens para clientes": reúne aniversariantes, cobrança (crediário vencido) e clientes sumidos.
/// Deixa editar o texto de cada tipo com prévia ao vivo e abre o WhatsApp manualmente para cada cliente.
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
    private string _nomeLoja = "nossa loja";

    private string _textoAniversario = MensagensCliente.AniversarioPadrao;
    private string _textoCobranca = MensagensCliente.CobrancaPadrao;
    private string _textoSumido = MensagensCliente.SumidoPadrao;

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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AbaAniversario))]
    [NotifyPropertyChangedFor(nameof(AbaCobranca))]
    [NotifyPropertyChangedFor(nameof(AbaSumido))]
    [NotifyPropertyChangedFor(nameof(TituloLista))]
    [NotifyPropertyChangedFor(nameof(CamposDisponiveis))]
    [NotifyPropertyChangedFor(nameof(MostrarFiltroSumidos))]
    private TipoMensagemCliente _tipoAtivo = TipoMensagemCliente.Aniversario;

    [ObservableProperty] private string _busca = "";
    [ObservableProperty] private string _modeloAtual = MensagensCliente.AniversarioPadrao;
    [ObservableProperty] private string _previaMensagem = "";
    [ObservableProperty] private string _resumo = "Carregando listas...";
    [ObservableProperty] private int _diasSumido = NexusLS.Core.Consultor.RegraClientesSumidos.DiasSumido;
    [ObservableProperty] private int _totalAniversario;
    [ObservableProperty] private int _totalCobranca;
    [ObservableProperty] private int _totalSumido;

    public bool AbaAniversario => TipoAtivo == TipoMensagemCliente.Aniversario;
    public bool AbaCobranca => TipoAtivo == TipoMensagemCliente.Cobranca;
    public bool AbaSumido => TipoAtivo == TipoMensagemCliente.Sumido;
    public bool MostrarFiltroSumidos => AbaSumido;
    public bool ListaVazia => Destinatarios.Count == 0;

    public string RotuloAniversario => $"Aniversário ({TotalAniversario})";
    public string RotuloCobranca => $"Cobrança ({TotalCobranca})";
    public string RotuloSumido => $"Sumidos ({TotalSumido})";

    public string TituloLista => TipoAtivo switch
    {
        TipoMensagemCliente.Aniversario => "Aniversariantes dos próximos 7 dias",
        TipoMensagemCliente.Cobranca => "Clientes com crediário vencido",
        _ => $"Clientes sem comprar há {DiasSumido} dias ou mais"
    };

    public string CamposDisponiveis => "Campos que você pode usar: " + string.Join("  ", TipoAtivo switch
    {
        TipoMensagemCliente.Aniversario => MensagensCliente.CamposAniversario,
        TipoMensagemCliente.Cobranca => MensagensCliente.Campos,
        _ => MensagensCliente.CamposSumido
    });

    partial void OnTotalAniversarioChanged(int value) => OnPropertyChanged(nameof(RotuloAniversario));
    partial void OnTotalCobrancaChanged(int value) => OnPropertyChanged(nameof(RotuloCobranca));
    partial void OnTotalSumidoChanged(int value) => OnPropertyChanged(nameof(RotuloSumido));
    partial void OnDiasSumidoChanged(int value) => OnPropertyChanged(nameof(TituloLista));

    partial void OnTipoAtivoChanged(TipoMensagemCliente value)
    {
        ModeloAtual = value switch
        {
            TipoMensagemCliente.Aniversario => _textoAniversario,
            TipoMensagemCliente.Cobranca => _textoCobranca,
            _ => _textoSumido
        };
        AplicarFiltro();
        AtualizarPrevia();
    }

    partial void OnBuscaChanged(string value) => AplicarFiltro();

    partial void OnModeloAtualChanged(string value)
    {
        switch (TipoAtivo)
        {
            case TipoMensagemCliente.Aniversario: _textoAniversario = value; break;
            case TipoMensagemCliente.Cobranca: _textoCobranca = value; break;
            case TipoMensagemCliente.Sumido: _textoSumido = value; break;
        }
        AtualizarPrevia();
    }

    private void CarregarModelosSalvos()
    {
        var modelos = _modelosStore.Carregar();
        _textoAniversario = string.IsNullOrWhiteSpace(modelos.MensagemAniversario)
            ? MensagensCliente.AniversarioPadrao : modelos.MensagemAniversario;
        _textoSumido = string.IsNullOrWhiteSpace(modelos.MensagemSumido)
            ? MensagensCliente.SumidoPadrao : modelos.MensagemSumido;
        DiasSumido = modelos.DiasSumido;

        var cob = _seguranca?.Carregar().MensagemCobranca;
        _textoCobranca = string.IsNullOrWhiteSpace(cob) ? MensagensCliente.CobrancaPadrao : cob;

        ModeloAtual = _textoAniversario;
        AtualizarPrevia();
    }

    [RelayCommand] private void IrAniversario() => TipoAtivo = TipoMensagemCliente.Aniversario;
    [RelayCommand] private void IrCobranca() => TipoAtivo = TipoMensagemCliente.Cobranca;
    [RelayCommand] private void IrSumido() => TipoAtivo = TipoMensagemCliente.Sumido;

    [RelayCommand]
    public Task AtualizarAsync() => ExecutarAsync(async () =>
    {
        var nome = await _obterNomeLoja();
        if (!string.IsNullOrWhiteSpace(nome)) _nomeLoja = nome.Trim();

        var modelos = _modelosStore.Carregar();
        _aniversariantes = await _servico.AniversariantesAsync();
        _cobrancas = await _servico.CobrancasAsync();
        _sumidos = await _servico.SumidosAsync(DiasSumido, modelos.ComprasMinimasSumido);

        TotalAniversario = _aniversariantes.Count;
        TotalCobranca = _cobrancas.Count;
        TotalSumido = _sumidos.Count;

        Resumo = $"{TotalAniversario} aniversariante(s) · {TotalCobranca} cobrança(s) vencida(s) · {TotalSumido} cliente(s) sumido(s). O envio é sempre manual no WhatsApp.";
        AplicarFiltro();
        AtualizarPrevia();
    });

    [RelayCommand]
    private void RestaurarModelo()
    {
        ModeloAtual = TipoAtivo switch
        {
            TipoMensagemCliente.Aniversario => MensagensCliente.AniversarioPadrao,
            TipoMensagemCliente.Cobranca => MensagensCliente.CobrancaPadrao,
            _ => MensagensCliente.SumidoPadrao
        };
        MostrarSucesso("Texto restaurado para o padrão. Clique em Salvar texto para guardar.");
    }

    [RelayCommand]
    private Task SalvarModeloAsync() => ExecutarAsync(async () =>
    {
        if (TipoAtivo == TipoMensagemCliente.Cobranca)
        {
            if (_seguranca is not null)
            {
                var c = _seguranca.Carregar();
                var texto = string.IsNullOrWhiteSpace(_textoCobranca) || _textoCobranca.Trim() == MensagensCliente.CobrancaPadrao
                    ? null : _textoCobranca.Trim();
                if (texto is { Length: > MensagensCliente.MaximoCaracteres })
                    throw new RegraDeNegocioException($"A mensagem de cobrança pode ter no máximo {MensagensCliente.MaximoCaracteres} caracteres.");
                c.MensagemCobranca = texto;
                _seguranca.Salvar(c);
            }
            MostrarSucesso("Texto de cobrança salvo (também atualizado em Configurações > Comunicação).");
            return;
        }

        var modelos = _modelosStore.Carregar();
        modelos.MensagemAniversario = string.IsNullOrWhiteSpace(_textoAniversario) || _textoAniversario.Trim() == MensagensCliente.AniversarioPadrao
            ? null : _textoAniversario.Trim();
        modelos.MensagemSumido = string.IsNullOrWhiteSpace(_textoSumido) || _textoSumido.Trim() == MensagensCliente.SumidoPadrao
            ? null : _textoSumido.Trim();
        modelos.DiasSumido = DiasSumido;
        _modelosStore.Salvar(modelos);
        DiasSumido = modelos.DiasSumido;

        if (TipoAtivo == TipoMensagemCliente.Sumido)
        {
            _sumidos = await _servico.SumidosAsync(DiasSumido, modelos.ComprasMinimasSumido);
            TotalSumido = _sumidos.Count;
            AplicarFiltro();
        }
        MostrarSucesso("Texto e preferência salvos com sucesso.");
    });

    /// <summary>Monta o texto final pronto para o cliente escolhido, usando o modelo da aba ativa.</summary>
    public string MontarMensagemPara(DestinatarioMensagem item) => TipoAtivo switch
    {
        TipoMensagemCliente.Aniversario => MensagensCliente.MontarAniversario(_textoAniversario, item.Nome, _nomeLoja, item.Idade),
        TipoMensagemCliente.Cobranca => MensagensCliente.Montar(_textoCobranca, item.Nome, _nomeLoja, item.DevidoCentavos, item.VencidoCentavos, item.Vencimento),
        _ => MensagensCliente.MontarSumido(_textoSumido, item.Nome, _nomeLoja, item.DiasSemComprar)
    };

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
    }

    private void AplicarFiltro()
    {
        var origem = TipoAtivo switch
        {
            TipoMensagemCliente.Aniversario => _aniversariantes,
            TipoMensagemCliente.Cobranca => _cobrancas,
            _ => _sumidos
        };

        var termo = (Busca ?? "").Trim();
        var filtrados = string.IsNullOrEmpty(termo)
            ? origem
            : origem.Where(c => c.Nome.Contains(termo, StringComparison.OrdinalIgnoreCase)
                || (c.Telefone?.Contains(termo, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();

        Destinatarios.Clear();
        foreach (var item in filtrados) Destinatarios.Add(item);
        OnPropertyChanged(nameof(ListaVazia));
    }

    private void AtualizarPrevia()
    {
        var exemplo = Destinatarios.FirstOrDefault();
        PreviaMensagem = TipoAtivo switch
        {
            TipoMensagemCliente.Aniversario => MensagensCliente.MontarAniversario(
                _textoAniversario, exemplo?.Nome ?? "Maria Souza", _nomeLoja, exemplo?.Idade > 0 ? exemplo.Idade : 32),
            TipoMensagemCliente.Cobranca => MensagensCliente.Montar(
                _textoCobranca, exemplo?.Nome ?? "Maria Souza", _nomeLoja,
                exemplo?.DevidoCentavos > 0 ? exemplo.DevidoCentavos : 25000,
                exemplo?.VencidoCentavos > 0 ? exemplo.VencidoCentavos : 12000,
                exemplo?.Vencimento ?? DateTime.Today.AddDays(-10)),
            _ => MensagensCliente.MontarSumido(
                _textoSumido, exemplo?.Nome ?? "Maria Souza", _nomeLoja,
                exemplo?.DiasSemComprar > 0 ? exemplo.DiasSemComprar : DiasSumido)
        };
    }
}
