using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Um tamanho na grade da Venda atacadista rápida: quanto há em estoque e quantas peças o funcionário quer.</summary>
public partial class LinhaGradeAtacadoViewModel : ObservableObject
{
    private readonly Action _mudou;

    public LinhaGradeAtacadoViewModel(ProdutoTamanho real, int disponivel, int jaNoPedido, bool semControle, Action mudou)
    {
        Real = real;
        Disponivel = disponivel;
        _mudou = mudou;
        Info = semControle ? "sem controle de estoque"
            : disponivel > 0 ? $"{disponivel} em estoque"
            : "esgotado";
    }

    public ProdutoTamanho Real { get; }
    public string Tamanho => Real.EhSemTamanho ? "Sem tamanho" : Real.Tamanho;
    /// <summary>Quanto ainda dá para pôr no pedido (estoque menos o que já está nele).</summary>
    public int Disponivel { get; }
    public string Info { get; }
    public bool Pode => Disponivel > 0;

    [ObservableProperty] private string _quantidadeTexto = "";

    /// <summary>Quantidade digitada; texto vazio ou inválido vale zero.</summary>
    public int Quantidade => int.TryParse(QuantidadeTexto.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var q) ? q : 0;
    public bool Invalida => QuantidadeTexto.Trim().Length > 0 && !int.TryParse(QuantidadeTexto.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out _);
    public bool PassouDoEstoque => Quantidade > Disponivel;
    public bool TemQuantidade => Quantidade > 0;

    partial void OnQuantidadeTextoChanged(string value)
    {
        OnPropertyChanged(nameof(Quantidade));
        OnPropertyChanged(nameof(Invalida));
        OnPropertyChanged(nameof(PassouDoEstoque));
        OnPropertyChanged(nameof(TemQuantidade));
        _mudou();
    }

    [RelayCommand] private void Mais() => QuantidadeTexto = Math.Min(Disponivel, Quantidade + 1).ToString(CultureInfo.InvariantCulture);
    [RelayCommand] private void Menos() => QuantidadeTexto = Quantidade <= 1 ? "" : (Quantidade - 1).ToString(CultureInfo.InvariantCulture);
}

/// <summary>Um produto já lançado no pedido: a grade em uma linha ("P×5, M×10"), as peças e o subtotal.</summary>
public sealed record LinhaPedidoAtacado(int ProdutoId, string Referencia, string Nome, string Grade, int Pecas, string PrecoUnitario, string Subtotal,
    IReadOnlyList<string> Celulas);

/// <summary>Um botão de forma de pagamento (chip) na tela de conferência.</summary>
public partial class OpcaoFormaAtacado : ObservableObject
{
    public OpcaoFormaAtacado(FormaPagamento forma, string nome) { Forma = forma; Nome = nome; }
    public FormaPagamento Forma { get; }
    public string Nome { get; }
    [ObservableProperty] private bool _selecionada;
}

/// <summary>Uma venda atacadista já gravada, para a lista de histórico.</summary>
public sealed record LinhaHistoricoAtacado(int VendaId, string Data, string Cliente, int Pecas, string Total, bool Cancelada);

public sealed record LinhaRankingAtacado(string Nome, string Detalhe, string Valor);

/// <summary>
/// Venda atacadista rápida: monta o pedido por modelo e grade de tamanhos (sem registrar peça por peça) e grava pelo mesmo
/// <see cref="VendaService"/> do PDV. Nada baixa estoque antes de "Finalizar".
/// </summary>
public partial class VendaAtacadoViewModel : ViewModelBase
{
    private readonly AtacadoRapidoService _atacado;
    private readonly VendaService _vendas;
    private readonly ClienteService _clientes;
    private readonly CaixaService? _caixa;
    private readonly CupomService? _cupons;
    private readonly RascunhoService? _rascunho;
    private readonly RelatorioAtacado _relatorio;
    private PedidoAtacado _pedido = new();
    private LeituraAtacado? _leitura;
    private bool _editando;
    private CancellationTokenSource? _buscaClienteCts;
    private bool _ocupado;

    public VendaAtacadoViewModel(AtacadoRapidoService atacado, VendaService vendas, ClienteService clientes, RelatorioAtacado relatorio,
        CaixaService? caixa = null, CupomService? cupons = null, RascunhoService? rascunho = null)
    {
        _rascunho = rascunho;
        _atacado = atacado;
        _vendas = vendas;
        _clientes = clientes;
        _relatorio = relatorio;
        _caixa = caixa;
        _cupons = cupons;
        Periodo = Periodos[1];
        MarcarForma();
        _ = CarregarTelaAsync(CarregarResumoAsync);
    }

    /// <summary>Pergunta sim/não antes de apagar trabalho (a tela troca por uma janela de verdade; nos testes responde sim).</summary>
    public Func<string, bool> Confirmar { get; set; } = _ => true;

    /// <summary>Aviso no topo quando não dá para finalizar (caixa fechado ou de outro dia): melhor saber antes de montar 100 peças.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemAvisoCaixa))] private string _avisoCaixa = "";
    public bool TemAvisoCaixa => AvisoCaixa.Length > 0;

    public async Task VerificarCaixaAsync()
    {
        if (_caixa is null) return;
        try
        {
            var aberto = await _caixa.ObterAbertoAsync();
            AvisoCaixa = aberto is null ? "O caixa está fechado. Você pode montar o pedido, mas para finalizar abra o caixa antes."
                : aberto.DataAbertura.Date < DateTime.Today ? $"O caixa aberto em {aberto.DataAbertura:dd/MM} é de um dia anterior. Feche-o e abra o de hoje antes de finalizar."
                : "";
        }
        catch { AvisoCaixa = ""; }
    }

    /// <summary>A tela pede o cursor de volta na busca (o leitor de código "digita" ali).</summary>
    public event Action? PedirFocoBusca;
    /// <summary>A tela pede o cursor no primeiro tamanho da grade.</summary>
    public event Action? PedirFocoGrade;

    // ---------------- cliente ----------------

    public ObservableCollection<Cliente> ClientesEncontrados { get; } = new();
    [ObservableProperty] private string _buscaCliente = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemCliente), nameof(ClienteTexto))] private Cliente? _cliente;
    [ObservableProperty] private bool _cadastrandoCliente;
    [ObservableProperty] private string _novoClienteNome = "";
    [ObservableProperty] private string _novoClienteTelefone = "";

    public bool TemCliente => Cliente is not null;
    public string ClienteTexto => Cliente is null ? "Sem cliente identificado" : Cliente.Nome + (string.IsNullOrWhiteSpace(Cliente.Telefone) ? "" : "  ·  " + Cliente.Telefone);

    partial void OnBuscaClienteChanged(string value) => _ = BuscarClientesAsync(value);

    private async Task BuscarClientesAsync(string texto)
    {
        _buscaClienteCts?.Cancel();
        var cts = _buscaClienteCts = new CancellationTokenSource();
        try
        {
            await Task.Delay(180, cts.Token);
            var lista = texto.Trim().Length < 2 ? new List<Cliente>() : (await _clientes.BuscarAsync(texto)).Take(6).ToList();
            if (cts.IsCancellationRequested) return;
            ClientesEncontrados.Clear();
            foreach (var c in lista) ClientesEncontrados.Add(c);
        }
        catch (TaskCanceledException) { }
        catch (Exception ex) { MostrarErro("Não foi possível buscar clientes: " + ex.Message); }
    }

    [RelayCommand]
    private void EscolherCliente(Cliente? c)
    {
        if (c is null || _pedido.Finalizado) return;
        Cliente = c;
        EscolhendoCliente = false;
        _pedido.ClienteId = c.Id;
        GuardarRascunho();
        ClientesEncontrados.Clear();
        BuscaCliente = "";
        PedirFocoBusca?.Invoke();
    }

    [RelayCommand]
    private void TirarCliente()
    {
        Cliente = null;
        _pedido.ClienteId = null;
        GuardarRascunho();
    }

    /// <summary>A busca de cliente fica escondida atrás do botão "Escolher cliente" (a tela fica limpa).</summary>
    [ObservableProperty] private bool _escolhendoCliente;
    [RelayCommand] private void AlternarEscolhaDeCliente() => EscolhendoCliente = !EscolhendoCliente;
    [RelayCommand] private void AbrirCadastroRapido() { CadastrandoCliente = true; NovoClienteNome = BuscaCliente; }
    [RelayCommand] private void FecharCadastroRapido() => CadastrandoCliente = false;

    [RelayCommand]
    private Task CadastrarClienteRapido() => ExecutarAsync(async () =>
    {
        var nome = NovoClienteNome.Trim();
        if (nome.Length < 2) throw new RegraDeNegocioException("Digite o nome do cliente.");
        var tel = string.IsNullOrWhiteSpace(NovoClienteTelefone) ? null : NovoClienteTelefone.Trim();
        var novo = await _clientes.CadastrarAsync(new DadosCliente(nome, Telefone: tel, CompraNoAtacado: true));
        CadastrandoCliente = false;
        NovoClienteNome = NovoClienteTelefone = "";
        EscolherCliente(novo);
        MostrarSucesso($"Cliente {novo.Nome} cadastrado.");
    });

    // ---------------- busca do produto / leitor ----------------

    [ObservableProperty, NotifyPropertyChangedFor(nameof(BuscaVazia))] private string _busca = "";
    public bool BuscaVazia => string.IsNullOrEmpty(Busca);

    [RelayCommand]
    private Task Buscar() => ExecutarAsync(async () =>
    {
        if (_ocupado || _pedido.Finalizado) return;
        var texto = Busca.Trim();
        if (texto.Length == 0) return;
        _ocupado = true;
        try
        {
            var leitura = await _atacado.LerAsync(texto);
            if (leitura is null)
            {
                MostrarErro($"Não achei nenhum produto com \"{texto}\". Confira a referência, o código de barras ou o nome.");
                Busca = "";
                PedirFocoBusca?.Invoke();
                return;
            }
            if (leitura.Tamanho is null && GradeAberta && Grade.Sum(g => g.Quantidade) > 0
                && !Confirmar($"A grade de \"{GradeNome}\" tem {Grade.Sum(g => g.Quantidade)} peça(s) digitadas que ainda não foram adicionadas ao pedido.\n\nDescartar e abrir outro modelo?"))
            {
                Busca = "";
                PedirFocoGrade?.Invoke();
                return;
            }
            Busca = "";
            if (leitura.Tamanho is { } tamanho)
            {
                // O código era de uma variação: soma uma peça direto naquele tamanho (sem abrir janela).
                _pedido.AdicionarPeca(leitura.Produto, tamanho);
                AtualizarPedido();
                MostrarSucesso($"+1 {leitura.Produto.Nome} · {tamanho.Tamanho}");
                PedirFocoBusca?.Invoke();
                return;
            }
            AbrirGrade(leitura, null);
        }
        finally { _ocupado = false; }
    });

    // ---------------- grade de tamanhos ----------------

    public ObservableCollection<LinhaGradeAtacadoViewModel> Grade { get; } = new();
    [ObservableProperty, NotifyPropertyChangedFor(nameof(EmGrade))] private bool _gradeAberta;
    [ObservableProperty] private string _gradeNome = "";
    [ObservableProperty] private string _gradeDetalhe = "";
    [ObservableProperty] private string _gradeTotalTexto = "0 peças";
    [ObservableProperty] private string _gradeSubtotalTexto = "";
    [ObservableProperty] private string _gradeBotaoTexto = "Adicionar ao pedido";

    public bool EmGrade => GradeAberta;

    private void AbrirGrade(LeituraAtacado leitura, IReadOnlyDictionary<string, int>? atuais)
    {
        _leitura = leitura;
        Grade.Clear();
        var p = leitura.Produto;
        foreach (var t in leitura.Grade)
        {
            var noPedido = _pedido.Carrinho.QuantidadeDe(p.Id, t.Tamanho);
            var disponivel = p.VenderSemBaixa ? Produto.EstoqueVirtual : Math.Max(0, t.Estoque - (atuais is null ? noPedido : 0));
            var linha = new LinhaGradeAtacadoViewModel(t, disponivel, atuais is null ? noPedido : 0, p.VenderSemBaixa, AtualizarTotaisDaGrade);
            if (atuais is not null && atuais.TryGetValue(t.Tamanho, out var q) && q > 0) linha.QuantidadeTexto = q.ToString(CultureInfo.InvariantCulture);
            Grade.Add(linha);
        }
        var preco = _pedido.Carrinho.PrecoDeTabela(p);
        GradeNome = p.Nome;
        GradeDetalhe = (string.IsNullOrWhiteSpace(p.Referencia) ? "" : "Ref. " + p.Referencia + "  ·  ")
            + "Atacado " + Dinheiro.Formatar(preco)
            + (string.IsNullOrWhiteSpace(p.Cores) ? "" : "  ·  " + p.Cores);
        GradeBotaoTexto = _editando ? "Salvar alteração" : "Adicionar ao pedido";
        GradeAberta = true;
        AtualizarTotaisDaGrade();
        PedirFocoGrade?.Invoke();
    }

    private void AtualizarTotaisDaGrade()
    {
        if (_leitura is null) return;
        var pecas = Grade.Sum(g => g.Quantidade);
        GradeTotalTexto = pecas == 1 ? "1 peça" : $"{pecas} peças";
        GradeSubtotalTexto = pecas == 0 ? "" : Dinheiro.Formatar(pecas * _pedido.Carrinho.PrecoDeTabela(_leitura.Produto));
        ConfirmarGradeCommand.NotifyCanExecuteChanged();
    }

    private bool PodeConfirmarGrade() => GradeAberta && Grade.Sum(g => g.Quantidade) > 0 && !Grade.Any(g => g.Invalida);

    [RelayCommand(CanExecute = nameof(PodeConfirmarGrade))]
    private void ConfirmarGrade()
    {
        if (_leitura is null || _pedido.Finalizado) return;
        var quantidades = Grade.Where(g => g.Quantidade > 0).ToDictionary(g => g.Real.Tamanho, g => g.Quantidade);
        try
        {
            if (_editando)
            {
                // Troca a grade do produto: se a nova não couber no estoque, volta exatamente como estava.
                var antes = ColetarQuantidades(_leitura.Produto.Id);
                _pedido.RemoverProduto(_leitura.Produto.Id);
                try { _pedido.AdicionarGrade(_leitura.Produto, _leitura.Grade, quantidades); }
                catch { _pedido.AdicionarGrade(_leitura.Produto, _leitura.Grade, antes); throw; }
            }
            else
            {
                _pedido.AdicionarGrade(_leitura.Produto, _leitura.Grade, quantidades);
            }
        }
        catch (RegraDeNegocioException ex)
        {
            MostrarErro(ex.Message);
            return;
        }
        var total = quantidades.Values.Sum();
        var nome = _leitura.Produto.Nome;
        FecharGrade();
        AtualizarPedido();
        MostrarSucesso($"{total} peça(s) de {nome} no pedido.");
        PedirFocoBusca?.Invoke();
    }

    private Dictionary<string, int> ColetarQuantidades(int produtoId) =>
        _pedido.Linhas.Where(l => l.ProdutoId == produtoId).GroupBy(l => l.Tamanho).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantidade));

    [RelayCommand]
    private void CancelarGrade()
    {
        FecharGrade();
        PedirFocoBusca?.Invoke();
    }

    private void FecharGrade()
    {
        GradeAberta = false;
        _editando = false;
        _leitura = null;
        Grade.Clear();
    }

    // ---------------- o pedido ----------------

    public ObservableCollection<LinhaPedidoAtacado> Produtos { get; } = new();
    [ObservableProperty] private string _totalPecasTexto = "0 peças";
    [ObservableProperty] private string _subtotalTexto = "R$ 0,00";
    [ObservableProperty] private string _descontoTexto = "";
    [ObservableProperty] private string _totalTexto = "R$ 0,00";
    [ObservableProperty] private string _descontoInfo = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PedidoVazio))] private int _quantidadeDeProdutos;

    public bool PedidoVazio => QuantidadeDeProdutos == 0;

    partial void OnDescontoTextoChanged(string value)
    {
        RecalcularTotais();
        GuardarRascunho();
    }

    /// <summary>O pedido em montagem vai para o disco a cada mudança: se o programa fechar ou o computador desligar, ele volta.</summary>
    private void GuardarRascunho()
    {
        if (_rascunho is null || _restaurando) return;
        try
        {
            if (_pedido.Finalizado) _rascunho.Descartar();
            else _rascunho.Salvar(_pedido.Carrinho, DescontoTexto, _pedido.ClienteId);
        }
        catch (Exception ex) { NexusLS.Core.Diagnostico.RegistroDeLog.Falha("guardar o pedido do atacado", ex); }
    }

    private bool _restaurando;

    /// <summary>Traz de volta o pedido que ficou no meio (confere de novo produto, tamanho e estoque no banco).</summary>
    public async Task RestaurarRascunhoAsync()
    {
        if (_rascunho is null || !_pedido.Vazio) return;
        try
        {
            var r = await _rascunho.RestaurarAsync();
            if (r is null) return;
            _restaurando = true;
            _pedido = new PedidoAtacado(r.Carrinho) { ClienteId = r.ClienteId };
            if (r.ClienteId is int id) Cliente = await _clientes.ObterAtivoAsync(id);
            DescontoTexto = r.DescontoTexto ?? "";
            _restaurando = false;
            AtualizarPedido();
            MostrarSucesso($"Pedido anterior restaurado: {_pedido.TotalPecas} peças." + (r.Avisos.Count > 0 ? " " + string.Join(" ", r.Avisos) : ""));
        }
        catch (Exception ex) { _restaurando = false; NexusLS.Core.Diagnostico.RegistroDeLog.Falha("restaurar o pedido do atacado", ex); }
    }

    private static readonly string[] OrdemTamanhos = { "PP", "P", "M", "G", "GG", "XG", "XGG", "36", "38", "40", "42", "44", "46", "48" };

    /// <summary>Cabeçalho das colunas de tamanho do pedido (uma coluna por tamanho usado em qualquer modelo).</summary>
    public ObservableCollection<string> ColunasTamanho { get; } = new();

    private void AtualizarPedido()
    {
        Produtos.Clear();
        var usados = _pedido.Linhas.Select(l => l.Tamanho).Distinct()
            .OrderBy(t => { var i = Array.IndexOf(OrdemTamanhos, t); return i < 0 ? 99 : i; }).ThenBy(t => t).ToList();
        Trocar(ColunasTamanho, usados.Select(t => t == Tamanhos.SemTamanho ? "—" : t));
        foreach (var g in _pedido.Grupos())
        {
            var linhasDoProduto = _pedido.Linhas.Where(l => l.ProdutoId == g.ProdutoId).ToList();
            var unit = linhasDoProduto.Count == 0 ? 0 : linhasDoProduto[0].PrecoUnitarioCentavos;
            var celulas = usados.Select(t => linhasDoProduto.Where(l => l.Tamanho == t).Sum(l => l.Quantidade))
                .Select(q => q > 0 ? q.ToString(CultureInfo.InvariantCulture) : "·").ToList();
            Produtos.Add(new LinhaPedidoAtacado(g.ProdutoId, g.Referencia ?? "—", g.Nome,
                g.Grade.Length == 0 ? "sem tamanho" : g.Grade, g.Quantidade, Dinheiro.Formatar(unit), Dinheiro.Formatar(g.TotalCentavos), celulas));
        }
        QuantidadeDeProdutos = Produtos.Count;
        RecalcularTotais();
        GuardarRascunho();
        IrParaConferenciaCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Desconto digitado: "10%" é percentual; "50" ou "50,00" é em reais. Vazio = sem desconto. Devolve falso se não entendeu.</summary>
    private bool LerDesconto(out long centavos, out decimal? percentual)
    {
        centavos = 0; percentual = null;
        var t = DescontoTexto.Trim();
        if (t.Length == 0) return true;
        if (t.EndsWith('%'))
        {
            if (!decimal.TryParse(t[..^1].Trim().Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var p) || p < 0 || p > 100) return false;
            percentual = p;
            return true;
        }
        return Dinheiro.TentarConverter(t, out centavos) && centavos >= 0;
    }

    private void RecalcularTotais()
    {
        var subtotal = _pedido.SubtotalCentavos;
        TotalPecasTexto = _pedido.TotalPecas == 1 ? "1 peça" : $"{_pedido.TotalPecas} peças";
        SubtotalTexto = Dinheiro.Formatar(subtotal);
        long desconto = 0;
        if (!LerDesconto(out var centavos, out var pct)) { DescontoInfo = "Desconto inválido (use 50,00 ou 10%)."; TotalTexto = Dinheiro.Formatar(subtotal); return; }
        desconto = pct is { } p ? (long)Math.Round(subtotal * p / 100m, MidpointRounding.AwayFromZero) : centavos;
        DescontoInfo = desconto > subtotal ? "O desconto não pode passar do total." : desconto > 0 ? "− " + Dinheiro.Formatar(desconto) : "";
        TotalTexto = Dinheiro.Formatar(Math.Max(0, subtotal - desconto));
    }

    [RelayCommand]
    private Task EditarProduto(LinhaPedidoAtacado? linha) => ExecutarAsync(async () =>
    {
        if (linha is null || _pedido.Finalizado) return;
        var leitura = await _atacado.LerAsync(linha.Referencia == "—" ? linha.Nome : linha.Referencia);
        if (leitura is null || leitura.Produto.Id != linha.ProdutoId)
        {
            MostrarErro("Não consegui abrir este produto para editar. Remova e lance de novo.");
            return;
        }
        _editando = true;
        // Na edição o estoque livre é o do cadastro (o que já está no pedido pode ser trocado).
        AbrirGrade(leitura, ColetarQuantidades(linha.ProdutoId));
    });

    [RelayCommand]
    private void RemoverProduto(LinhaPedidoAtacado? linha)
    {
        if (linha is null || _pedido.Finalizado) return;
        if (!Confirmar($"Tirar \"{linha.Nome}\" ({linha.Pecas} peças) do pedido?")) return;
        _pedido.RemoverProduto(linha.ProdutoId);
        AtualizarPedido();
        PedirFocoBusca?.Invoke();
    }

    [RelayCommand]
    private void LimparPedido()
    {
        if (_pedido.Finalizado) return;
        if (!_pedido.Vazio && !Confirmar($"Apagar o pedido inteiro ({_pedido.TotalPecas} peças)?")) return;
        _pedido.Limpar();
        FecharGrade();
        DescontoTexto = "";
        AtualizarPedido();
        PedirFocoBusca?.Invoke();
    }

    // ---------------- conferência e finalização ----------------

    public static IReadOnlyList<FormaPagamento> Formas { get; } = new[]
    {
        FormaPagamento.Pix, FormaPagamento.Dinheiro, FormaPagamento.CartaoDebito, FormaPagamento.CartaoCredito, FormaPagamento.Cheque, FormaPagamento.APrazo
    };

    public static string NomeDaForma(FormaPagamento f) => SelecaoPagamento.Nome(f);

    [ObservableProperty, NotifyPropertyChangedFor(nameof(EmMontagem), nameof(RotuloTotal))] private bool _emConferencia;
    [ObservableProperty] private FormaPagamento _forma = FormaPagamento.Pix;
    [ObservableProperty] private int _parcelas = 1;
    [ObservableProperty] private string _recebidoTexto = "";
    [ObservableProperty] private string _trocoTexto = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(EmMontagem))] private bool _concluida;
    [ObservableProperty] private string _concluidaTexto = "";
    public bool EmMontagem => !EmConferencia && !Concluida;
    public string RotuloTotal => EmConferencia ? "Conferência · total a pagar" : "Total do pedido";
    public IReadOnlyList<OpcaoFormaAtacado> OpcoesForma { get; } = Formas.Select(f => new OpcaoFormaAtacado(f, SelecaoPagamento.Nome(f))).ToList();

    [RelayCommand]
    private void EscolherForma(OpcaoFormaAtacado? o)
    {
        if (o is not null) Forma = o.Forma;
    }

    private void MarcarForma()
    {
        foreach (var o in OpcoesForma) o.Selecionada = o.Forma == Forma;
    }
    public bool FormaEhDinheiro => Forma == FormaPagamento.Dinheiro;
    public bool FormaEhCredito => Forma == FormaPagamento.CartaoCredito;
    public static IReadOnlyList<int> OpcoesParcelas { get; } = new[] { 1, 2, 3, 4 };
    public string ClienteConferencia => ClienteTexto;

    partial void OnFormaChanged(FormaPagamento value)
    {
        MarcarForma();
        OnPropertyChanged(nameof(FormaEhDinheiro));
        OnPropertyChanged(nameof(FormaEhCredito));
        if (value != FormaPagamento.CartaoCredito) Parcelas = 1;
        AtualizarTroco();
    }

    partial void OnRecebidoTextoChanged(string value) => AtualizarTroco();

    private void AtualizarTroco()
    {
        if (Forma != FormaPagamento.Dinheiro || !Dinheiro.TentarConverter(RecebidoTexto, out var recebido)) { TrocoTexto = ""; return; }
        LerDesconto(out var c, out var p);
        var desconto = p is { } pp ? (long)Math.Round(_pedido.SubtotalCentavos * pp / 100m, MidpointRounding.AwayFromZero) : c;
        var total = Math.Max(0, _pedido.SubtotalCentavos - desconto);
        TrocoTexto = recebido >= total ? "Troco " + Dinheiro.Formatar(recebido - total) : "Falta " + Dinheiro.Formatar(total - recebido);
    }

    private bool PodeConferir() => !_pedido.Vazio && !_pedido.Finalizado && !EmConferencia;

    [RelayCommand(CanExecute = nameof(PodeConferir))]
    private void IrParaConferencia()
    {
        if (!LerDesconto(out _, out _)) { MostrarErro("Desconto inválido. Use um valor em reais (50,00) ou percentual (10%)."); return; }
        if (GradeAberta) FecharGrade();
        OnPropertyChanged(nameof(ClienteConferencia));
        RecebidoTexto = "";
        EmConferencia = true;
        IrParaConferenciaCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void VoltarParaMontagem()
    {
        if (_pedido.Finalizado) return;
        EmConferencia = false;
        IrParaConferenciaCommand.NotifyCanExecuteChanged();
        PedirFocoBusca?.Invoke();
    }

    [RelayCommand]
    private Task Finalizar() => ExecutarAsync(async () =>
    {
        if (_ocupado || _pedido.Vazio && !_pedido.Finalizado) return;
        if (!LerDesconto(out var desconto, out var pct)) throw new RegraDeNegocioException("Desconto inválido. Use um valor em reais (50,00) ou percentual (10%).");
        if (Forma == FormaPagamento.APrazo && Cliente is null) throw new RegraDeNegocioException("Para vender a prazo, escolha o cliente.");

        // Mesma regra do PDV: sem caixa aberto (do dia) a venda ficaria fora do fechamento.
        if (_caixa is not null)
        {
            var aberto = await _caixa.ObterAbertoAsync();
            if (aberto is null)
                throw new RegraDeNegocioException("Abra o caixa antes de finalizar a venda. Sem um turno aberto, a venda fica fora do fechamento.");
            if (aberto.DataAbertura.Date < DateTime.Today)
                throw new RegraDeNegocioException($"O caixa aberto em {aberto.DataAbertura:dd/MM} é de um dia anterior. Feche-o e abra o de hoje antes de vender.");
        }

        long? recebido = null;
        if (Forma == FormaPagamento.Dinheiro && RecebidoTexto.Trim().Length > 0)
        {
            if (!Dinheiro.TentarConverter(RecebidoTexto, out var r)) throw new RegraDeNegocioException("Valor recebido inválido.");
            recebido = r;
        }

        _ocupado = true;
        try
        {
            var venda = await _pedido.FinalizarAsync(_vendas, Forma, desconto, recebido, Parcelas, pct);
            Concluida = true;
            EmConferencia = false;
            AvisoCaixa = "";
            GuardarRascunho(); // vendida: o rascunho não pode voltar no próximo dia
            ConcluidaTexto = $"Venda #{venda.Id} finalizada · {_pedido.TotalPecas} peça(s) · {Dinheiro.Formatar(venda.TotalCentavos)}"
                + (venda.TrocoCentavos > 0 ? $" · troco {Dinheiro.Formatar(venda.TrocoCentavos)}" : "");
            MostrarSucesso(ConcluidaTexto);
            _ = CarregarResumoAsync();
            // O cupom sai DEPOIS da venda gravada: falha da impressora nunca desfaz a venda.
            if (_cupons is not null)
            {
                try { if (await _cupons.ImprimirAoFinalizarAsync(venda.Id)) MostrarSucesso("Cupom enviado para a impressora."); }
                catch (Exception ex) { MostrarErro($"Venda finalizada, mas o cupom não foi impresso: {ex.Message}"); }
            }
        }
        finally { _ocupado = false; }
    });

    [RelayCommand]
    private void NovaVenda()
    {
        _pedido = new PedidoAtacado();
        Cliente = null;
        BuscaCliente = "";
        DescontoTexto = "";
        Forma = FormaPagamento.Pix;
        Concluida = false;
        EmConferencia = false;
        FecharGrade();
        AtualizarPedido();
        PedirFocoBusca?.Invoke();
    }

    // ---------------- resumo e histórico do atacado ----------------

    public static IReadOnlyList<string> Periodos { get; } = new[] { "Hoje", "Últimos 7 dias", "Últimos 30 dias", "Este mês" };
    [ObservableProperty] private string _periodo = "Últimos 7 dias";
    [ObservableProperty] private string _resumoTotal = "R$ 0,00";
    [ObservableProperty] private string _resumoVendas = "0";
    [ObservableProperty] private string _resumoPecas = "0";
    [ObservableProperty] private string _resumoTicket = "R$ 0,00";
    public ObservableCollection<LinhaRankingAtacado> RankingProdutos { get; } = new();
    public ObservableCollection<LinhaRankingAtacado> RankingTamanhos { get; } = new();
    public ObservableCollection<LinhaRankingAtacado> RankingClientes { get; } = new();
    public ObservableCollection<LinhaHistoricoAtacado> Historico { get; } = new();
    [ObservableProperty] private bool _historicoVazio = true;

    partial void OnPeriodoChanged(string value) => _ = CarregarResumoAsync();

    [RelayCommand]
    private Task CarregarResumo() => CarregarResumoAsync();

    private Task CarregarResumoAsync() => ExecutarAsync(async () =>
    {
        var hoje = DateTime.Today;
        var (de, ate) = Periodo switch
        {
            "Hoje" => (hoje, hoje),
            "Últimos 30 dias" => (hoje.AddDays(-29), hoje),
            "Este mês" => (new DateTime(hoje.Year, hoje.Month, 1), hoje),
            _ => (hoje.AddDays(-6), hoje)
        };
        var r = await _relatorio.ResumoAsync(de, ate);
        var h = await _relatorio.HistoricoAsync(de, ate);
        ResumoTotal = Dinheiro.Formatar(r.TotalCentavos);
        ResumoVendas = r.Vendas.ToString(CultureInfo.InvariantCulture);
        ResumoPecas = r.Pecas.ToString(CultureInfo.InvariantCulture);
        ResumoTicket = Dinheiro.Formatar(r.TicketMedioCentavos);
        Trocar(RankingProdutos, r.Produtos.Take(8).Select(p => new LinhaRankingAtacado(p.Nome, $"{p.Pecas} peças", Dinheiro.Formatar(p.TotalCentavos))));
        Trocar(RankingTamanhos, r.Tamanhos.Take(8).Select(t => new LinhaRankingAtacado(t.Tamanho == Tamanhos.SemTamanho ? "Sem tamanho" : t.Tamanho, "", $"{t.Pecas} peças")));
        Trocar(RankingClientes, r.Clientes.Take(8).Select(c => new LinhaRankingAtacado(c.Nome, $"{c.Vendas} venda(s) · {c.Pecas} peças", Dinheiro.Formatar(c.TotalCentavos))));
        Trocar(Historico, h.Select(x => new LinhaHistoricoAtacado(x.VendaId, x.DataHora.ToString("dd/MM HH:mm"), x.Cliente, x.Pecas, Dinheiro.Formatar(x.TotalCentavos), x.Cancelada)));
        HistoricoVazio = Historico.Count == 0;
    });

    private static void Trocar<T>(ObservableCollection<T> destino, IEnumerable<T> itens)
    {
        destino.Clear();
        foreach (var i in itens) destino.Add(i);
    }
}
