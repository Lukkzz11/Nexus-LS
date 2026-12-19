using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

public record OpcaoForma(string Texto, FormaPagamento Forma);

/// <summary>Uma venda a prazo na tela, com os textos prontos.</summary>
public record LinhaTitulo(int VendaId, string Data, string Vencimento, string Total, string Pago, string Saldo, string Situacao,
    string Ajuste = "", long TotalCentavos = 0, DateTime? VencimentoData = null, int Parcela = 1)
{
    /// <summary>O resto da linha depois do número da venda; só mostra o ajuste quando existe.</summary>
    public string Detalhe => $" {Total} · {Situacao}\nvence {Vencimento} · falta {Saldo}" + (string.IsNullOrEmpty(Ajuste) ? "" : $"\n{Ajuste}");   // linhas próprias: "R$" nunca fica longe do valor
}

/// <summary>Cadastro de clientes (CPF/CNPJ, nome, razão social, telefone, e-mail, crédito, limite a prazo, observação) com o histórico de compras, a dívida a prazo, importação e exportação em CSV.</summary>
public partial class ClientesViewModel : ViewModelBase
{
    private readonly ClienteService _clientes;
    private readonly TituloPrazoService? _titulosPrazo;
    private readonly Func<DateTime> _hoje;
    private int _versaoBusca;
    private bool _silenciar; // true enquanto a seleção da lista é refeita pelo programa (não pelo operador)

    public ClientesViewModel(ClienteService clientes, TituloPrazoService? titulosPrazo = null, Func<DateTime>? hoje = null)
    {
        _clientes = clientes;
        _hoje = hoje ?? (() => DateTime.Now);
        _titulosPrazo = titulosPrazo;
        _pagamentoForma = FormasDePagamento[0];
        Novo();
        _ = CarregarTelaAsync(BuscarAsync);
    }

    public ObservableCollection<Cliente> Clientes { get; } = new();
    public ObservableCollection<Venda> Compras { get; } = new();
    public ObservableCollection<LinhaTitulo> Titulos { get; } = new();

    /// <summary>Histórico dos ajustes de título do cliente (de → para, motivo, quem, quando), do mais recente para o mais antigo.</summary>
    public ObservableCollection<string> Ajustes { get; } = new();
    public bool PodeEditarTitulo => _titulosPrazo is not null;

    // ----- Ajuste de título a prazo (a venda não muda; só o valor devido e o vencimento) -----
    [ObservableProperty] private LinhaTitulo? _tituloSelecionado;
    [ObservableProperty] private string _ajusteValorTexto = "";
    [ObservableProperty] private DateTime? _ajusteVencimento;
    [ObservableProperty] private string _ajusteMotivo = "";

    partial void OnTituloSelecionadoChanged(LinhaTitulo? value)
    {
        AjusteValorTexto = value is null ? "" : Dinheiro.FormatarParaEdicao(value.TotalCentavos);
        AjusteVencimento = value?.VencimentoData;
        AjusteMotivo = "";
    }

    public IReadOnlyList<OpcaoForma> FormasDePagamento { get; } = new[]
    {
        new OpcaoForma("Dinheiro", FormaPagamento.Dinheiro),
        new OpcaoForma("Pix", FormaPagamento.Pix),
        new OpcaoForma("Cartão de débito", FormaPagamento.CartaoDebito),
        new OpcaoForma("Cartão de crédito", FormaPagamento.CartaoCredito),
        new OpcaoForma("Cheque", FormaPagamento.Cheque)
    };

    // ----- Lista -----
    [ObservableProperty] private string _busca = "";
    [ObservableProperty] private bool _mostrarInativos;

    /// <summary>Filtro da lista: só quem faz aniversário no mês atual (clientes sem data não aparecem).</summary>
    [ObservableProperty] private bool _soAniversariantesDoMes;
    [ObservableProperty] private Cliente? _selecionado;

    // ----- Cadastro -----
    [ObservableProperty] private string _nome = "";
    [ObservableProperty] private string _razaoSocial = "";
    [ObservableProperty] private string _email = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DocumentoDica))]
    [NotifyPropertyChangedFor(nameof(DocumentoComErro))]
    private string _documento = "";
    [ObservableProperty] private string _telefone = "";
    [ObservableProperty] private string _observacao = "";
    [ObservableProperty] private string _limiteTexto = "";
    [ObservableProperty] private string _cidade = "";
    [ObservableProperty] private string _estado = "";
    [ObservableProperty] private string _endereco = "";
    [ObservableProperty] private string _numero = "";
    [ObservableProperty] private string _bairro = "";
    [ObservableProperty] private string _complemento = "";
    [ObservableProperty] private string _cep = "";
    [ObservableProperty] private string _inscricaoEstadual = "";
    [ObservableProperty] private DateTime? _dataNascimento;

    // ----- Crédito do cliente (saldo a favor) -----
    [ObservableProperty] private string _creditoAtualTexto = "R$ 0,00";
    [ObservableProperty] private string _novoCreditoTexto = "";
    [ObservableProperty] private string _creditoMotivo = "";

    /// <summary>Ajustes do crédito do cliente aberto (de → para, motivo, quem, quando), do mais recente para o mais antigo.</summary>
    public ObservableCollection<string> HistoricoCredito { get; } = new();

    // ----- Recebimento de dívida -----
    [ObservableProperty] private string _pagamentoValorTexto = "";
    [ObservableProperty] private OpcaoForma _pagamentoForma = null!;
    [ObservableProperty] private string _pagamentoObservacao = "";
    [ObservableProperty] private string _resumoDivida = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstaEditando))]
    [NotifyPropertyChangedFor(nameof(TituloFormulario))]
    private int? _idEditando; // null = cadastrando um cliente novo

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoBotaoAtivo))]
    private bool _clienteAtivo = true;

    // ----- Histórico do cliente aberto -----
    [ObservableProperty] private string _resumoCompras = "";
    [ObservableProperty] private string _resumoAPrazo = "";

    [ObservableProperty] private string _resumoLista = "";

    /// <summary>Diz, enquanto o operador digita, se o número é CPF ou CNPJ e se está certo.</summary>
    public string DocumentoDica
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Documento)) return "Obrigatório: CPF (11 números) ou CNPJ (14 números), com ou sem pontos.";
            var r = ValidadorDocumento.Validar(Documento);
            return r.Valido ? (r.Tipo == TipoDocumento.Cpf ? "CPF válido." : "CNPJ válido.") : (r.Digitos.Length is 11 or 14 ? r.Erro! : "Digitando…");
        }
    }

    public bool DocumentoComErro
    {
        get
        {
            var r = ValidadorDocumento.Validar(Documento);
            return !r.Valido && r.Digitos.Length is 11 or 14;
        }
    }

    public bool EstaEditando => IdEditando is not null;
    public string TituloFormulario => EstaEditando ? "Editar cliente" : "Novo cliente";
    public string TextoBotaoAtivo => ClienteAtivo ? "Desativar" : "Reativar";

    partial void OnBuscaChanged(string value) => _ = BuscarAsync();
    partial void OnMostrarInativosChanged(bool value)
    {
        if (_trocandoFiltro) return;
        if (value) Filtro = FiltroInativos; else if (Filtro == FiltroInativos) Filtro = FiltroTodos;
    }

    partial void OnSoAniversariantesDoMesChanged(bool value)
    {
        if (_trocandoFiltro) return;
        if (value) Filtro = FiltroAniversario; else if (Filtro == FiltroAniversario) Filtro = FiltroTodos;
    }

    /// <summary>O operador escolheu um cliente na lista: abre o cadastro e o histórico dele.</summary>
    partial void OnSelecionadoChanged(Cliente? value)
    {
        if (_silenciar || value is null) return; // a lista foi recarregada: não apaga o que está sendo editado
        _ = ExecutarAsync(() => AbrirAsync(value));
    }

    [RelayCommand]
    private Task BuscarAsync() => ExecutarAsync(async () =>
    {
        var versao = ++_versaoBusca; // se o operador digita rápido, só a busca mais recente atualiza a lista
        var achados = await _clientes.BuscarAsync(Busca, incluirInativos: true);
        var todos = string.IsNullOrWhiteSpace(Busca) ? achados : await _clientes.BuscarAsync("", incluirInativos: true);
        var contas = await _clientes.ContasAsync();
        if (versao != _versaoBusca) return;

        _contas = contas;
        var lista = AplicarFiltro(achados, Filtro);
        MontarFiltros(todos);

        _silenciar = true;
        try
        {
            Clientes.Clear();
            Linhas.Clear();
            foreach (var c in lista)
            {
                Clientes.Add(c);
                Linhas.Add(new LinhaClienteLista(c, DeveDe(c.Id), VencidoDe(c.Id)));
            }
        }
        finally { _silenciar = false; }
        ListaVazia = lista.Count == 0;
        ResumoLista = (lista.Count == 1 ? "1 cliente" : $"{lista.Count} clientes") + (SoAniversariantesDoMes ? " fazendo aniversário neste mês" : "");
        if (IdEditando is int id) Reselecionar(id);
    });

    private void Reselecionar(int id)
    {
        _silenciar = true;
        try
        {
            Selecionado = Clientes.FirstOrDefault(c => c.Id == id);
            LinhaSelecionada = Linhas.FirstOrDefault(l => l.Id == id);
        }
        finally { _silenciar = false; }
    }

    [RelayCommand]
    private void Novo()
    {
        _silenciar = true;
        try { Selecionado = null; LinhaSelecionada = null; }
        finally { _silenciar = false; }

        IdEditando = null;
        Nome = "";
        Documento = "";
        RazaoSocial = "";
        Email = "";
        Telefone = "";
        Observacao = "";
        var limitePadrao = NexusLS.App.Seguranca.Alcada.Config().LimiteCreditoPadraoCentavos;
        LimiteTexto = limitePadrao > 0 ? Dinheiro.FormatarParaEdicao(limitePadrao) : "";   // cliente novo já vem com o limite padrão da loja
        Cidade = Estado = Endereco = Numero = Bairro = Complemento = Cep = InscricaoEstadual = "";
        DataNascimento = null;
        CreditoAtualTexto = Dinheiro.Formatar(0);
        NovoCreditoTexto = "";
        CreditoMotivo = "";
        HistoricoCredito.Clear();
        ClienteAtivo = true;
        AtivoNaFicha = true;
        CompraNoAtacado = false;
        _creditoAtualCentavos = 0;
        AbaFicha = "dados";
        FichaComprou = FichaDeve = FichaDeveNivel = FichaLimite = CreditoNaLoja = "";
        FichaCompras = CrediarioAbertos = 0;
        TemDivida = false;
        LimparFichaGrande();
        LinhasCompras.Clear();
        TitulosAbertos.Clear();
        ReceberAberto = false;
        ResumoDivida = "";
        PodeCobrar = false;
        Titulos.Clear();
        PagamentoValorTexto = "";
        PagamentoObservacao = "";
        ResumoCompras = "";
        ResumoAPrazo = "";
        Compras.Clear();
        Mensagem = "";
    }

    [RelayCommand]
    private Task SalvarAsync() => ExecutarAsync(async () =>
    {
        long limite = 0;
        if (!string.IsNullOrWhiteSpace(LimiteTexto) && !Dinheiro.TentarConverter(LimiteTexto, out limite))
            throw new RegraDeNegocioException("Limite de crédito inválido. Digite um valor como 500,00 (vazio = sem limite).");
        var dados = new DadosCliente(Nome, Documento, Telefone, Observacao, limite, RazaoSocial, Email, _clientes.ExigirDocumentoNaTela,
            Cidade, Estado, Endereco, Numero, Bairro, Complemento, Cep, InscricaoEstadual, DataNascimento, CompraNoAtacado);

        if (IdEditando is int id)
        {
            // Crédito na loja mudou na ficha: precisa do motivo (vai para o histórico), e é checado antes de gravar o resto.
            if (!LerCredito(out var credito))
                throw new RegraDeNegocioException("Crédito na loja inválido. Digite um valor como 50,00 (vazio = zero).");
            var mudouCredito = credito != _creditoAtualCentavos;
            if (mudouCredito && (CreditoMotivo ?? "").Trim().Length < 3)
                throw new RegraDeNegocioException("O crédito na loja mudou: escreva o motivo do ajuste (mínimo 3 letras).");

            await _clientes.EditarAsync(id, dados);
            if (mudouCredito)
            {
                await _clientes.AjustarCreditoAsync(id, credito, CreditoMotivo!);
                CreditoMotivo = "";
            }
            if (AtivoNaFicha != ClienteAtivo)
            {
                if (AtivoNaFicha) await _clientes.ReativarAsync(id); else await _clientes.DesativarAsync(id);
            }
            await BuscarAsync();
            var salvo = Clientes.FirstOrDefault(c => c.Id == id);
            if (salvo is not null) await AbrirAsync(salvo);
            else await CarregarHistoricoAsync(id);
            MostrarSucesso("Cliente atualizado.");
        }
        else
        {
            var novo = await _clientes.CadastrarAsync(dados);
            await BuscarAsync();
            await AbrirAsync(novo);
            MostrarSucesso("Cliente cadastrado.");
        }
    });

    [RelayCommand]
    private Task AlternarAtivoAsync() => ExecutarAsync(async () =>
    {
        if (IdEditando is not int id) return;

        var estavaAtivo = ClienteAtivo;
        if (estavaAtivo) await _clientes.DesativarAsync(id);
        else await _clientes.ReativarAsync(id);

        Novo();
        await BuscarAsync();
        MostrarSucesso(estavaAtivo ? "Cliente desativado." : "Cliente reativado.");
    });

    // ----- Direitos do titular (LGPD) -----
    /// <summary>Só o administrador entrega ou retira dados pessoais (com o login desligado, todos).</summary>
    public bool PodeTratarDados => NexusLS.App.Seguranca.Sessao.EhAdministrador;

    /// <summary>A tela pergunta antes de anonimizar (não tem volta).</summary>
    public Func<string, bool> Confirmar { get; set; } = _ => false;

    /// <summary>A tela define a caixa "Salvar como" dos PDFs do cliente (nulo = cancelou).</summary>
    public Func<string, string?> EscolherPdfParaSalvar { get; set; } = _ => null;

    /// <summary>A tela entrega os dados da loja (cabeçalho dos PDFs).</summary>
    public Func<Task<NexusLS.Core.Models.ConfiguracaoLoja>>? ObterLoja { get; set; }

    private Task PdfDoClienteAsync(string tipo, Func<Cliente, NexusLS.Core.Models.ConfiguracaoLoja, DateTime, Task<byte[]>> gerar) => ExecutarAsync(async () =>
    {
        if (IdEditando is not int id) return;
        var cliente = (await _clientes.BuscarAsync("", incluirInativos: true)).FirstOrDefault(x => x.Id == id)
            ?? throw new RegraDeNegocioException("Cliente não encontrado.");
        var caminho = EscolherPdfParaSalvar(NexusLS.Core.Pdf.DocumentosPdf.NomeDoArquivoDoCliente(tipo, cliente));
        if (caminho is null) return;
        var loja = ObterLoja is null ? new NexusLS.Core.Models.ConfiguracaoLoja() : await ObterLoja();
        var bytes = await gerar(cliente, loja, _hoje());
        await System.IO.File.WriteAllBytesAsync(caminho, bytes);
        NexusLS.Core.Pdf.DocumentosPdf.Registrar(System.IO.Path.GetFileName(caminho), bytes, "Clientes", cliente.Nome);
        MostrarSucesso($"PDF salvo: {caminho}");
    });

    [RelayCommand]
    private Task FichaPdfAsync() => PdfDoClienteAsync("ficha", async (c, l, h) =>
        NexusLS.Core.Pdf.PdfsDoNexus.Padrao is { } pdfs ? await pdfs.FichaDoClienteAsync(c.Id, l)
            : NexusLS.Core.Pdf.DocumentosPdf.FichaDoCliente(c, await _clientes.HistoricoAsync(c.Id), await _clientes.ContaAsync(c.Id), l, h));

    [RelayCommand]
    private Task ExtratoPdfAsync() => PdfDoClienteAsync("extrato", async (c, l, h) =>
        NexusLS.Core.Pdf.PdfsDoNexus.Padrao is { } pdfs ? await pdfs.ExtratoAsync(c.Id, l)
            : NexusLS.Core.Pdf.DocumentosPdf.ExtratoDaConta(c, await _clientes.ContaAsync(c.Id), await _clientes.PagamentosAsync(c.Id), l, h));

    [RelayCommand]
    private Task LembretePdfAsync() => PdfDoClienteAsync("lembrete", async (c, l, h) =>
        NexusLS.Core.Pdf.PdfsDoNexus.Padrao is { } pdfs ? await pdfs.LembreteAsync(c.Id, l)
            : NexusLS.Core.Pdf.DocumentosPdf.LembreteDePagamento(c, await _clientes.ContaAsync(c.Id), l, h));

    [RelayCommand]
    private Task ExportarDadosDoClienteAsync() => ExecutarAsync(async () =>
    {
        if (IdEditando is not int id || !PodeTratarDados) return;
        var dados = await _clientes.DadosDoTitularAsync(id);
        var caminho = EscolherArquivoParaSalvar($"dados-cliente-{id}-{_hoje():yyyy-MM-dd}.csv");
        if (caminho is null) return;
        ExportadorCsv.Salvar(caminho, ExportadorCsv.DadosDoTitular(dados));
        await _clientes.RegistrarEntregaDeDadosAsync(id);
        MostrarSucesso($"Dados do cliente salvos: {caminho}");
    });

    [RelayCommand]
    private Task AnonimizarClienteAsync() => ExecutarAsync(async () =>
    {
        if (IdEditando is not int id || !PodeTratarDados) return;
        if (!Confirmar($"Retirar os dados pessoais de {Nome}?{Environment.NewLine}{Environment.NewLine}" +
                       "Nome, CPF/CNPJ, telefone, e-mail, endereço, nascimento e observação são apagados, e o cliente fica desativado. " +
                       "As vendas e os pagamentos continuam. Cópias de segurança antigas e o histórico de atividades ainda guardam os dados." +
                       $"{Environment.NewLine}{Environment.NewLine}Não tem volta."))
            return;

        var novo = await _clientes.AnonimizarAsync(id);
        Novo();
        await BuscarAsync();
        MostrarSucesso($"Dados pessoais retirados. O cadastro agora é \"{novo}\".");
    });

    // ----- Cobrança por WhatsApp -----
    private long _devidoCentavos, _vencidoCentavos;
    private DateTime? _vencimentoMaisAntigo;

    /// <summary>Nome da loja para a mensagem de cobrança (a tela principal preenche).</summary>
    public string NomeLoja { get; set; } = "";

    [ObservableProperty] private bool _podeCobrar;

    /// <summary>Abre o link no programa padrão (o WhatsApp). Troque nos testes.</summary>
    public Action<string> AbrirLink { get; set; } = url =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });

    /// <summary>Abre o WhatsApp com a cobrança escrita. Só abre: quem envia é o operador.</summary>
    [RelayCommand]
    private Task CobrarWhatsAppAsync() => ExecutarAsync(() =>
    {
        var mensagem = MensagensCliente.Montar(NexusLS.App.Seguranca.Alcada.Config().MensagemCobranca, Nome,
            string.IsNullOrWhiteSpace(NomeLoja) ? "nossa loja" : NomeLoja, _devidoCentavos, _vencidoCentavos, _vencimentoMaisAntigo);
        var link = MensagensCliente.LinkWhatsApp(Telefone, mensagem)
            ?? throw new RegraDeNegocioException("Este cliente não tem um telefone válido. Cadastre o número com DDD (ex.: 11 91234-5678).");
        AbrirLink(link);
        MostrarSucesso("WhatsApp aberto com a mensagem de cobrança. Confira o texto e envie.");
        return Task.CompletedTask;
    });

    private async Task AbrirAsync(Cliente cliente)
    {
        IdEditando = cliente.Id;
        Nome = cliente.Nome;
        Documento = cliente.DocumentoFormatado;
        RazaoSocial = cliente.RazaoSocial ?? "";
        Email = cliente.Email ?? "";
        Telefone = cliente.Telefone ?? "";
        Observacao = cliente.Observacao ?? "";
        Cidade = cliente.Cidade ?? ""; Estado = cliente.Estado ?? ""; Endereco = cliente.Endereco ?? "";
        Numero = cliente.Numero ?? ""; Bairro = cliente.Bairro ?? ""; Complemento = cliente.Complemento ?? "";
        Cep = cliente.Cep ?? ""; InscricaoEstadual = cliente.InscricaoEstadual ?? "";
        DataNascimento = cliente.DataNascimento;
        LimiteTexto = cliente.LimiteCreditoCentavos > 0 ? Dinheiro.FormatarParaEdicao(cliente.LimiteCreditoCentavos) : "";
        ClienteAtivo = cliente.Ativo;
        AtivoNaFicha = cliente.Ativo;
        CompraNoAtacado = cliente.CompraNoAtacado;
        _creditoAtualCentavos = cliente.CreditoCentavos;
        FichaLimite = cliente.LimiteCreditoCentavos > 0 ? SemCentavos(cliente.LimiteCreditoCentavos) : "—";
        CreditoNaLoja = cliente.CreditoCentavos > 0 ? Dinheiro.Formatar(cliente.CreditoCentavos) : "";
        Mensagem = "";
        CreditoAtualTexto = Dinheiro.Formatar(cliente.CreditoCentavos);
        NovoCreditoTexto = Dinheiro.FormatarParaEdicao(cliente.CreditoCentavos);
        CreditoMotivo = "";
        OnPropertyChanged(nameof(CreditoMudou));

        await CarregarHistoricoAsync(cliente.Id);
        Reselecionar(cliente.Id);
    }

    private async Task CarregarHistoricoAsync(int clienteId)
    {
        var h = await _clientes.HistoricoAsync(clienteId);

        Compras.Clear();
        foreach (var v in h.Vendas) Compras.Add(v);
        LinhasCompras.Clear();
        foreach (var v in h.Vendas.Where(v => !v.Cancelada)) LinhasCompras.Add(new LinhaCompraCliente(v));
        FichaCompras = LinhasCompras.Count;
        FichaComprou = SemCentavos(h.Vendas.Where(v => !v.Cancelada).Sum(v => v.TotalCentavos));

        ResumoCompras = h.Compras == 0
            ? "Ainda não comprou."
            : $"{h.Compras} compra(s) · Total {Dinheiro.Formatar(h.TotalCompradoCentavos)} · Última em {h.UltimaCompra:dd/MM/yyyy}";
        ResumoAPrazo = h.TotalAPrazoCentavos > 0 ? $"Vendido a prazo: {Dinheiro.Formatar(h.TotalAPrazoCentavos)}" : "";

        HistoricoCredito.Clear();
        foreach (var a in await _clientes.HistoricoCreditoAsync(clienteId))
            HistoricoCredito.Add($"{Dinheiro.Formatar(a.SaldoAnteriorCentavos)} → {Dinheiro.Formatar(a.SaldoNovoCentavos)} · {a.Motivo}" +
                                 $"{(string.IsNullOrWhiteSpace(a.Operador) ? "" : " · " + a.Operador)} · {a.Quando:dd/MM/yyyy HH:mm}");

        var conta = await _clientes.ContaAsync(clienteId);
        var agora = _hoje();
        var selecionadoId = TituloSelecionado?.VendaId;
        var selecionadaParcela = TituloSelecionado?.Parcela ?? 1;
        Titulos.Clear();
        foreach (var t in conta.Titulos)
            Titulos.Add(new LinhaTitulo(t.VendaId, $"{t.DataVenda:dd/MM/yyyy}", $"{t.Vencimento:dd/MM/yyyy}",
                Dinheiro.Formatar(t.TotalCentavos), Dinheiro.Formatar(t.PagoCentavos), Dinheiro.Formatar(t.SaldoCentavos),
                t.Quitado ? "Pago" : t.VencidoEm(agora) ? "Vencido" : "Em aberto",
                (t.TotalParcelas > 1 ? $"parcela {t.Parcela} de {t.TotalParcelas}" : "") +
                (t.Ajustado ? (t.TotalParcelas > 1 ? " · " : "") + $"ajustado (era {Dinheiro.Formatar(t.ValorOriginalCentavos)})" : ""), t.TotalCentavos, t.Vencimento, t.Parcela));
        TituloSelecionado = Titulos.FirstOrDefault(t => t.VendaId == selecionadoId && t.Parcela == selecionadaParcela);

        Ajustes.Clear();
        var parceladas = conta.Titulos.Where(t => t.TotalParcelas > 1).Select(t => t.VendaId).ToHashSet();
        if (_titulosPrazo is not null)
            foreach (var a in await _titulosPrazo.HistoricoDoClienteAsync(clienteId))
            {
                var partes = new List<string>();
                if (a.MudouValor) partes.Add($"{Dinheiro.Formatar(a.ValorAnteriorCentavos)} → {Dinheiro.Formatar(a.ValorNovoCentavos)}");
                if (a.MudouVencimento) partes.Add($"vence {a.VencimentoAnterior:dd/MM/yyyy} → {a.VencimentoNovo:dd/MM/yyyy}");
                Ajustes.Add($"Venda #{a.VendaId}{(a.Parcela > 1 || parceladas.Contains(a.VendaId) ? $" (parcela {a.Parcela})" : "")}: {string.Join(" · ", partes)} · {a.Motivo}" +
                            $"{(string.IsNullOrWhiteSpace(a.Operador) ? "" : " · " + a.Operador)} · {a.Quando:dd/MM/yyyy HH:mm}");
            }

        var vencido = conta.Titulos.Where(t => t.VencidoEm(agora)).Sum(t => t.SaldoCentavos);
        _devidoCentavos = conta.SaldoDevedorCentavos;
        _vencidoCentavos = vencido;
        _vencimentoMaisAntigo = conta.Titulos.Where(t => t.VencidoEm(agora)).Select(t => (DateTime?)t.Vencimento).Min();
        PodeCobrar = vencido > 0;
        TemDivida = conta.SaldoDevedorCentavos > 0;
        FichaDeve = Dinheiro.Formatar(conta.SaldoDevedorCentavos);
        FichaDeveNivel = vencido > 0 ? "perigo" : TemDivida ? "aviso" : "";
        CrediarioAbertos = conta.Titulos.Count(t => !t.Quitado);
        TitulosAbertos.Clear();
        foreach (var t in conta.Titulos.Where(t => !t.Quitado).OrderBy(t => t.Vencimento))
            TitulosAbertos.Add(new LinhaTituloAberto(t.VendaId, $"{t.Vencimento:dd/MM/yyyy}", t.VencidoEm(agora), Dinheiro.Formatar(t.SaldoCentavos)));
        ResumoDivida = conta.Titulos.Count == 0
            ? "Sem vendas a prazo."
            : $"Deve {Dinheiro.Formatar(conta.SaldoDevedorCentavos)} · Já pagou {Dinheiro.Formatar(conta.TotalPagoCentavos)}"
              + (vencido > 0 ? $"\nVENCIDO: {Dinheiro.Formatar(vencido)}" + TextoEncargos(conta, agora) : "");
        await MontarFichaGrandeAsync(clienteId, h);
    }

    private static string SemCentavos(long centavos) =>
        "R$ " + Math.Round(centavos / 100m, MidpointRounding.AwayFromZero).ToString("N0", TextoBr.Cultura);

    /// <summary>Quanto de multa e juros caberia cobrar pelo atraso, pelas taxas das Configurações. Vazio se não há taxa.</summary>
    private static string TextoEncargos(ContaCliente conta, DateTime agora)
    {
        var cfg = NexusLS.App.Seguranca.Alcada.Config();
        var e = EncargosAtraso.Calcular(conta.Titulos, agora, cfg.MultaAtrasoPercent, cfg.JurosMesPercent);
        return e.TotalCentavos <= 0
            ? ""
            : $"\nMulta e juros do atraso: {Dinheiro.Formatar(e.TotalCentavos)} (multa {Dinheiro.Formatar(e.MultaCentavos)} + juros {Dinheiro.Formatar(e.JurosCentavos)}) · a cobrar por fora, não entra na dívida";
    }

    /// <summary>Muda o crédito do cliente aberto para o saldo digitado. Exige motivo; vai para o histórico e para a trilha de atividades.</summary>
    [RelayCommand]
    private Task SalvarCreditoAsync() => ExecutarAsync(async () =>
    {
        if (IdEditando is not int id) return;
        long novo = 0;
        if (!string.IsNullOrWhiteSpace(NovoCreditoTexto) && !Dinheiro.TentarConverter(NovoCreditoTexto, out novo))
            throw new RegraDeNegocioException("Saldo de crédito inválido. Digite um valor como 50,00 (vazio = zero).");

        await _clientes.AjustarCreditoAsync(id, novo, CreditoMotivo);
        CreditoMotivo = "";
        await BuscarAsync();
        var cliente = Clientes.FirstOrDefault(c => c.Id == id);
        if (cliente is not null) await AbrirAsync(cliente);
        MostrarSucesso($"Crédito do cliente ajustado para {Dinheiro.Formatar(novo)}.");
    });

    // ----- Exportar e importar (CSV) -----
    /// <summary>A tela define a caixa "Salvar como" do Windows (nulo = cancelou).</summary>
    public Func<string, string?> EscolherArquivoParaSalvar { get; set; } = _ => null;
    /// <summary>A tela define a caixa "Abrir arquivo" do Windows (nulo = cancelou).</summary>
    public Func<string?> EscolherArquivoParaAbrir { get; set; } = () => null;

    /// <summary>Linhas da pré-visualização da importação (uma por linha do arquivo).</summary>
    public ObservableCollection<LinhaImportacaoCliente> LinhasImportacao { get; } = new();
    [ObservableProperty] private bool _importacaoAberta;
    [ObservableProperty] private bool _importacaoPodeConfirmar;
    [ObservableProperty] private string _resumoImportacao = "";
    [ObservableProperty] private string _arquivoImportacao = "";
    private string? _csvImportacao;

    /// <summary>Grava todos os clientes (inclusive os desativados) num CSV do Excel: UTF-8 com BOM, separador ponto e vírgula.</summary>
    [RelayCommand]
    private Task ExportarAsync() => ExecutarAsync(async () =>
    {
        var lista = await _clientes.ListarParaExportacaoAsync();
        if (lista.Count == 0) throw new RegraDeNegocioException("Não há clientes cadastrados para exportar.");

        var caminho = EscolherArquivoParaSalvar($"clientes-{_hoje():yyyy-MM-dd}.csv");
        if (caminho is null) return;

        ExportadorClientes.Salvar(caminho, lista);
        MostrarSucesso($"Clientes exportados: {lista.Count}. Arquivo salvo: {caminho}");
    });

    /// <summary>Lê o CSV escolhido e mostra a pré-visualização. Nada é gravado até o operador confirmar.</summary>
    [RelayCommand]
    private Task ImportarAsync() => ExecutarAsync(async () =>
    {
        var caminho = EscolherArquivoParaAbrir();
        if (caminho is null) return;

        var texto = ImportadorProdutos.Decodificar(await File.ReadAllBytesAsync(caminho));
        await PreverAsync(texto, Path.GetFileName(caminho));
    });

    /// <summary>Pré-visualiza um CSV já lido (usado também pelos testes).</summary>
    public async Task PreverAsync(string csv, string nomeDoArquivo = "")
    {
        var previa = await _clientes.PreverImportacaoAsync(csv);
        if (previa.Erro is not null) { MostrarErro(previa.Erro); return; }

        _csvImportacao = csv;
        ArquivoImportacao = nomeDoArquivo;
        LinhasImportacao.Clear();
        foreach (var l in previa.Linhas) LinhasImportacao.Add(l);
        ResumoImportacao = previa.Resumo;
        ImportacaoPodeConfirmar = previa.PodeImportar;
        ImportacaoAberta = true;
        Mensagem = "";
    }

    [RelayCommand]
    private void CancelarImportacao()
    {
        ImportacaoAberta = false;
        LinhasImportacao.Clear();
        _csvImportacao = null;
        MostrarSucesso("Importação cancelada. Nada foi gravado.");
    }

    /// <summary>Grava o que a pré-visualização mostrou (as linhas com erro ficam de fora).</summary>
    [RelayCommand]
    private Task ConfirmarImportacaoAsync() => ExecutarAsync(async () =>
    {
        if (_csvImportacao is null) return;
        await NexusLS.Core.Backup.CopiaAntesDeImportar.ExecutarAsync();
        var resultado = await _clientes.ImportarAsync(_csvImportacao);
        ImportacaoAberta = false;
        LinhasImportacao.Clear();
        _csvImportacao = null;
        await BuscarAsync();
        MostrarSucesso($"Importação concluída: {resultado.Novos} cliente(s) novo(s), {resultado.Atualizados} atualizado(s)" +
                       (resultado.Erros > 0 ? $", {resultado.Erros} linha(s) com erro ficaram de fora." : "."));
    });

    /// <summary>Muda o valor devido e/ou o vencimento do título escolhido. A dívida é recalculada por FIFO; a venda não é alterada.</summary>
    [RelayCommand]
    private Task SalvarAjusteTituloAsync() => ExecutarAsync(async () =>
    {
        if (_titulosPrazo is null || IdEditando is not int id) return;
        if (TituloSelecionado is not { } t) throw new RegraDeNegocioException("Escolha o título (a venda a prazo) que quer ajustar.");
        if (!Dinheiro.TentarConverter(AjusteValorTexto, out var valor))
            throw new RegraDeNegocioException("Valor inválido. Digite um valor como 80,00.");

        await _titulosPrazo.EditarAsync(t.VendaId, valor, AjusteVencimento, AjusteMotivo, t.Parcela);
        AjusteMotivo = "";
        await CarregarHistoricoAsync(id);
        MostrarSucesso($"Título da venda #{t.VendaId}{(t.Parcela > 1 || Titulos.Count(x => x.VendaId == t.VendaId) > 1 ? $" (parcela {t.Parcela})" : "")} ajustado. A dívida do cliente foi recalculada.");
    });

    /// <summary>Recebe um pagamento da dívida do cliente aberto; ele abate as vendas mais antigas primeiro.</summary>
    [RelayCommand]
    private Task ReceberPagamentoAsync() => ExecutarAsync(async () =>
    {
        if (IdEditando is not int id) return;
        if (!Dinheiro.TentarConverter(PagamentoValorTexto, out var valor))
            throw new RegraDeNegocioException("Valor inválido. Digite um valor como 50,00.");

        await _clientes.RegistrarPagamentoAsync(id, valor, PagamentoForma.Forma, PagamentoObservacao);
        PagamentoValorTexto = "";
        PagamentoObservacao = "";
        await CarregarHistoricoAsync(id);
        MostrarSucesso($"Pagamento de {Dinheiro.Formatar(valor)} registrado.");
    });
}
