using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.App.Aparencia;
using NexusLS.App.Seguranca;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>
/// Menu lateral como na web aprovada: topo pequeno com a marca e a loja, "Recolher menu" (só ícones)
/// e o rodapé com Versão, Nuvem, Tema e Usuário, cada um clicável.
/// </summary>
public partial class MainViewModel
{
    // ----- Recolher -----
    [ObservableProperty] private bool _menuRecolhido;
    public bool MenuAberto => !MenuRecolhido;
    partial void OnMenuRecolhidoChanged(bool value) => OnPropertyChanged(nameof(MenuAberto));

    [RelayCommand]
    private void AlternarMenu() => DefinirMenuRecolhido(!MenuRecolhido);

    /// <summary>Recolhe ou abre o menu e guarda a escolha (também chamado pelas Configurações › Aparência).</summary>
    public void DefinirMenuRecolhido(bool recolhido)
    {
        MenuRecolhido = recolhido;
        try
        {
            var p = _servicos.Preferencias.Carregar();
            p.MenuRecolhido = MenuRecolhido;
            _servicos.Preferencias.Salvar(p);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RegraDeNegocioException) { /* fica só nesta sessão */ }
    }

    private void IniciarMenu()
    {
        MenuRecolhido = _servicos.Preferencias.Carregar().MenuRecolhido;
        NexusLS.App.Aparencia.MarcaDoMenu.Aplicar(_servicos.Preferencias.Carregar());
        NexusLS.App.Aparencia.MarcaDoMenu.Mudou += () =>
        {
            OnPropertyChanged(nameof(MarcaNomeTexto));
            OnPropertyChanged(nameof(MarcaLojaTexto));
            OnPropertyChanged(nameof(MarcaLogo));
            OnPropertyChanged(nameof(TemLogoPropria));
        };
        IniciarImpressora();
        GerenciadorDeTema.Mudou += _ => AvisarTema();
        Atualizacao.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(AtualizacaoViewModel.VersaoNova)) { OnPropertyChanged(nameof(TemVersaoNova)); OnPropertyChanged(nameof(VersaoDetalhe)); }
        };
    }

    // ----- Topo -----
    /// <summary>"Life Surf · Loja 1" (o nome da loja; sem nome, "Loja").</summary>
    public string MarcaLojaTexto => !string.IsNullOrWhiteSpace(NexusLS.App.Aparencia.MarcaDoMenu.Subtitulo) ? NexusLS.App.Aparencia.MarcaDoMenu.Subtitulo
        : string.IsNullOrWhiteSpace(LojaNomeTexto) ? "Loja" : LojaNomeTexto;

    /// <summary>Nome ao lado da logo (Configurações › Aparência); sem escolha, "Nexus LS".</summary>
    public string MarcaNomeTexto => NexusLS.App.Aparencia.MarcaDoMenu.Nome;
    public System.Windows.Media.ImageSource MarcaLogo => NexusLS.App.Aparencia.MarcaDoMenu.Logo;
    /// <summary>Logo da loja: sem cantos arredondados nem recorte; o padrão do Nexus continua recortado em quadrado.</summary>
    public bool TemLogoPropria => NexusLS.App.Aparencia.MarcaDoMenu.TemLogoPropria;

    // ----- Versão -----
    public string VersaoCurta => "Versão " + NexusLS.Core.Atualizacao.VersaoPrograma.Atual().ToString();
    public bool TemVersaoNova => Atualizacao.VersaoNova.Length > 0;
    public string VersaoDetalhe => TemVersaoNova ? $"Nova {Atualizacao.VersaoNova} disponível" : "Versão e licença · Atualizador";

    // ----- Nuvem -----
    public bool NuvemConectada => BancoTexto.StartsWith("Conectado", StringComparison.Ordinal);
    /// <summary>Nuvem vermelha com X: nenhuma das três conexões está funcionando.</summary>
    public bool NuvemTodaCaida => !(BolinhaFirebase || BolinhaCatalogo || BolinhaMobile);
    public string NuvemTitulo => NuvemConectada ? "Nuvem: conectado" : "Nuvem: não conectado";
    partial void OnBancoTextoChanged(string value)
    {
        OnPropertyChanged(nameof(NuvemConectada));
        OnPropertyChanged(nameof(NuvemTitulo));
        OnPropertyChanged(nameof(NuvemTodaCaida));
    }
    partial void OnBolinhaFirebaseChanged(bool value) => OnPropertyChanged(nameof(NuvemTodaCaida));
    partial void OnBolinhaCatalogoChanged(bool value) => OnPropertyChanged(nameof(NuvemTodaCaida));
    partial void OnBolinhaMobileChanged(bool value) => OnPropertyChanged(nameof(NuvemTodaCaida));

    // ----- Tema: um clique troca Claro → Escuro → Automático -----
    public bool TemaEscuro => GerenciadorDeTema.EscuroAtivo;
    public string TemaTitulo => (GerenciadorDeTema.EscuroAtivo ? "Tema escuro" : "Tema claro")
                                + (GerenciadorDeTema.Modo == ModoTema.Automatico ? " (automático)" : "");

    private void AvisarTema()
    {
        OnPropertyChanged(nameof(TemaEscuro));
        OnPropertyChanged(nameof(TemaTitulo));
    }

    [RelayCommand]
    private void TrocarTema()
    {
        var proximo = GerenciadorDeTema.Modo switch
        {
            ModoTema.Claro => ModoTema.Escuro,
            ModoTema.Escuro => ModoTema.Automatico,
            _ => ModoTema.Claro
        };
        GerenciadorDeTema.Definir(proximo);
        try
        {
            var p = _servicos.Preferencias.Carregar();
            p.Tema = proximo.ToString();
            _servicos.Preferencias.Salvar(p);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RegraDeNegocioException) { /* vale só nesta sessão */ }
        AvisarTema();
    }

    // ----- Usuário -----
    public string UsuarioNome => Sessao.Atual?.Nome ?? "";
    public string UsuarioIniciais => Sessao.Atual is { } f ? VendaClienteViewModel.IniciaisDe(f.Nome) : "";
}
