using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.App.Seguranca;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Etapa desconto e pagamento: fechar a venda (grava venda e baixa de estoque pelo VendaService).</summary>
public partial class PdvViewModel
{
    // ================= Etapa: desconto → pagamento =================

    [ObservableProperty] private string _acrescimoTexto = "";

    /// <summary>Linha do vale-troca no pagamento ("Vale VT... paga R$ 30,00 · falta R$ 20,00"); vazia sem vale.</summary>
    [ObservableProperty] private string _valeTexto = "";

    /// <summary>A tela de pagamento mostra a dica do F6 só quando o programa tem o serviço de trocas.</summary>
    public bool AceitaVale => Trocas is not null;

    /// <summary>
    /// F6 no pagamento: lê o código do vale-troca e abate o saldo dele do total (o resto vai pela forma escolhida). Com um
    /// vale já aplicado, o F6 tira o vale. O VendaService confere o vale de novo ao gravar.
    /// </summary>
    private async Task UsarValeAsync()
    {
        if (_pagamento is null || Trocas is null) return;
        if (_pagamento.ValeCodigo is not null)
        {
            _pagamento.RemoverVale();
            ValorRecebidoTexto = _pagamento.ValorRecebidoTexto;
            AtualizarPagamento();
            MostrarSucesso("Vale-troca retirado desta venda.");
            return;
        }

        var codigo = PedirCodigoVale?.Invoke();
        if (string.IsNullOrWhiteSpace(codigo)) return;
        var vale = await Trocas.ConsultarValeAsync(codigo);
        if (vale is null) { MostrarErro("Vale-troca não encontrado. Confira o código."); return; }
        if (vale.Cancelado) { MostrarErro($"O vale-troca {vale.Codigo} foi cancelado."); return; }
        if (vale.SaldoCentavos <= 0) { MostrarErro($"O vale-troca {vale.Codigo} já foi usado (sem saldo)."); return; }

        _pagamento.AplicarVale(vale.Codigo, vale.SaldoCentavos);
        ValorRecebidoTexto = _pagamento.ValorRecebidoTexto;
        AtualizarPagamento();
        MostrarSucesso(_pagamento.ValeCobreTudo
            ? "Vale-troca aplicado: paga a venda inteira. Tecle Enter para finalizar."
            : $"Vale-troca aplicado. Falta {Dinheiro.Formatar(_pagamento.RestoCentavos)}: escolha como pagar o resto.");
        FocoSolicitado?.Invoke(EmDinheiro ? AlvoFoco.ValorRecebido : AlvoFoco.Modal);
    }

    private void AbrirDesconto()
    {
        if (_carrinho.Vazio)
        {
            MostrarErro("O carrinho está vazio. Adicione um produto antes de fechar a venda.");
            return;
        }
        if (_clienteFixo is not null && DescontoPorPeca is null)
        {
            MostrarErro("O desconto por peça não é um valor válido. Exemplo: 2,00");
            return;
        }

        if (!AplicarDescontoDoPainel())
        {
            _descontoSel = new SelecaoDesconto();
            DescontoTexto = DescontoInicial();
            _descontoSel.Texto = DescontoTexto; // se o texto não mudou, o evento não dispara
        }
        AtualizarOpcoesDesconto();
        AtualizarResumoDesconto();
        Mensagem = "";
        IrPara(EtapaPdv.Desconto);
    }

    private void ConfirmarDesconto()
    {
        try
        {
            _descontoResolvido = _descontoSel.Resolver(_carrinho.SubtotalCentavos);
        }
        catch (RegraDeNegocioException ex)
        {
            MostrarErro(ex.Message);
            return;
        }

        // Desconto grande demais para o balcão dar sozinho: só com um gerente.
        var limiteDesconto = Alcada.Config().DescontoMaximoSemGerentePercent;
        if (NexusLS.Core.Seguranca.RegrasSeguranca.DescontoPrecisaDeGerente(_descontoResolvido.ValorEmCentavos, _carrinho.SubtotalCentavos, limiteDesconto)
            && !Alcada.Solicitar($"Desconto de {Dinheiro.Formatar(_descontoResolvido.ValorEmCentavos)} na venda (acima de {limiteDesconto}%)."))
        {
            MostrarErro($"Desconto acima de {limiteDesconto}% precisa da autorização de um gerente.");
            return;
        }

        var total = _carrinho.SubtotalCentavos - _descontoResolvido.ValorEmCentavos;
        _pagamento = new SelecaoPagamento(total) { ClienteDaVendaId = ClienteDaVenda?.Id };
        EscolhendoParcelas = false;
        if (_clienteFixo is not null) PrepararPagamentoDoCliente();
        TotalFinalTexto = Dinheiro.Formatar(total);
        AplicarValeDaTroca();
        ValorRecebidoTexto = _pagamento.ValorRecebidoTexto;
        ClienteBusca = "";
        ClientesResultado.Clear();

        OpcoesPagamento.Clear();
        foreach (var forma in SelecaoPagamento.Formas) OpcoesPagamento.Add(new OpcaoViewModel(SelecaoPagamento.Nome(forma)));
        OpcoesParcela.Clear();
        for (var n = 1; n <= SelecaoPagamento.MaxParcelas; n++)
            OpcoesParcela.Add(new OpcaoViewModel($"{n}x", $"{TaxasCartao.Percentual(n):0}% de acréscimo"));

        Mensagem = "";
        AtualizarPagamento();
        IrPara(EtapaPdv.Pagamento);
    }

    /// <summary>No crédito: true depois do Enter que leva às parcelas (as setas passam a escolher o número delas).</summary>
    [ObservableProperty] private bool _escolhendoParcelas;

    private void AtualizarOpcoesDesconto()
    {
        if (OpcoesDesconto.Count == 0)
        {
            OpcoesDesconto.Add(new OpcaoViewModel("R$", "valor em reais"));
            OpcoesDesconto.Add(new OpcaoViewModel("%", "percentual"));
        }
        OpcoesDesconto[0].Selecionada = _descontoSel.Tipo == TipoDesconto.Reais;
        OpcoesDesconto[1].Selecionada = _descontoSel.Tipo == TipoDesconto.Percentual;
        DescontoDica = _descontoSel.Tipo == TipoDesconto.Reais ? "Digite o valor. Ex.: 5,00" : "Digite o percentual. Ex.: 10";
        AtualizarResumoDesconto();
    }

    private void AtualizarResumoDesconto()
    {
        var subtotal = _carrinho.SubtotalCentavos;
        try
        {
            var d = _descontoSel.Resolver(subtotal);
            DescontoResumo = d.ValorEmCentavos > 0
                ? $"Desconto {Dinheiro.Formatar(d.ValorEmCentavos)}  ·  Total {Dinheiro.Formatar(subtotal - d.ValorEmCentavos)}"
                : $"Sem desconto  ·  Total {Dinheiro.Formatar(subtotal)}";
        }
        catch (RegraDeNegocioException)
        {
            DescontoResumo = "Valor inválido";
        }
    }

    /// <summary>Depois de ← →: outra forma de pagamento. Leva o cursor ao campo que ela pede.</summary>
    private void FormaMudou()
    {
        EscolhendoParcelas = false;
        AtualizarPagamento();
        Mensagem = "";

        if (EmAPrazo && _clienteFixo is not null)
        {
            PrepararPagamentoDoCliente();
            FocoSolicitado?.Invoke(AlvoFoco.Modal);
        }
        else if (EmAPrazo)
        {
            ClienteBusca = ClienteDaVenda?.Nome ?? ""; // o cliente escolhido no painel já vem na busca
            _ = AtualizarClientesAsync();
            FocoSolicitado?.Invoke(AlvoFoco.Cliente);
        }
        else
        {
            FocoSolicitado?.Invoke(EmDinheiro ? AlvoFoco.ValorRecebido : AlvoFoco.Modal);
        }
    }

    /// <summary>"À vista em 30 dias" ou "Em 3 parcelas (30, 60 e 90 dias)": o que o crediário vai fazer com essa venda.</summary>
    [ObservableProperty] private string _parcelasPrazoTexto = "";

    [RelayCommand]
    private void MaisParcelasPrazo() { if (_pagamento?.MaisParcelasPrazo() == true) AtualizarPagamento(); }

    [RelayCommand]
    private void MenosParcelasPrazo() { if (_pagamento?.MenosParcelasPrazo() == true) AtualizarPagamento(); }

    private static string DescreverParcelasPrazo(int n) => n <= 1
        ? "Uma parcela, vence em 30 dias"
        : $"{n} parcelas, de 30 em 30 dias (30 até {30 * n} dias)";

    private void AtualizarPagamento()
    {
        ParcelasPrazoTexto = DescreverParcelasPrazo(_pagamento!.ParcelasPrazo);
        for (var i = 0; i < OpcoesPagamento.Count; i++)
            OpcoesPagamento[i].Selecionada = SelecaoPagamento.Formas[i] == _pagamento!.Forma;
        for (var i = 0; i < OpcoesParcela.Count; i++)
            OpcoesParcela[i].Selecionada = i + 1 == _pagamento!.Parcelas;

        OnPropertyChanged(nameof(EmDinheiro));
        OnPropertyChanged(nameof(EmCredito));
        OnPropertyChanged(nameof(EmAPrazo));
        OnPropertyChanged(nameof(AceitaVale));
        TotalFinalTexto = Dinheiro.Formatar(_pagamento!.TotalCentavos);
        ValeTexto = _pagamento.ValeCodigo is null
            ? ""
            : $"Vale-troca {_pagamento.ValeCodigo}: paga {Dinheiro.Formatar(_pagamento.ValeAplicadoCentavos)} de {Dinheiro.Formatar(_pagamento.BaseCentavos)}"
              + (_pagamento.ValeCobreTudo
                  ? (_pagamento.ValeSaldoCentavos > _pagamento.BaseCentavos ? $" · sobram {Dinheiro.Formatar(_pagamento.ValeSaldoCentavos - _pagamento.BaseCentavos)} no vale" : "")
                  : $" · falta {Dinheiro.Formatar(_pagamento.RestoCentavos)}")
              + " · F6 tira o vale";
        AcrescimoTexto = _pagamento.AcrescimoCentavos > 0
            ? $"Acréscimo do crédito em {_pagamento.Parcelas}x ({TaxasCartao.Percentual(_pagamento.Parcelas):0}%): {Dinheiro.Formatar(_pagamento.AcrescimoCentavos)}  ·  {_pagamento.Parcelas}x de {Dinheiro.Formatar((_pagamento.TotalCentavos + _pagamento.Parcelas - 1) / _pagamento.Parcelas)}"
            : "";
        AtualizarTroco();
    }

    private void AtualizarTroco()
    {
        TrocoEmFalta = false;
        if (_pagamento is null || _pagamento.Forma != FormaPagamento.Dinheiro)
        {
            TrocoTexto = "";
            return;
        }

        if (_pagamento.ValorRecebidoCentavos is not long recebido)
        {
            TrocoEmFalta = true;
            TrocoTexto = "Valor recebido inválido";
        }
        else if (recebido < _pagamento.TotalCentavos)
        {
            TrocoEmFalta = true;
            TrocoTexto = $"Faltam {Dinheiro.Formatar(_pagamento.TotalCentavos - recebido)}";
        }
        else
            TrocoTexto = $"Troco: {Dinheiro.Formatar(recebido - _pagamento.TotalCentavos)}";
    }

    private async Task AtualizarClientesAsync()
    {
        if (Etapa != EtapaPdv.Pagamento || !EmAPrazo || _clienteFixo is not null) return;

        _clientesCts?.Cancel();
        var cts = _clientesCts = new CancellationTokenSource();
        try
        {
            await Task.Delay(120, cts.Token);
            var lista = await _clientes.BuscarAsync(ClienteBusca);
            if (cts.IsCancellationRequested) return;

            ClientesResultado.Clear();
            foreach (var c in lista.Take(6)) ClientesResultado.Add(c);
            ClienteDestacado = ClientesResultado.FirstOrDefault();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            MostrarErro("Erro ao buscar clientes: " + ex.Message);
        }
    }

    private void MoverCliente(int passo)
    {
        if (ClientesResultado.Count == 0) return;
        var atual = ClienteDestacado is null ? 0 : ClientesResultado.IndexOf(ClienteDestacado);
        ClienteDestacado = ClientesResultado[Math.Clamp(atual + passo, 0, ClientesResultado.Count - 1)];
    }

    /// <summary>
    /// Enter no pagamento. A venda a prazo sem cliente na lista cadastra o nome digitado na hora
    /// (primeiro Enter) e só finaliza no Enter seguinte. O VendaService valida tudo de novo e
    /// faz venda + baixa de estoque numa transação única.
    /// </summary>
    private async Task FinalizarVendaAsync()
    {
        if (_pagamento is null) return;
        var dividido = Etapa == EtapaPdv.PagamentoDividido && _dividido is not null;

        if (!dividido && EmAPrazo && ClienteDestacado is null && ClienteBusca.Trim().Length > 0)
        {
            var novo = await _clientes.CadastrarAsync(new DadosCliente(ClienteBusca));
            ClientesResultado.Clear();
            ClientesResultado.Add(novo);
            ClienteDestacado = novo;
            MostrarSucesso($"Cliente \"{novo.Nome}\" cadastrado. Tecle Enter para finalizar.");
            return;
        }

        var erro = dividido ? _dividido!.Validar() : _pagamento.Validar();
        if (erro is not null)
        {
            MostrarErro(erro);
            return;
        }

        // Caixa fechado: a venda ficaria fora de qualquer turno e não entraria no fechamento nem no relatório
        // de caixa. Quando a tela tem o serviço de caixa (programa de verdade), exige um turno aberto.
        // Nos testes de ViewModel sem caixa (_caixa nulo), a venda continua livre, como antes.
        if (_caixa is not null)
        {
            var aberto = await _caixa.ObterAbertoAsync();
            if (aberto is null)
            {
                await AtualizarCaixaAsync();
                MostrarErro("Abra o caixa antes de finalizar a venda. Sem um turno aberto, a venda fica fora do fechamento.");
                return;
            }
            if (aberto.DataAbertura.Date < DateTime.Today)
            {
                MostrarErro($"O caixa aberto em {aberto.DataAbertura:dd/MM} é de um dia anterior. Feche-o (conferência) e abra o de hoje antes de vender.");
                return;
            }
        }

        // Pix automático: a venda só é gravada depois que o gateway confirma o pagamento (QR gerado não é venda paga).
        var chavePix = "pdv-" + _chaveVenda.ToString("N");
        // No pagamento dividido o Pix automático cobra só o valor da parte Pix (as outras partes são pagas no balcão).
        var partePix = dividido ? _dividido!.Partes.FirstOrDefault(p => p.Forma == FormaPagamento.Pix) : null;
        var pixAutomatico = (dividido ? partePix is not null : _pagamento.Forma == FormaPagamento.Pix)
                            && Pix is not null && CobrarPix is not null && PixAutomaticoAtivo();
        if (pixAutomatico)
        {
            bool aprovado;
            try { aprovado = await CobrarPix!(chavePix, dividido ? partePix!.ValorCentavos : _pagamento.TotalCentavos); }
            catch (Exception ex) when (ex is InvalidOperationException or System.Net.Http.HttpRequestException)
            {
                MostrarErro("Não foi possível gerar o Pix: " + ex.Message + " Use Dinheiro/cartão ou tente de novo.");
                return;
            }
            if (!aprovado)
            {
                MostrarErro("Pix não confirmado. A venda não foi finalizada.");
                return;
            }
        }

        var usouValeDaTroca = _valeDaTroca is not null && _pagamento.ValeCodigo == _valeDaTroca.Codigo;
        var pedido = dividido ? _dividido!.ParaPedido(_carrinho, _descontoResolvido) with { ValeTrocaCodigo = _valeDoDividido } : _pagamento.ParaPedido(_carrinho, _descontoResolvido);
        var venda = await _vendas.FinalizarAsync(pedido with { ChaveUnica = _chaveVenda });
        if (dividido) { _dividido = null; _valeDoDividido = null; DivididoValeTexto = ""; PartesLancadas.Clear(); }

        if (pixAutomatico && PixRepo is not null) await PixRepo.VincularVendaAsync(chavePix, venda.Id);

        var pagou = SelecaoPagamento.Nome(venda.FormaPagamento);
        if (venda.FormaPagamento == FormaPagamento.CartaoCredito && venda.Parcelas > 1) pagou += $" em {venda.Parcelas}x";
        if (venda.Dividida)
            pagou = "Dividido: " + string.Join(" + ", venda.Partes().Select(p => $"{SelecaoPagamento.Nome(p.Forma)} {Dinheiro.Formatar(p.ValorCentavos)}"));
        if (venda.ValeTrocaCentavos > 0 && venda.FormaPagamento != FormaPagamento.ValeTroca)
            pagou = $"Vale-troca {Dinheiro.Formatar(venda.ValeTrocaCentavos)} + {pagou} {Dinheiro.Formatar(venda.ValorPagoCentavos)}";
        SucessoTitulo = $"Venda #{venda.Id} finalizada!";
        SucessoTotalCliente = Dinheiro.Formatar(venda.TotalCentavos);
        SucessoTrocoCliente = venda.TrocoCentavos > 0 ? Dinheiro.Formatar(venda.TrocoCentavos) : "";
        SucessoDetalhe = $"{Dinheiro.Formatar(venda.TotalCentavos)}  ·  {pagou}"
                         + (venda.TrocoCentavos > 0 ? $"  ·  Troco {Dinheiro.Formatar(venda.TrocoCentavos)}" : "");
        if (_clienteFixo is not null) SucessoDetalhe += await DetalheDoClienteAposVendaAsync();

        LimparCarrinho();
        _sucessoSel = new SelecaoSucesso();
        _sucessoDesde = DateTime.UtcNow;
        _ultimaVendaId = venda.Id;
        AtualizarOpcoesSucesso();
        Mensagem = "";
        IrPara(EtapaPdv.Sucesso);
        _ = AtualizarMetaAsync(aposVenda: true);

        // O cupom sai DEPOIS da venda gravada: uma falha da impressora nunca desfaz nem bloqueia a venda.
        try
        {
            if (await _cupons.ImprimirAoFinalizarAsync(venda.Id)) MostrarSucesso("Cupom enviado para a impressora.");
        }
        catch (Exception ex)
        {
            MostrarErro($"Venda finalizada, mas o cupom não foi impresso: {ex.Message} Use \"Reimprimir cupom\".");
        }

        if (usouValeDaTroca) await EncerrarValeDaTrocaAsync();
    }
}
