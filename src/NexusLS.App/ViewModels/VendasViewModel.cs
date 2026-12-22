using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.App.Seguranca;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>As respostas do cancelamento: o motivo e se os itens voltam ao estoque.</summary>
public record DadosCancelamento(string Motivo, bool DevolverEstoque);

/// <summary>Uma forma de pagamento no relatório do dia, com os textos prontos.</summary>
public record LinhaFormaDoDia(string Forma, string Total, int Vendas);

/// <summary>Uma barra do gráfico do dia: a hora, quanto vendeu nela e a altura (0 a 1) em relação à melhor hora.</summary>
public record BarraDaHora(string Hora, string Total, int Vendas, double Altura, bool Melhor);

/// <summary>Uma escolha de cliente para a venda (<c>Id</c> nulo = consumidor final).</summary>
public record OpcaoClienteVenda(int? Id, string Texto);

public partial class VendasViewModel : ViewModelBase
{
    private readonly VendaService _vendas;
    private readonly CupomService _cupons;
    private readonly CaixaService? _caixa;
    private readonly ClienteService? _clientes;
    private readonly ConfiguracaoService? _configuracao;
    private readonly PedidoService? _pedidos;
    private int _versao;

    /// <summary>Quem pode ser escolhido como cliente da venda (o primeiro é "Consumidor final", sem cliente).</summary>
    public ObservableCollection<OpcaoClienteVenda> ClientesParaTroca { get; } = new();

    [ObservableProperty] private OpcaoClienteVenda? _clienteEscolhido;

    /// <summary>A troca de cliente só existe para venda não cancelada e quando o cadastro de clientes está ligado.</summary>
    public bool PodeAlterarCliente => _clientes is not null && Selecionada is { Cancelada: false };

    /// <summary>Vendas do dia já enviadas para Pedidos: número da venda → número do pedido (para o selo na lista).</summary>
    [ObservableProperty] private IReadOnlyDictionary<int, string> _selos = new Dictionary<int, string>();

    /// <summary>Aviso do detalhe: "Enviada para Pedidos nº PED-...", ou vazio se a venda não foi enviada.</summary>
    public string TextoPedido => Selecionada is { } v && Selos.TryGetValue(v.Id, out var n) ? $"Enviada para Pedidos nº {n}" : "";
    public bool TemSeloPedido => TextoPedido.Length > 0;
    public bool PodeEnviarParaPedidos => _pedidos is not null && Selecionada is { Cancelada: false } && !TemSeloPedido;

    partial void OnSelosChanged(IReadOnlyDictionary<int, string> value) => AtualizarPedido();

    private void AtualizarPedido()
    {
        OnPropertyChanged(nameof(TextoPedido));
        OnPropertyChanged(nameof(TemSeloPedido));
        OnPropertyChanged(nameof(PodeEnviarParaPedidos));
        EnviarParaPedidosCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Manda a venda selecionada para o quadro de Pedidos (etapa Novo). Continua valendo no caixa e no faturamento.</summary>
    [RelayCommand(CanExecute = nameof(PodeEnviarParaPedidos))]
    private Task EnviarParaPedidosAsync() => ExecutarAsync(async () =>
    {
        if (_pedidos is null || Selecionada is not { Cancelada: false } venda) return;
        var pedido = await _pedidos.EnviarVendaAsync(venda.Id);
        await CarregarAsync();
        MostrarSucesso($"Venda #{venda.Id} enviada para Pedidos nº {pedido.Numero}.");
    });

    partial void OnSelecionadaChanged(Venda? value)
    {
        AtualizarPedido();
        OnPropertyChanged(nameof(PodeAlterarCliente));
        ClienteEscolhido = value is null ? null
            : ClientesParaTroca.FirstOrDefault(o => o.Id == value.ClienteId) ?? ClientesParaTroca.FirstOrDefault();
    }

    private async Task CarregarClientesAsync(Venda? selecionada)
    {
        if (_clientes is null) return;
        var lista = await _clientes.BuscarAsync(null);
        ClientesParaTroca.Clear();
        ClientesParaTroca.Add(new OpcaoClienteVenda(null, "Consumidor final (sem cliente)"));
        foreach (var c in lista.OrderBy(c => c.Nome, StringComparer.CurrentCultureIgnoreCase))
            ClientesParaTroca.Add(new OpcaoClienteVenda(c.Id, c.Nome));
        if (selecionada?.Cliente is { } atual && ClientesParaTroca.All(o => o.Id != atual.Id))
            ClientesParaTroca.Add(new OpcaoClienteVenda(atual.Id, atual.Nome));
    }

    [RelayCommand]
    private Task AlterarClienteAsync() => ExecutarAsync(async () =>
    {
        if (Selecionada is not { Cancelada: false } venda || ClienteEscolhido is not { } escolha) return;
        if (venda.ClienteId == escolha.Id) { MostrarSucesso("A venda já está com esse cliente."); return; }
        await _vendas.AlterarClienteAsync(venda.Id, escolha.Id);
        await CarregarAsync();
        MostrarSucesso($"Venda #{venda.Id}: cliente alterado para {escolha.Texto}.");
    });

    /// <summary>
    /// O Caixa reúne o dia (vendas, formas de pagamento) e o fechamento. O <paramref name="fechamento"/> é opcional
    /// para que os testes e as capturas continuem montando só a lista de vendas.
    /// </summary>
    public VendasViewModel(VendaService vendas, CupomService cupons, CaixaService? caixa = null, FechamentoViewModel? fechamento = null,
        ClienteService? clientes = null, ConfiguracaoService? configuracao = null, PedidoService? pedidos = null)
    {
        _pedidos = pedidos;
        _vendas = vendas;
        _cupons = cupons;
        _caixa = caixa;
        _clientes = clientes;
        _configuracao = configuracao;
        Fechamento = fechamento;
        _data = DateTime.Today; // campo direto: não dispara o carregamento duas vezes
        _ = CarregarTelaAsync(CarregarAsync);
    }

    /// <summary>A tela define como perguntar "tem certeza?" (ver PdvViewModel).</summary>
    public Func<string, bool> Confirmar { get; set; } = _ => true;

    /// <summary>
    /// A tela define como pedir o motivo do cancelamento (e se o estoque volta). Recebe a pergunta e devolve
    /// as respostas, ou nulo se a pessoa desistiu. O padrão (usado nos testes) responde com um motivo fixo.
    /// </summary>
    public Func<string, DadosCancelamento?> PedirCancelamento { get; set; } = _ => new DadosCancelamento("Cancelamento pelo operador", true);

    /// <summary>
    /// A tela define como o operador escolhe onde salvar o arquivo (caixa "Salvar como"). Recebe o nome sugerido
    /// e devolve o caminho escolhido, ou nulo se a pessoa cancelou.
    /// </summary>
    public Func<string, string?> EscolherArquivoParaSalvar { get; set; } = _ => null;

    public ObservableCollection<Venda> Vendas { get; } = new();

    /// <summary>Abrir, movimentar, conferir e fechar o caixa (dentro da mesma tela). Nulo = só a lista de vendas.</summary>
    public FechamentoViewModel? Fechamento { get; }
    public bool TemFechamento => Fechamento is not null;

    /// <summary>Quanto entrou em cada forma de pagamento no dia mostrado (cartões do relatório do dia).</summary>
    public ObservableCollection<LinhaFormaDoDia> FormasDoDia { get; } = new();

    /// <summary>Gráfico de vendas por hora do dia mostrado (começa de novo a cada dia).</summary>
    public ObservableCollection<BarraDaHora> BarrasDoDia { get; } = new();
    [ObservableProperty] private bool _graficoVisivel;
    [ObservableProperty] private bool _temBarras;
    [ObservableProperty] private string _graficoResumo = "";

    [RelayCommand]
    private void AlternarGrafico() => GraficoVisivel = !GraficoVisivel;

    private void MontarGrafico(IReadOnlyCollection<Venda> lista)
    {
        BarrasDoDia.Clear();
        var validas = lista.Where(v => !v.Cancelada).ToList();
        TemBarras = validas.Count > 0;
        if (validas.Count == 0) { GraficoResumo = "Nenhuma venda neste dia."; return; }
        var porHora = validas.GroupBy(v => v.DataHora.Hour).ToDictionary(g => g.Key, g => (Total: g.Sum(v => v.TotalCentavos), Qtd: g.Count()));
        var primeira = Math.Min(8, porHora.Keys.Min());
        var ultima = Math.Max(18, porHora.Keys.Max());
        var maior = porHora.Values.Max(x => x.Total);
        var melhorHora = porHora.OrderByDescending(x => x.Value.Total).First().Key;
        for (var h = primeira; h <= ultima; h++)
        {
            porHora.TryGetValue(h, out var x);
            BarrasDoDia.Add(new BarraDaHora($"{h}h", x.Total == 0 ? "" : SemCentavos(x.Total), x.Qtd,
                maior <= 0 ? 0 : (double)x.Total / maior, h == melhorHora));
        }
        GraficoResumo = $"Melhor hora: {melhorHora}h ({SemCentavos(porHora[melhorHora].Total)}) · {validas.Count} venda(s) no dia";
    }

    [ObservableProperty] private string _totalDiaTexto = "R$ 0,00";
    [ObservableProperty] private string _quantidadeVendasTexto = "0";
    [ObservableProperty] private string _ticketMedioTexto = "R$ 0,00";
    [ObservableProperty] private string _canceladasTexto = "";

    [ObservableProperty] private DateTime? _data;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeCancelar))]
    [NotifyPropertyChangedFor(nameof(TemSelecao))]
    [NotifyPropertyChangedFor(nameof(TextoOperador))]
    [NotifyPropertyChangedFor(nameof(TextoFormaVenda))]
    [NotifyPropertyChangedFor(nameof(TextoTroco))]
    [NotifyPropertyChangedFor(nameof(TextoDesconto))]
    [NotifyPropertyChangedFor(nameof(TextoCliente))]
    [NotifyPropertyChangedFor(nameof(TextoCancelamento))]
    [NotifyCanExecuteChangedFor(nameof(CancelarVendaCommand))]
    private Venda? _selecionada;

    [ObservableProperty] private string _resumo = "";
    [ObservableProperty] private string _resumoFormas = "";

    public bool TemSelecao => Selecionada is not null;

    /// <summary>"· vendedor Lucas · Varejo", depois da data (sem o vendedor se a venda é antiga e não tem operador).</summary>
    public string TextoOperador => Selecionada is not { } v ? ""
        : (v.Operador is { Length: > 0 } o ? $" · vendedor {o}" : "") + (v.TabelaPreco == TabelaPreco.Atacado ? " · Atacado" : " · Varejo");

    /// <summary>"Pix", "Cartão crédito em 3x" (embaixo do total).</summary>
    public string TextoFormaVenda => Selecionada is not { } v ? ""
        : v.Dividida
            ? "Dividido: " + string.Join(" + ", v.Partes().Select(p => $"{SelecaoPagamento.Nome(p.Forma)} {Dinheiro.Formatar(p.ValorCentavos)}"))
            : SelecaoPagamento.Nome(v.FormaPagamento) + (v.Parcelas > 1 ? $" em {v.Parcelas}x" : "");

    /// <summary>"troco R$ 10,00" só quando houve troco.</summary>
    public string TextoTroco => Selecionada is { TrocoCentavos: > 0 } v ? "troco " + Dinheiro.Formatar(v.TrocoCentavos) : "";

    /// <summary>"— " sem desconto; "− R$ 10,00" com desconto.</summary>
    public string TextoDesconto => Selecionada is { DescontoCentavos: > 0 } v ? "− " + Dinheiro.Formatar(v.DescontoCentavos) : "—";

    private static string SemCentavos(long centavos) =>
        "R$ " + Math.Round(centavos / 100m, MidpointRounding.AwayFromZero).ToString("N0", new System.Globalization.CultureInfo("pt-BR"));

    /// <summary>Para quem foi a venda (a prazo ou com cliente). Venda sem cliente mostra "Consumidor final".</summary>
    public string TextoCliente
    {
        get
        {
            if (Selecionada is not { } v) return "";
            if (v.Cliente is { } c)
                return $"Cliente: {c.Nome}" + (string.IsNullOrWhiteSpace(c.Telefone) ? "" : $"  ·  {c.Telefone}")
                    + (string.IsNullOrWhiteSpace(c.Cidade) ? "" : $"  ·  {c.Cidade}{(string.IsNullOrWhiteSpace(c.Estado) ? "" : "/" + c.Estado)}");
            return v.FormaPagamento == FormaPagamento.APrazo ? "Cliente: (não identificado)" : "Cliente: Consumidor final";
        }
    }

    /// <summary>Quem cancelou, quando, por quê e se o estoque voltou. Vazio se a venda não foi cancelada.</summary>
    public string TextoCancelamento => Selecionada is { Cancelada: true } v
        ? $"Cancelada em {v.DataCancelamento:dd/MM/yyyy HH:mm}"
          + (string.IsNullOrWhiteSpace(v.CanceladoPor) ? "" : $" por {v.CanceladoPor}")
          + (string.IsNullOrWhiteSpace(v.MotivoCancelamento) ? "" : $"{Environment.NewLine}Motivo: {v.MotivoCancelamento}")
          + (v.EstoqueDevolvido ? $"{Environment.NewLine}Estoque devolvido." : $"{Environment.NewLine}Estoque NÃO foi devolvido.")
        : "";
    public bool PodeCancelar => Selecionada is { Cancelada: false } && NexusLS.App.Seguranca.Sessao.Pode(NexusLS.Core.Models.Permissao.CancelarVendas);

    partial void OnDataChanged(DateTime? value) => _ = CarregarAsync();

    [RelayCommand]
    private Task CarregarAsync() => ExecutarAsync(async () =>
    {
        var versao = ++_versao;
        var idSelecionado = Selecionada?.Id;

        var lista = await _vendas.ListarDoDiaAsync(Data ?? DateTime.Today);
        if (versao != _versao) return;

        await CarregarClientesAsync(lista.FirstOrDefault(v => v.Id == idSelecionado));
        if (versao != _versao) return;

        Vendas.Clear();
        foreach (var v in lista) Vendas.Add(v);
        Selos = _pedidos is null ? new Dictionary<int, string>() : await _pedidos.NumerosPorVendaAsync(lista.Select(v => v.Id));
        if (versao != _versao) return;

        var validas = lista.Count(v => !v.Cancelada);
        var canceladas = lista.Count - validas;
        Resumo = $"{validas} venda(s) · Total: {Dinheiro.Formatar(VendaService.TotalValido(lista))}"
                 + (canceladas > 0 ? $" · {canceladas} cancelada(s) (não somadas)" : "");

        // Quanto entrou em cada forma de pagamento (útil para fechar o caixa: o dinheiro tem que bater com a gaveta).
        ResumoFormas = string.Join("   ·   ", RelatorioService.ResumoPorForma(lista)
            .Select(r => $"{SelecaoPagamento.Nome(r.Forma)}: {Dinheiro.Formatar(r.TotalCentavos)} ({r.Vendas})"));

        var totalValido = VendaService.TotalValido(lista);
        TotalDiaTexto = Dinheiro.Formatar(totalValido);
        QuantidadeVendasTexto = validas.ToString();
        TicketMedioTexto = Dinheiro.Formatar(validas == 0 ? 0 : totalValido / validas);
        CanceladasTexto = canceladas == 0 ? "nenhuma cancelada" : $"{canceladas} cancelada(s)";
        // Selos por forma, do maior para o menor, em reais sem centavos (como na web).
        FormasDoDia.Clear();
        foreach (var r in RelatorioService.ResumoPorForma(lista).OrderByDescending(r => r.TotalCentavos))
            FormasDoDia.Add(new LinhaFormaDoDia(SelecaoPagamento.Nome(r.Forma), SemCentavos(r.TotalCentavos), r.Vendas));

        MontarGrafico(lista);

        if (idSelecionado is int id) Selecionada = Vendas.FirstOrDefault(v => v.Id == id);
    });

    /// <summary>Salva as vendas do dia mostrado num CSV (uma linha por venda), para abrir no Excel.</summary>
    [RelayCommand]
    private Task ExportarVendasAsync() => ExportarAsync("vendas", ExportadorCsv.Vendas);

    /// <summary>Salva os itens vendidos no dia num CSV (uma linha por item), para abrir no Excel.</summary>
    [RelayCommand]
    private Task ExportarItensAsync() => ExportarAsync("itens", ExportadorCsv.Itens);

    /// <summary>
    /// Baixa o relatório do dia em PDF: totais, formas de pagamento e a lista das vendas (o mesmo que a tela mostra).
    /// </summary>
    [RelayCommand]
    private Task RelatorioDoDiaEmPdfAsync() => ExecutarAsync(async () =>
    {
        if (Vendas.Count == 0)
            throw new RegraDeNegocioException("Não há vendas neste dia para gerar o relatório.");

        var dia = Data ?? DateTime.Today;
        var caminho = EscolherArquivoParaSalvar(RelatorioDiaPdf.NomeDoArquivo(dia));
        if (caminho is null) return; // a pessoa desistiu na caixa "Salvar como"

        var loja = _configuracao is null ? new NexusLS.Core.Models.ConfiguracaoLoja() : await _configuracao.ObterAsync();
        var pdfDia = NexusLS.Core.Pdf.DocumentosPdf.RelatorioDia(Vendas.ToList(), dia, loja);
        await File.WriteAllBytesAsync(caminho, pdfDia);
        NexusLS.Core.Pdf.DocumentosPdf.Registrar(Path.GetFileName(caminho), pdfDia);
        MostrarSucesso($"Relatório salvo: {caminho}");
    });

    /// <summary>Imprime na impressora de comprovantes o dia mostrado, só com o QR Code (os valores aparecem no celular).</summary>
    [RelayCommand]
    private Task ImprimirRelatorioDoDiaAsync() => ExecutarAsync(async () =>
    {
        if (Vendas.Count == 0)
            throw new RegraDeNegocioException("Não há vendas neste dia para gerar o relatório.");

        await _cupons.ImprimirRelatorioDoDiaAsync(Data ?? DateTime.Today);
        MostrarSucesso("Relatório enviado para a impressora. Leia o QR no Nexus do celular.");
    });

    private Task ExportarAsync(string tipo, Func<IEnumerable<Venda>, string> gerar) => ExecutarAsync(() =>
    {
        if (Vendas.Count == 0)
            throw new RegraDeNegocioException("Não há vendas neste dia para exportar.");

        var dia = (Data ?? DateTime.Today).ToString("yyyy-MM-dd");
        var caminho = EscolherArquivoParaSalvar($"{tipo}-{dia}.csv");
        if (caminho is null) return Task.CompletedTask; // a pessoa desistiu na caixa "Salvar como"

        ExportadorCsv.Salvar(caminho, gerar(Vendas.ToList()));
        MostrarSucesso($"Arquivo salvo: {caminho}");
        return Task.CompletedTask;
    });

    /// <summary>Imprime de novo o cupom da venda selecionada (se a venda foi cancelada, o cupom sai marcado como cancelado).</summary>
    [RelayCommand]
    private Task ReimprimirCupomAsync() => ExecutarAsync(async () =>
    {
        if (Selecionada is not { } venda) return;
        await _cupons.ImprimirAsync(venda.Id);
        MostrarSucesso($"Cupom da venda #{venda.Id} enviado para a impressora.");
    });

    /// <summary>Comprovante sem preços, com QR Code para troca, da venda selecionada.</summary>
    [RelayCommand]
    private Task ImprimirPresenteAsync() => ExecutarAsync(async () =>
    {
        if (Selecionada is not { } venda) return;
        await _cupons.ImprimirPresenteAsync(venda.Id);
        MostrarSucesso($"Comprovante para presente da venda #{venda.Id} enviado para a impressora.");
    });

    /// <summary>Guarda o comprovante em PDF na gaveta e abre o WhatsApp já com o telefone do cliente, a mensagem e o PDF para anexar.</summary>
    [RelayCommand]
    private Task EnviarWhatsAppAsync() => ExecutarAsync(async () =>
    {
        if (Selecionada is not { } venda) return;
        var (telefone, mensagem, caminho) = await _cupons.PrepararWhatsAppAsync(venda.Id);
        NexusLS.App.Views.WhatsAppWindow.Abrir(null, telefone, mensagem, caminho);
        MostrarSucesso("Comprovante guardado na gaveta e preparado no WhatsApp.");
    });

    /// <summary>Salva a nota da venda selecionada em PDF.</summary>
    [RelayCommand]
    private Task NotaEmPdfAsync() => ExecutarAsync(async () =>
    {
        if (Selecionada is not { } venda) return;
        var caminho = EscolherArquivoParaSalvar($"nota-{venda.Id}.pdf");
        if (caminho is null) return;
        var pdfNota = await _cupons.GerarPdfAsync(venda.Id);
        await File.WriteAllBytesAsync(caminho, pdfNota);
        NexusLS.Core.Pdf.DocumentosPdf.Registrar(Path.GetFileName(caminho), pdfNota);
        MostrarSucesso($"Nota salva: {caminho}");
    });

    [RelayCommand(CanExecute = nameof(PodeCancelar))]
    private Task CancelarVendaAsync() => ExecutarAsync(async () =>
    {
        if (Selecionada is not { Cancelada: false } venda) return;
        if (!NexusLS.App.Seguranca.Sessao.Pode(NexusLS.Core.Models.Permissao.CancelarVendas))
            throw new RegraDeNegocioException("Seu perfil não pode cancelar vendas. Peça a um gerente ou administrador.");

        var pergunta = $"Cancelar a venda #{venda.Id} de {Dinheiro.Formatar(venda.TotalCentavos)}?";
        if (_caixa is not null && await _caixa.TurnoFechadoDoHorarioAsync(venda.DataHora) is { } fechado)
            pergunta += $"{Environment.NewLine}ATENÇÃO: esta venda é do caixa nº {fechado.Id}, que já foi fechado. "
                        + "O fechamento antigo não muda; depois do cancelamento, refaça a conferência desse caixa.";
        var dados = PedirCancelamento(pergunta);
        if (dados is null) return;

        if (Alcada.Config().PinGerenteParaCancelar && !Alcada.Solicitar($"Cancelar a venda #{venda.Id} de {Dinheiro.Formatar(venda.TotalCentavos)}."))
            throw new RegraDeNegocioException("Cancelamento não autorizado: precisa do PIN de um gerente.");

        await _vendas.CancelarAsync(venda.Id, dados.Motivo, dados.DevolverEstoque);
        await CarregarAsync();
        if (Fechamento is not null) await Fechamento.AtualizarCommand.ExecuteAsync(null);   // o esperado do caixa muda com o cancelamento
        MostrarSucesso($"Venda #{venda.Id} cancelada" + (dados.DevolverEstoque ? " e estoque devolvido." : "; o estoque não foi alterado."));
    });
}
