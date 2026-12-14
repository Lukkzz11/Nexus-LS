using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>
/// Painel da direita do PDV, como na web aprovada: o total com subtotal e desconto, o cartão do cliente
/// e o cartão do desconto na venda. O F10 continua igual: o desconto escrito aqui já vem preenchido na janela
/// de desconto, e o cliente escolhido aqui vai junto na venda (em qualquer forma de pagamento).
/// </summary>
public partial class PdvViewModel
{
    // ----- Cliente da venda -----

    /// <summary>Cliente escolhido no painel (nulo = consumidor final).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemClienteDaVenda))]
    [NotifyPropertyChangedFor(nameof(ClienteDaVendaIniciais))]
    [NotifyPropertyChangedFor(nameof(ClienteDaVendaInfo))]
    private Cliente? _clienteDaVenda;

    public bool TemClienteDaVenda => ClienteDaVenda is not null;
    public string ClienteDaVendaIniciais => ClienteDaVenda is null ? "" : VendaClienteViewModel.IniciaisDe(ClienteDaVenda.Nome);
    public string ClienteDaVendaInfo => ClienteDaVenda is null ? ""
        : string.Join(" · ", new[] { ClienteDaVenda.Telefone, ClienteDaVenda.Cidade }.Where(t => !string.IsNullOrWhiteSpace(t)));

    /// <summary>A busca de cliente do painel está aberta.</summary>
    [ObservableProperty] private bool _escolhendoCliente;
    [ObservableProperty] private string _buscaClientePainel = "";
    public ObservableCollection<Cliente> ClientesPainel { get; } = new();
    private CancellationTokenSource? _clientesPainelCts;

    [RelayCommand]
    private void EscolherCliente()
    {
        if (_clienteFixo is not null) return; // na Venda Cliente o cliente já está escolhido
        EscolhendoCliente = !EscolhendoCliente;
        CadastroRapidoAberto = false;
        if (!EscolhendoCliente) return;
        BuscaClientePainel = "";
        _ = BuscarClientesPainelAsync();
    }

    partial void OnBuscaClientePainelChanged(string value) => _ = BuscarClientesPainelAsync();

    private async Task BuscarClientesPainelAsync()
    {
        if (!EscolhendoCliente) return;
        _clientesPainelCts?.Cancel();
        var cts = _clientesPainelCts = new CancellationTokenSource();
        try
        {
            await Task.Delay(120, cts.Token);
            var lista = await _clientes.BuscarAsync(BuscaClientePainel);
            if (cts.IsCancellationRequested) return;
            ClientesPainel.Clear();
            foreach (var c in lista.Take(6)) ClientesPainel.Add(c);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            MostrarErro("Erro ao buscar clientes: " + ex.Message);
        }
    }

    [RelayCommand]
    private void UsarCliente(Cliente? cliente)
    {
        cliente ??= ClientesPainel.FirstOrDefault();
        if (cliente is null) return;
        ClienteDaVenda = cliente;
        EscolhendoCliente = false;
        BuscaClientePainel = "";
        ClientesPainel.Clear();
        if (cliente.CompraNoAtacado && !EhAtacado) AplicarTabelaDoCliente();   // cliente de atacado: a venda já entra na tabela Atacado
        FocoSolicitado?.Invoke(AlvoFoco.Busca);
    }

    [RelayCommand]
    private void TirarCliente()
    {
        ClienteDaVenda = null;
        EscolhendoCliente = false;
    }

    // ----- Desconto na venda -----

    /// <summary>% (padrão, como na web) ou R$.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DescontoPainelEmReais))]
    private bool _descontoPainelPercentual = true;
    public bool DescontoPainelEmReais => !DescontoPainelPercentual;

    [ObservableProperty] private string _descontoPainelTexto = "";

    [RelayCommand] private void DescontoPainelPorcento() => DescontoPainelPercentual = true;
    [RelayCommand] private void DescontoPainelReais() => DescontoPainelPercentual = false;

    partial void OnDescontoPainelPercentualChanged(bool value) => AtualizarPainel();
    partial void OnDescontoPainelTextoChanged(string value) => AtualizarPainel();
    partial void OnDescontoPorPecaTextoChanged(string value) => AtualizarPainel();

    /// <summary>O desconto do painel em centavos (0 se vazio ou inválido).</summary>
    public long DescontoPainelCentavos
    {
        get
        {
            var sel = SelecaoDoPainel();
            // Venda Cliente sem desconto no painel: vale o desconto por peça.
            if (sel is null) return _clienteFixo is not null && DescontoPorPeca is long porPeca ? DescontoDasPecas(porPeca) : 0;
            try { return sel.Resolver(_carrinho.SubtotalCentavos).ValorEmCentavos; }
            catch (RegraDeNegocioException) { return 0; }
        }
    }

    private SelecaoDesconto? SelecaoDoPainel()
    {
        if (string.IsNullOrWhiteSpace(DescontoPainelTexto)) return null;
        var sel = new SelecaoDesconto { Texto = DescontoPainelTexto.Trim() };
        if (DescontoPainelPercentual) sel.Direita();
        return sel;
    }

    public string DescontoPainelNota
    {
        get
        {
            var sel = SelecaoDoPainel();
            if (sel is null) return _clienteFixo is not null && DescontoPainelCentavos > 0
                ? "Vazio: vale o desconto por peça da Venda Cliente."
                : "Pode ficar vazio (sem desconto).";
            var subtotal = _carrinho.SubtotalCentavos;
            try
            {
                var d = sel.Resolver(subtotal).ValorEmCentavos;
                if (d == 0) return subtotal == 0 ? "O desconto entra quando houver itens." : "Pode ficar vazio (sem desconto).";
                var texto = $"{Dinheiro.Formatar(d)} de desconto";
                if (!DescontoPainelPercentual && subtotal > 0) texto += $" ({Math.Round(d * 100m / subtotal):0}%)";
                var limite = Seguranca.Alcada.Config().DescontoMaximoSemGerentePercent;
                if (NexusLS.Core.Seguranca.RegrasSeguranca.DescontoPrecisaDeGerente(d, subtotal, limite))
                    texto += $" · acima de {limite}%: pede a senha do gerente";
                return texto;
            }
            catch (RegraDeNegocioException ex)
            {
                return ex.Message;
            }
        }
    }

    public bool DescontoPainelInvalido
    {
        get
        {
            var sel = SelecaoDoPainel();
            if (sel is null) return false;
            try { sel.Resolver(_carrinho.SubtotalCentavos); return false; }
            catch (RegraDeNegocioException) { return true; }
        }
    }

    // ----- Total com subtotal e desconto -----

    public string DescontoLinhaTexto => DescontoPainelCentavos is var d and > 0 ? "− " + Dinheiro.Formatar(d) : "—";
    public long TotalPainelCentavos => _carrinho.SubtotalCentavos - DescontoPainelCentavos;
    /// <summary>"R$ 1.234" e ",56" separados: os centavos ficam pequenos, como na web.</summary>
    public string TotalPainelInteiro => Dinheiro.Formatar(TotalPainelCentavos) is var t && t.LastIndexOf(',') is var i and > 0 ? t[..i] : Dinheiro.Formatar(TotalPainelCentavos);
    public string TotalPainelCentavosTexto => Dinheiro.Formatar(TotalPainelCentavos) is var t && t.LastIndexOf(',') is var i and > 0 ? t[i..] : "";
    public string PecasPainelTexto => _carrinho.Vazio
        ? "Nenhuma peça"
        : $"{_carrinho.QuantidadeTotal} peça(s) em {_carrinho.Linhas.Count} linha(s)";

    /// <summary>Recalcula os textos do painel (chamado quando o carrinho ou o desconto mudam).</summary>
    private void AtualizarPainel()
    {
        OnPropertyChanged(nameof(DescontoPainelCentavos));
        OnPropertyChanged(nameof(DescontoPainelNota));
        OnPropertyChanged(nameof(DescontoPainelInvalido));
        OnPropertyChanged(nameof(DescontoLinhaTexto));
        OnPropertyChanged(nameof(TotalPainelCentavos));
        OnPropertyChanged(nameof(TotalPainelInteiro));
        OnPropertyChanged(nameof(TotalPainelCentavosTexto));
        OnPropertyChanged(nameof(PecasPainelTexto));
    }

    /// <summary>Depois da venda (ou do carrinho esvaziado): volta para consumidor final e sem desconto.</summary>
    private void LimparPainel()
    {
        ClienteDaVenda = null;
        EscolhendoCliente = false;
        DescontoPainelTexto = "";
        AtualizarPainel();
    }

    /// <summary>Na abertura da janela de desconto (F10): o que foi escrito no painel já vem preenchido.</summary>
    private bool AplicarDescontoDoPainel()
    {
        if (SelecaoDoPainel() is not { } sel) return false;
        _descontoSel = sel;
        DescontoTexto = sel.Texto;
        _descontoSel.Texto = DescontoTexto;
        return true;
    }
}
