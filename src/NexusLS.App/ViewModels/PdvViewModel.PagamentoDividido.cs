using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Uma parte já lançada na tela "Dividir o pagamento" (com o X para tirar).</summary>
public partial class ParteLancadaViewModel : ObservableObject
{
    public ParteLancadaViewModel(string forma, string valor, string? detalhe, IRelayCommand<ParteLancadaViewModel> remover)
    {
        Forma = forma;
        Valor = valor;
        Detalhe = detalhe;
        Remover = remover;
    }

    public string Forma { get; }
    public string Valor { get; }
    public string? Detalhe { get; }
    public IRelayCommand<ParteLancadaViewModel> Remover { get; }
}

/// <summary>F9 no pagamento: o cliente paga uma parte em cada forma (dinheiro + Pix + cartão + a prazo).</summary>
public partial class PdvViewModel
{
    private SelecaoPagamentoDividido? _dividido;

    public ObservableCollection<OpcaoViewModel> OpcoesDividido { get; } = new();
    public ObservableCollection<OpcaoViewModel> OpcoesParcelaDividido { get; } = new();
    public ObservableCollection<ParteLancadaViewModel> PartesLancadas { get; } = new();

    [ObservableProperty] private string _divididoTotalTexto = "";
    [ObservableProperty] private string _divididoLancadoTexto = "";
    [ObservableProperty] private string _divididoFaltaTexto = "";
    [ObservableProperty] private string _divididoAcrescimoTexto = "";
    [ObservableProperty] private bool _divididoCompleto;
    [ObservableProperty] private string _divididoValorTexto = "";
    [ObservableProperty] private string _divididoRecebidoTexto = "";
    [ObservableProperty] private string _divididoTrocoTexto = "";

    public bool DivididoEmDinheiro => _dividido?.Forma == FormaPagamento.Dinheiro;
    public bool DivididoEmCredito => _dividido?.Forma == FormaPagamento.CartaoCredito;
    public bool DivididoEmAPrazo => _dividido?.Forma == FormaPagamento.APrazo;

    /// <summary>"Crediário em 3 parcelas (↑ mais · ↓ menos)": quantas vezes a parte a prazo será paga.</summary>
    public string DivididoParcelasPrazoTexto => _dividido is null ? "" : _dividido.ParcelasPrazo <= 1
        ? "Crediário em 1 parcela, vence em 30 dias (↑ mais parcelas)"
        : $"Crediário em {_dividido.ParcelasPrazo} parcelas, de 30 em 30 dias (↑ mais · ↓ menos)";
    public bool DivididoTemPartes => PartesLancadas.Count > 0;

    partial void OnDivididoValorTextoChanged(string value)
    {
        if (_dividido is null || _atualizandoDividido) return;
        _dividido.ValorTexto = value;
        AtualizarTrocoDividido();
    }

    partial void OnDivididoRecebidoTextoChanged(string value)
    {
        if (_dividido is null || _atualizandoDividido) return;
        _dividido.RecebidoTexto = value;
        AtualizarTrocoDividido();
    }

    private bool _atualizandoDividido;

    /// <summary>Código do vale-troca aplicado antes de abrir o pagamento dividido (null = sem vale).</summary>
    private string? _valeDoDividido;

    [ObservableProperty] private string _divididoValeTexto = "";

    /// <summary>F9 no pagamento: abre a tela para dividir o valor da venda em mais de uma forma.</summary>
    private void AbrirPagamentoDividido()
    {
        if (_pagamento is null) return;
        if (_pagamento.ValeCobreTudo)
        {
            MostrarErro("O vale-troca já paga a venda inteira: não há o que dividir. Tecle Enter para finalizar (ou F6 tira o vale).");
            return;
        }

        // Com vale-troca aplicado (F6), o vale paga a parte dele e só o RESTO é dividido entre as formas.
        _valeDoDividido = _pagamento.ValeCodigo;
        DivididoValeTexto = _valeDoDividido is null
            ? ""
            : $"Vale-troca {_valeDoDividido} já paga {Dinheiro.Formatar(_pagamento.ValeAplicadoCentavos)}: divida só o resto.";
        var clienteId = _clienteFixo?.Id ?? ClienteDaVenda?.Id;
        _dividido = new SelecaoPagamentoDividido(_pagamento.RestoCentavos, clienteId);
        PartesLancadas.Clear();
        OpcoesDividido.Clear();
        foreach (var forma in SelecaoPagamentoDividido.Formas)
            OpcoesDividido.Add(new OpcaoViewModel(forma switch
            {
                FormaPagamento.CartaoDebito => "Débito",
                FormaPagamento.CartaoCredito => "Crédito",
                _ => SelecaoPagamento.Nome(forma)
            }));
        OpcoesParcelaDividido.Clear();
        for (var n = 1; n <= SelecaoPagamento.MaxParcelas; n++)
            OpcoesParcelaDividido.Add(new OpcaoViewModel($"{n}x", $"{TaxasCartao.Percentual(n):0}%"));

        Mensagem = "";
        AtualizarDividido();
        IrPara(EtapaPdv.PagamentoDividido);
    }

    /// <summary>Esc: volta ao pagamento de uma forma só, sem guardar o que foi lançado.</summary>
    private void FecharPagamentoDividido()
    {
        _dividido = null;
        PartesLancadas.Clear();
        Mensagem = "";
        AtualizarPagamento();
        IrPara(EtapaPdv.Pagamento);
    }

    private void AtualizarDividido()
    {
        var d = _dividido!;
        for (var i = 0; i < OpcoesDividido.Count; i++)
        {
            var forma = SelecaoPagamentoDividido.Formas[i];
            OpcoesDividido[i].Selecionada = forma == d.Forma;
        }
        for (var i = 0; i < OpcoesParcelaDividido.Count; i++) OpcoesParcelaDividido[i].Selecionada = i + 1 == d.Parcelas;

        PartesLancadas.Clear();
        foreach (var p in d.Partes)
        {
            var nome = SelecaoPagamento.Nome(p.Forma) + (p.Forma == FormaPagamento.CartaoCredito && p.Parcelas > 1 ? $" em {p.Parcelas}x" : "");
            string? detalhe = null;
            if (p.Forma == FormaPagamento.Dinheiro && p.ValorRecebidoCentavos is long r && r > p.ValorCentavos)
                detalhe = $"recebido {Dinheiro.Formatar(r)} · troco {Dinheiro.Formatar(r - p.ValorCentavos)}";
            else if (p.Forma == FormaPagamento.CartaoCredito && TaxasCartao.Acrescimo(p.ValorCentavos, p.Parcelas) > 0)
                detalhe = $"+ {Dinheiro.Formatar(TaxasCartao.Acrescimo(p.ValorCentavos, p.Parcelas))} de acréscimo";
            else if (p.Forma == FormaPagamento.APrazo)
                detalhe = d.ParcelasPrazoDaParteLancada > 1 ? $"vai para a conta do cliente em {d.ParcelasPrazoDaParteLancada} parcelas" : "vai para a conta do cliente";
            PartesLancadas.Add(new ParteLancadaViewModel(nome, Dinheiro.Formatar(p.ValorCentavos), detalhe, RemoverParteCommand));
        }

        DivididoTotalTexto = Dinheiro.Formatar(d.BaseCentavos);
        DivididoLancadoTexto = Dinheiro.Formatar(d.LancadoCentavos);
        DivididoFaltaTexto = Dinheiro.Formatar(Math.Max(0, d.FaltaCentavos));
        DivididoAcrescimoTexto = d.AcrescimoCentavos > 0
            ? $"Acréscimo do crédito: {Dinheiro.Formatar(d.AcrescimoCentavos)} · o cliente paga {Dinheiro.Formatar(d.TotalACobrarCentavos)} ao todo"
            : "";
        DivididoCompleto = d.Completo;

        _atualizandoDividido = true;
        DivididoValorTexto = d.ValorTexto;
        DivididoRecebidoTexto = d.RecebidoTexto;
        _atualizandoDividido = false;

        OnPropertyChanged(nameof(DivididoEmDinheiro));
        OnPropertyChanged(nameof(DivididoEmCredito));
        OnPropertyChanged(nameof(DivididoEmAPrazo));
        OnPropertyChanged(nameof(DivididoParcelasPrazoTexto));
        OnPropertyChanged(nameof(DivididoTemPartes));
        AtualizarTrocoDividido();
    }

    private void AtualizarTrocoDividido()
    {
        var d = _dividido;
        if (d is null || d.Forma != FormaPagamento.Dinheiro) { DivididoTrocoTexto = ""; return; }
        var valor = d.ValorCentavos;
        var recebido = string.IsNullOrWhiteSpace(d.RecebidoTexto) ? valor : d.RecebidoCentavos;
        DivididoTrocoTexto = valor is long v && recebido is long r && r >= v ? (r > v ? $"Troco: {Dinheiro.Formatar(r - v)}" : "") : "";
    }

    [RelayCommand]
    private void RemoverParte(ParteLancadaViewModel? parte)
    {
        if (_dividido is null || parte is null) return;
        var indice = PartesLancadas.IndexOf(parte);
        if (_dividido.Remover(indice))
        {
            Mensagem = "";
            AtualizarDividido();
        }
    }

    private bool TeclaPagamentoDividido(ComandoTecla tecla)
    {
        if (_dividido is null) return false;
        switch (tecla)
        {
            case ComandoTecla.Esquerda: _dividido.Anterior(); Mensagem = ""; AtualizarDividido(); return true;
            case ComandoTecla.Direita: _dividido.Proxima(); Mensagem = ""; AtualizarDividido(); return true;
            case ComandoTecla.Cima: if (_dividido.MaisParcelas()) AtualizarDividido(); return true;
            case ComandoTecla.Baixo: if (_dividido.MenosParcelas()) AtualizarDividido(); return true;
            case ComandoTecla.Enter:
                if (_dividido.Completo) { _ = ExecutarOcupadoAsync(FinalizarVendaAsync); return true; }
                LancarParte();
                return true;
            case ComandoTecla.F10:
                _ = ExecutarOcupadoAsync(FinalizarVendaAsync);
                return true;
            case ComandoTecla.Esc: FecharPagamentoDividido(); return true;
            default: return false;
        }
    }

    private void LancarParte()
    {
        var erro = _dividido!.Lancar();
        if (erro is not null) { MostrarErro(erro); return; }

        Mensagem = "";
        AtualizarDividido();
        if (_dividido.Completo) MostrarSucesso("Tudo lançado. Tecle Enter para finalizar a venda.");
        FocoSolicitado?.Invoke(AlvoFoco.ValorDividido);
    }
}
