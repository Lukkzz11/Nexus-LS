using System.IO;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Um tema pronto na tela de Aparência (cartão com as duas cores).</summary>
public sealed partial class CartaoTema : ObservableObject
{
    public CartaoTema(TemaPronto tema) => Tema = tema;
    public TemaPronto Tema { get; }
    public string Nome => Tema.Nome;
    public string Principal => Tema.Principal;
    public string Menu => Tema.Menu;
    [ObservableProperty] private bool _escolhido;
}

public sealed record LinhaAvisoCor(bool Ok, string Texto);

/// <summary>Editor de tema (Configurações › Aparência › Cores da empresa): vale na hora e fica guardado neste computador.</summary>
public partial class ConfiguracoesViewModel
{
    public ObservableCollection<CartaoTema> TemasProntos { get; } = new(TemaDaEmpresa.Prontos.Select(t => new CartaoTema(t)));
    public ObservableCollection<LinhaAvisoCor> AvisosDeCor { get; } = new();

    /// <summary>A tela liga isto ao GerenciadorDeTema; nos testes fica vazio.</summary>
    public Action<CoresDaEmpresa> AoMudarCores { get; set; } = _ => { };

    /// <summary>A tela abre o seletor de cor: recebe o título e a cor atual, devolve a escolhida (ou nulo se cancelou).</summary>
    public Func<string, string, string?> EscolherCor { get; set; } = (_, _) => null;

    /// <summary>A tela mexe na área de transferência (o ViewModel não conhece o Windows).</summary>
    public Action<string> CopiarTexto { get; set; } = _ => { };
    public Func<string> LerTextoCopiado { get; set; } = () => "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CorPrincipalPincel))] private string _corPrincipal = TemaDaEmpresa.PrincipalPadrao;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CorMenuPincel))] private string _corMenuLateral = TemaDaEmpresa.MenuPadrao;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CorFundoPincel))] private string _corFundoTela = "";
    [ObservableProperty] private bool _fundoPersonalizado;
    [ObservableProperty] private string _mensagemCores = "";
    [ObservableProperty] private bool _mensagemCoresEhErro;
    [ObservableProperty] private bool _temaPersonalizado;

    public string CorPrincipalPincel => TemaDaEmpresa.Normalizar(CorPrincipal) ?? TemaDaEmpresa.PrincipalPadrao;
    public string CorMenuPincel => TemaDaEmpresa.Normalizar(CorMenuLateral) ?? TemaDaEmpresa.MenuPadrao;
    public string CorFundoPincel => TemaDaEmpresa.Normalizar(CorFundoTela) ?? "#F4F6F9";

    private bool _atualizandoCores;

    /// <summary>As cores que estão na tela agora (vazio onde é o padrão do Nexus).</summary>
    public CoresDaEmpresa CoresDaTela
    {
        get
        {
            var p = TemaDaEmpresa.Normalizar(CorPrincipal) ?? "";
            var m = TemaDaEmpresa.Normalizar(CorMenuLateral) ?? "";
            var f = FundoPersonalizado ? TemaDaEmpresa.Normalizar(CorFundoTela) ?? "" : "";
            if (p.Equals(TemaDaEmpresa.PrincipalPadrao, StringComparison.OrdinalIgnoreCase) && m.Equals(TemaDaEmpresa.MenuPadrao, StringComparison.OrdinalIgnoreCase) && f == "")
                return CoresDaEmpresa.Padrao;
            return new CoresDaEmpresa(p, m, f);
        }
    }

    private void CarregarCores(Preferencias p)
    {
        _atualizandoCores = true;
        CorPrincipal = TemaDaEmpresa.Normalizar(p.CorPrincipal) ?? TemaDaEmpresa.PrincipalPadrao;
        CorMenuLateral = TemaDaEmpresa.Normalizar(p.CorMenu) ?? TemaDaEmpresa.MenuPadrao;
        var fundo = TemaDaEmpresa.Normalizar(p.CorFundoTela);
        FundoPersonalizado = fundo is not null;
        CorFundoTela = fundo ?? "";
        _atualizandoCores = false;
        AtualizarSituacaoDasCores();
    }

    partial void OnCorPrincipalChanged(string value) => AoEditarCor();
    partial void OnCorMenuLateralChanged(string value) => AoEditarCor();
    partial void OnCorFundoTelaChanged(string value) => AoEditarCor();
    partial void OnFundoPersonalizadoChanged(bool value)
    {
        if (value && TemaDaEmpresa.Normalizar(CorFundoTela) is null) { _atualizandoCores = true; CorFundoTela = "#FBEFF4"; _atualizandoCores = false; OnPropertyChanged(nameof(CorFundoPincel)); }
        AoEditarCor();
    }

    private void AoEditarCor()
    {
        if (_atualizandoCores || _carregandoPreferencias || _preferencias is null) return;
        // Só vale quando o que está escrito é uma cor de verdade (digitando "#DB27" ainda não muda nada).
        if (TemaDaEmpresa.Normalizar(CorPrincipal) is null || TemaDaEmpresa.Normalizar(CorMenuLateral) is null) return;
        if (FundoPersonalizado && TemaDaEmpresa.Normalizar(CorFundoTela) is null) return;
        AplicarECarregar();
    }

    private void AplicarECarregar()
    {
        var cores = CoresDaTela;
        try
        {
            var p = _preferencias!.Carregar();
            p.CorPrincipal = cores.Principal; p.CorMenu = cores.Menu; p.CorFundoTela = cores.Fundo;
            _preferencias.Salvar(p);
            AoMudarCores(cores);
            MensagemCores = ""; MensagemCoresEhErro = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MensagemCoresEhErro = true;
            MensagemCores = "Não foi possível guardar as cores: " + ex.Message;
        }
        AtualizarSituacaoDasCores();
    }

    private void AtualizarSituacaoDasCores()
    {
        var atual = CoresDaTela;
        TemaPersonalizado = !atual.EhPadrao && !TemaDaEmpresa.Prontos.Any(t => Igual(t.Principal, atual.Principal) && Igual(t.Menu, atual.Menu) && atual.Fundo == "");
        foreach (var c in TemasProntos)
            c.Escolhido = atual.Fundo == "" && Igual(c.Principal, TemaDaEmpresa.Normalizar(CorPrincipal)) && Igual(c.Menu, TemaDaEmpresa.Normalizar(CorMenuLateral));
        AvisosDeCor.Clear();
        foreach (var a in TemaDaEmpresa.Conferir(atual)) AvisosDeCor.Add(new LinhaAvisoCor(a.Ok, a.Texto));
    }

    private static bool Igual(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    [RelayCommand]
    private void EscolherTemaPronto(CartaoTema? cartao)
    {
        if (cartao is null || _preferencias is null) return;
        _atualizandoCores = true;
        CorPrincipal = cartao.Principal; CorMenuLateral = cartao.Menu; FundoPersonalizado = false; CorFundoTela = "";
        _atualizandoCores = false;
        AplicarECarregar();
        MensagemCores = $"Tema “{cartao.Nome}” aplicado.";
    }

    [RelayCommand]
    private void EscolherCorPrincipal()
    {
        if (EscolherCor("Cor principal", CorPrincipalPincel) is { } nova) CorPrincipal = nova;
    }

    [RelayCommand]
    private void EscolherCorMenu()
    {
        if (EscolherCor("Cor do menu lateral", CorMenuPincel) is { } nova) CorMenuLateral = nova;
    }

    [RelayCommand]
    private void EscolherCorFundo()
    {
        if (EscolherCor("Fundo das telas", CorFundoPincel) is { } nova) { CorFundoTela = nova; FundoPersonalizado = true; }
    }

    [RelayCommand]
    private void RestaurarCoresPadrao()
    {
        if (_preferencias is null) return;
        _atualizandoCores = true;
        CorPrincipal = TemaDaEmpresa.PrincipalPadrao; CorMenuLateral = TemaDaEmpresa.MenuPadrao; FundoPersonalizado = false; CorFundoTela = "";
        _atualizandoCores = false;
        AplicarECarregar();
        MensagemCores = "Cores do Nexus restauradas.";
    }

    [RelayCommand]
    private void CopiarCodigoDoTema()
    {
        var codigo = TemaDaEmpresa.Codigo(CoresDaTela);
        CopiarTexto(codigo);
        MensagemCoresEhErro = false;
        MensagemCores = "Código copiado: " + codigo;
    }

    [RelayCommand]
    private void ColarCodigoDoTema()
    {
        if (!TemaDaEmpresa.TentarLerCodigo(LerTextoCopiado(), out var cores))
        {
            MensagemCoresEhErro = true;
            MensagemCores = "O que está copiado não é um código de tema do Nexus (começa com NEXUS-TEMA:).";
            return;
        }
        _atualizandoCores = true;
        CorPrincipal = cores.Principal; CorMenuLateral = cores.Menu;
        FundoPersonalizado = cores.Fundo != ""; CorFundoTela = cores.Fundo;
        _atualizandoCores = false;
        AplicarECarregar();
        MensagemCores = "Tema colado e aplicado.";
    }
}
