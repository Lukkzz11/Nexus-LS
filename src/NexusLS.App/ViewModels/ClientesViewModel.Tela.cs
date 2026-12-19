using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Uma pílula de filtro da lista de clientes (Todos, Devem, Com crédito...), com a contagem ao lado.</summary>
public sealed record FiltroCliente(string Id, string Nome, int? Quantidade)
{
    public bool TemQuantidade => Quantidade is not null;
}

/// <summary>Um cliente na lista, com o quanto deve e os selos (como a web).</summary>
public sealed record LinhaClienteLista(Cliente Cliente, long DeveCentavos, bool Vencido)
{
    public int Id => Cliente.Id;
    public string Nome => Cliente.Nome;
    public string Iniciais => VendaClienteViewModel.IniciaisDe(Cliente.Nome);
    public string Documento => string.IsNullOrWhiteSpace(Cliente.Documento) ? "sem CPF" : Cliente.DocumentoFormatado;
    public string Telefone => string.IsNullOrWhiteSpace(Cliente.Telefone) ? "—" : Cliente.Telefone!;
    public string Cidade => string.IsNullOrWhiteSpace(Cliente.Cidade) ? "" : Cliente.Cidade!;
    public bool Deve => DeveCentavos > 0;
    public string DeveTexto => Deve ? Dinheiro.Formatar(DeveCentavos) : "—";
    public bool Atacado => Cliente.CompraNoAtacado;
    public bool TemCredito => Cliente.CreditoCentavos > 0;
    public string CreditoTexto => "Crédito " + Dinheiro.Formatar(Cliente.CreditoCentavos);
    public bool Inativo => !Cliente.Ativo;
}

/// <summary>Uma compra do cliente na aba Compras da ficha.</summary>
public sealed record LinhaCompraCliente(Venda Venda)
{
    public string Numero => Venda.Id.ToString();
    public string Data => Venda.DataHora.ToString("dd/MM/yyyy");
    public int Pecas => Venda.Itens.Sum(i => i.Quantidade);
    public string Forma => SelecaoPagamento.Resumo(Venda);
    public string Total => Dinheiro.Formatar(Venda.TotalCentavos);
}

/// <summary>Um título em aberto na janela "Receber de ...".</summary>
public sealed record LinhaTituloAberto(int VendaId, string Vence, bool Vencido, string Falta)
{
    public string Numero => VendaId.ToString();
}

public partial class ClientesViewModel
{
    private const string FiltroTodos = "todos", FiltroDevem = "devem", FiltroCredito = "credito", FiltroAtacado = "atacado",
        FiltroAniversario = "aniv", FiltroInativos = "inativos";

    private Dictionary<int, ContaCliente> _contas = new();
    private bool _trocandoFiltro;

    /// <summary>As linhas da tabela (o mesmo conteúdo de <see cref="Clientes"/>, com os textos prontos).</summary>
    public ObservableCollection<LinhaClienteLista> Linhas { get; } = new();
    public ObservableCollection<FiltroCliente> Filtros { get; } = new();
    public ObservableCollection<LinhaCompraCliente> LinhasCompras { get; } = new();
    public ObservableCollection<LinhaTituloAberto> TitulosAbertos { get; } = new();

    /// <summary>todos, devem, credito, atacado, aniv ou inativos.</summary>
    [ObservableProperty] private string _filtro = FiltroTodos;
    [ObservableProperty] private LinhaClienteLista? _linhaSelecionada;
    [ObservableProperty] private string _resumoAtivos = "";
    [ObservableProperty] private bool _listaVazia;

    partial void OnFiltroChanged(string value)
    {
        _trocandoFiltro = true;
        try
        {
            MostrarInativos = value == FiltroInativos;
            SoAniversariantesDoMes = value == FiltroAniversario;
        }
        finally { _trocandoFiltro = false; }
        _ = BuscarAsync();
    }

    partial void OnLinhaSelecionadaChanged(LinhaClienteLista? value)
    {
        if (_silenciar || value is null) return;
        Selecionado = Clientes.FirstOrDefault(c => c.Id == value.Id);
    }

    [RelayCommand] private void Filtrar(string? id) { if (!string.IsNullOrEmpty(id)) Filtro = id; }

    /// <summary>Monta a lista pelo filtro escolhido (as contagens das pílulas contam todos os clientes, sem a busca).</summary>
    private IReadOnlyList<Cliente> AplicarFiltro(IReadOnlyList<Cliente> lista, string filtro)
    {
        var mes = _hoje().Month;
        return filtro switch
        {
            FiltroDevem => lista.Where(c => c.Ativo && DeveDe(c.Id) > 0).ToList(),
            FiltroCredito => lista.Where(c => c.Ativo && c.CreditoCentavos > 0).ToList(),
            FiltroAtacado => lista.Where(c => c.Ativo && c.CompraNoAtacado).ToList(),
            FiltroAniversario => AvisosAoAbrir.ClientesDoMes(lista.Where(c => c.Ativo).ToList(), mes),
            FiltroInativos => lista.Where(c => !c.Ativo).ToList(),
            _ => lista.Where(c => c.Ativo).ToList()
        };
    }

    private long DeveDe(int clienteId) => _contas.TryGetValue(clienteId, out var conta) ? conta.SaldoDevedorCentavos : 0;

    private bool VencidoDe(int clienteId)
    {
        var agora = _hoje();
        return _contas.TryGetValue(clienteId, out var conta) && conta.Titulos.Any(t => t.VencidoEm(agora));
    }

    private void MontarFiltros(IReadOnlyList<Cliente> todos)
    {
        var lista = new[]
        {
            new FiltroCliente(FiltroTodos, "Todos", null),
            new FiltroCliente(FiltroDevem, "Devem", AplicarFiltro(todos, FiltroDevem).Count),
            new FiltroCliente(FiltroCredito, "Com crédito", AplicarFiltro(todos, FiltroCredito).Count),
            new FiltroCliente(FiltroAtacado, "Atacado", AplicarFiltro(todos, FiltroAtacado).Count),
            new FiltroCliente(FiltroAniversario, "Aniversário no mês", AplicarFiltro(todos, FiltroAniversario).Count),
            new FiltroCliente(FiltroInativos, "Inativos", AplicarFiltro(todos, FiltroInativos).Count)
        };
        Filtros.Clear();
        foreach (var f in lista) Filtros.Add(f);
        var ativos = todos.Count(c => c.Ativo);
        ResumoAtivos = ativos == 1 ? "1 ativo" : $"{ativos} ativos";
    }

    // ----- Ficha do cliente (painel da direita) -----
    /// <summary>dados, compras ou crediario.</summary>
    [ObservableProperty] private string _abaFicha = "dados";
    [ObservableProperty] private string _fichaComprou = "";
    [ObservableProperty] private int _fichaCompras;
    [ObservableProperty] private string _fichaDeve = "";
    /// <summary>perigo (tem parcela vencida), aviso (deve) ou "".</summary>
    [ObservableProperty] private string _fichaDeveNivel = "";
    [ObservableProperty] private string _fichaLimite = "";
    [ObservableProperty] private bool _temDivida;
    [ObservableProperty] private int _crediarioAbertos;
    [ObservableProperty] private string _creditoNaLoja = "";
    [ObservableProperty] private bool _compraNoAtacado;
    /// <summary>A chave "Cliente ativo" da ficha; vale ao salvar.</summary>
    [ObservableProperty] private bool _ativoNaFicha = true;
    private long _creditoAtualCentavos;

    public string IniciaisFicha => VendaClienteViewModel.IniciaisDe(Nome);
    partial void OnNomeChanged(string value) => OnPropertyChanged(nameof(IniciaisFicha));

    /// <summary>O crédito digitado na ficha é diferente do salvo: pede o motivo.</summary>
    public bool CreditoMudou => EstaEditando && LerCredito(out var novo) && novo != _creditoAtualCentavos;
    partial void OnNovoCreditoTextoChanged(string value) => OnPropertyChanged(nameof(CreditoMudou));

    private bool LerCredito(out long centavos)
    {
        centavos = 0;
        return string.IsNullOrWhiteSpace(NovoCreditoTexto) || Dinheiro.TentarConverter(NovoCreditoTexto, out centavos);
    }

    /// <summary>Aba da ficha como número (0 Dados, 1 Compras, 2 Crediário) para o TabControl.</summary>
    public int AbaFichaIndice
    {
        get => AbaFicha switch { "compras" => 1, "crediario" => 2, _ => 0 };
        set => AbaFicha = value switch { 1 => "compras", 2 => "crediario", _ => "dados" };
    }
    partial void OnAbaFichaChanged(string value) => OnPropertyChanged(nameof(AbaFichaIndice));

    [RelayCommand] private void EscolherAbaFicha(string? aba) { if (!string.IsNullOrEmpty(aba)) AbaFicha = aba; }
    [RelayCommand] private void FecharFicha() => Novo();

    // ----- Novo cliente (janela por cima) -----
    [ObservableProperty] private bool _novoClienteAberto;

    /// <summary>Cidade da loja, sugerida no cliente novo (a tela principal preenche, sem a UF).</summary>
    public string CidadePadrao { get; set; } = "";

    [RelayCommand]
    private void AbrirNovoCliente()
    {
        Novo();
        Cidade = CidadePadrao;
        LimiteTexto = "";
        NovoClienteAberto = true;
    }

    [RelayCommand]
    private void FecharNovoCliente()
    {
        NovoClienteAberto = false;
        Novo();
    }

    [RelayCommand]
    private async Task CadastrarAsync()
    {
        await SalvarAsync();
        if (EstaEditando) NovoClienteAberto = false;
    }

    // ----- Receber (janela por cima) -----
    [ObservableProperty] private bool _receberAberto;
    public string TituloReceber => "Receber de " + Nome;

    [RelayCommand]
    private void AbrirReceber()
    {
        if (!EstaEditando || _devidoCentavos <= 0) return;
        PagamentoValorTexto = Dinheiro.FormatarParaEdicao(_devidoCentavos);
        PagamentoForma = FormasDePagamento[0];
        PagamentoObservacao = "";
        Mensagem = "";
        OnPropertyChanged(nameof(TituloReceber));
        ReceberAberto = true;
    }

    [RelayCommand] private void FecharReceber() => ReceberAberto = false;

    [RelayCommand]
    private Task ConfirmarReceberAsync() => ExecutarAsync(async () =>
    {
        if (IdEditando is not int id) return;
        if (!Dinheiro.TentarConverter(PagamentoValorTexto, out var valor) || valor <= 0)
            throw new RegraDeNegocioException("Valor inválido. Digite um valor como 50,00.");

        await _clientes.RegistrarPagamentoAsync(id, valor, PagamentoForma.Forma, PagamentoObservacao);
        PagamentoValorTexto = "";
        PagamentoObservacao = "";
        ReceberAberto = false;
        await BuscarAsync();
        await CarregarHistoricoAsync(id);
        MostrarSucesso("Recebido " + Dinheiro.Formatar(valor));
    });

    /// <summary>Imprime o recibo do valor digitado na impressora de cupom (a tela principal liga).</summary>
    public Func<string, Task>? ImprimirTexto { get; set; }
    public bool PodeImprimirRecibo => ImprimirTexto is not null;

    [RelayCommand]
    private Task ImprimirReciboAsync() => ExecutarAsync(async () =>
    {
        if (ImprimirTexto is null) return;
        if (!Dinheiro.TentarConverter(PagamentoValorTexto, out var valor) || valor <= 0)
            throw new RegraDeNegocioException("Valor inválido. Digite um valor como 50,00.");
        await ImprimirTexto(MontarRecibo(valor));
        MostrarSucesso("Recibo enviado para a impressora.");
    });

    /// <summary>O recibo do pagamento, no papel do cupom.</summary>
    public string MontarRecibo(long valorCentavos)
    {
        var loja = string.IsNullOrWhiteSpace(NomeLoja) ? "Nexus LS" : NomeLoja;
        var linha = new string('-', 32);
        return string.Join(Environment.NewLine,
            loja, linha, "RECIBO", $"Recebemos de {Nome}", $"Valor {Dinheiro.Formatar(valorCentavos)}",
            $"{_hoje():dd/MM/yyyy} · {PagamentoForma.Texto}", linha, "", "", "Assinatura");
    }

    // ----- Vender e WhatsApp -----
    /// <summary>Leva o cliente para o PDV no modo cliente (a Gestão liga quando o balcão está aberto).</summary>
    public Action<Cliente>? VenderPara { get; set; }
    public bool PodeVender => VenderPara is not null;

    [RelayCommand]
    private void Vender()
    {
        if (Selecionado is { } c && VenderPara is not null) VenderPara(c);
    }

    /// <summary>Abre a conversa do cliente no WhatsApp (sem mensagem pronta).</summary>
    [RelayCommand]
    private Task WhatsAppAsync() => ExecutarAsync(() =>
    {
        var link = MensagensCliente.LinkWhatsApp(Telefone, "")
            ?? throw new RegraDeNegocioException("Este cliente não tem um telefone válido. Cadastre o número com DDD (ex.: 11 91234-5678).");
        AbrirLink(link);
        return Task.CompletedTask;
    });

    // ----- PDF da ficha: Google Drive e WhatsApp (um cliente por vez) -----
    /// <summary>Texto do problema que impede o envio ao Drive (desligado, sem conta Google), ou nulo se está tudo certo. A tela liga.</summary>
    public Func<string?> ProblemaDoDrive { get; set; } = () => null;

    /// <summary>Abre o WhatsApp do Nexus com telefone, mensagem e o PDF já anexado. A tela liga; nada é enviado sozinho.</summary>
    public Action<string, string, string> AbrirWhatsAppComPdf { get; set; } = (_, _, _) => { };

    private async Task<(Cliente Cliente, byte[] Pdf, string Nome)> GerarFichaAsync()
    {
        if (IdEditando is not int id) throw new RegraDeNegocioException("Abra um cliente primeiro.");
        var cliente = (await _clientes.BuscarAsync("", incluirInativos: true)).FirstOrDefault(x => x.Id == id)
            ?? throw new RegraDeNegocioException("Cliente não encontrado.");
        var loja = ObterLoja is null ? new NexusLS.Core.Models.ConfiguracaoLoja() : await ObterLoja();
        var pdf = NexusLS.Core.Pdf.PdfsDoNexus.Padrao is { } pdfs ? await pdfs.FichaDoClienteAsync(cliente.Id, loja)
            : NexusLS.Core.Pdf.DocumentosPdf.FichaDoCliente(cliente, await _clientes.HistoricoAsync(cliente.Id), await _clientes.ContaAsync(cliente.Id), loja, _hoje());
        return (cliente, pdf, NexusLS.Core.Pdf.DocumentosPdf.NomeDoArquivoDoCliente("ficha", cliente));
    }

    /// <summary>Gera a ficha em PDF e manda para a pasta Nexus › Clientes › nome no Google Drive.</summary>
    [RelayCommand]
    private Task SalvarPdfNoDriveAsync() => ExecutarAsync(async () =>
    {
        if (ProblemaDoDrive() is { } problema) throw new RegraDeNegocioException(problema);
        var (cliente, pdf, nome) = await GerarFichaAsync();
        NexusLS.Core.Pdf.DocumentosPdf.Registrar(nome, pdf, "Clientes", cliente.Nome);
        MostrarSucesso($"PDF de {cliente.Nome} indo para o Drive (Nexus › Clientes › {cliente.Nome}). Sem internet, ele espera e sobe depois.");
    });

    /// <summary>Gera a ficha em PDF e abre o WhatsApp com ela anexada, para o operador conferir e enviar.</summary>
    [RelayCommand]
    private Task EnviarPdfNoWhatsAppAsync() => ExecutarAsync(async () =>
    {
        var telefone = NexusLS.Core.Comunicacao.RegrasWhatsApp.NormalizarTelefone(Telefone)
            ?? throw new RegraDeNegocioException("Este cliente não tem um telefone válido. Cadastre o número com DDD (ex.: 11 91234-5678).");
        var (cliente, pdf, nome) = await GerarFichaAsync();
        var pasta = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "NexusLS-whatsapp");
        System.IO.Directory.CreateDirectory(pasta);
        var caminho = System.IO.Path.Combine(pasta, nome);
        await System.IO.File.WriteAllBytesAsync(caminho, pdf);
        var loja = string.IsNullOrWhiteSpace(NomeLoja) ? "nossa loja" : NomeLoja;
        AbrirWhatsAppComPdf(telefone, NexusLS.Core.Comunicacao.RegrasWhatsApp.MensagemDocumento(nome, loja), caminho);
        MostrarSucesso($"WhatsApp aberto para {cliente.Nome} com o PDF anexado. Confira e envie.");
    });
}
