using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Sincronizacao.Nuvem;

namespace NexusLS.App.ViewModels;

/// <summary>"Receber preços da nuvem" nas Configurações (Esta loja): aplica aqui o preço que o administrador definiu para a loja deste computador.</summary>
public partial class ConfiguracoesViewModel
{
    private ServicoNuvemLoja? _nuvem;
    private Func<string, bool>? _autorizarPrecos;
    private Func<bool>? _podeEstoquePrecos;

    public bool TemNuvem => _nuvem is not null;

    // ----- Receber da nuvem sozinho (a cada 1 minuto) -----
    private Func<bool>? _lerBuscaSozinha;
    private Action<bool>? _gravarBuscaSozinha;
    private bool _carregandoBusca;

    public bool TemBuscaDaNuvem => _lerBuscaSozinha is not null;

    [ObservableProperty] private bool _buscarNuvemSozinho;

    /// <summary>Liga a caixinha ao arquivo de conexão (erp.json): ler o valor atual e gravar na hora que mudar.</summary>
    public void UsarBuscaDaNuvem(Func<bool> ler, Action<bool> gravar)
    {
        _lerBuscaSozinha = ler;
        _gravarBuscaSozinha = gravar;
        _carregandoBusca = true;
        try { BuscarNuvemSozinho = ler(); }
        finally { _carregandoBusca = false; }
        OnPropertyChanged(nameof(TemBuscaDaNuvem));
    }

    partial void OnBuscarNuvemSozinhoChanged(bool value)
    {
        if (!_carregandoBusca) _gravarBuscaSozinha?.Invoke(value);
    }

    // ----- Enviar PDFs ao Google Drive -----
    private Func<bool>? _lerPdfsDrive;
    private Action<bool>? _gravarPdfsDrive;
    private bool _carregandoPdfsDrive;
    public bool TemPdfsNoDrive => _lerPdfsDrive is not null;
    [ObservableProperty] private bool _enviarPdfsAoDrive;

    public void UsarPdfsNoDrive(Func<bool> ler, Action<bool> gravar)
    {
        _lerPdfsDrive = ler; _gravarPdfsDrive = gravar;
        _carregandoPdfsDrive = true;
        try { EnviarPdfsAoDrive = ler(); }
        finally { _carregandoPdfsDrive = false; }
        OnPropertyChanged(nameof(TemPdfsNoDrive));
    }

    partial void OnEnviarPdfsAoDriveChanged(bool value)
    {
        if (!_carregandoPdfsDrive) _gravarPdfsDrive?.Invoke(value);
    }

    [ObservableProperty] private bool _ocupadoPrecosNuvem;
    [ObservableProperty] private string _mensagemPrecosNuvem = "";
    [ObservableProperty] private bool _mensagemPrecosNuvemEhErro;

    public void UsarNuvem(ServicoNuvemLoja nuvem, Func<string, bool>? autorizar = null, Func<bool>? podeEstoque = null)
    {
        _nuvem = nuvem;
        _autorizarPrecos = autorizar;
        _podeEstoquePrecos = podeEstoque;
        OnPropertyChanged(nameof(TemNuvem));
    }

    [RelayCommand]
    private async Task ReceberPrecosNuvemAsync()
    {
        if (_nuvem is null || OcupadoPrecosNuvem) return;
        OcupadoPrecosNuvem = true;
        try
        {
            var (texto, erro) = await NuvemApp.ReceberPrecosAsync(_nuvem, _autorizarPrecos, _podeEstoquePrecos);
            MensagemPrecosNuvemEhErro = erro;
            MensagemPrecosNuvem = texto;
        }
        finally { OcupadoPrecosNuvem = false; }
    }
}
