using CommunityToolkit.Mvvm.ComponentModel;

namespace NexusLS.App.ViewModels;

/// <summary>A tela Clientes da Gestão (como a web): título com "N ativos", abas Cadastro e Mensagens (WhatsApp).</summary>
public partial class ClientesTelaViewModel : ObservableObject
{
    private readonly Func<MensagensClientesViewModel> _criarMensagens;
    private MensagensClientesViewModel? _mensagens;

    public ClientesTelaViewModel(ClientesViewModel cadastro, Func<MensagensClientesViewModel> criarMensagens, string abaInicial = "cadastro")
    {
        Cadastro = cadastro;
        _criarMensagens = criarMensagens;
        Aba = abaInicial == "mensagens" ? 1 : 0;
    }

    public ClientesViewModel Cadastro { get; }

    /// <summary>As mensagens só carregam quando a aba é aberta.</summary>
    public MensagensClientesViewModel? Mensagens => Aba == 1 ? _mensagens ??= _criarMensagens() : _mensagens;

    /// <summary>0 Cadastro, 1 Mensagens (WhatsApp).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoCadastro))]
    [NotifyPropertyChangedFor(nameof(Mensagens))]
    private int _aba;

    public bool NoCadastro => Aba == 0;
}
