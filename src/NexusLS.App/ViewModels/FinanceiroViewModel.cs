using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

public record OpcaoFormaFinanceira(FormaPagamento Forma, string Nome);

public record OpcaoFiltro<T>(T? Valor, string Nome) where T : struct;

/// <summary>Como o lançamento conta no resultado, com o texto de ajuda para o formulário.</summary>
public record OpcaoClassificacao(ClassificacaoLancamento Valor, string Nome, string Ajuda);

/// <summary>Uma categoria na lista de configuração.</summary>
public record LinhaCategoriaFinanceira(int Id, string Nome, string TipoTexto, bool Ativa)
{
    public string SituacaoTexto => Ativa ? "Em uso" : "Desativada";
    public string TextoAlternar => Ativa ? "Desativar" : "Reativar";
}

/// <summary>Uma linha da lista de contas, com os textos prontos.</summary>
public record LinhaLancamento(Lancamento Lancamento, SituacaoLancamento Situacao)
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    public int Id => Lancamento.Id;
    public string Vencimento => Lancamento.Vencimento.ToString("dd/MM/yyyy", PtBr);
    public string Descricao => Lancamento.Descricao;
    public string Detalhe => string.Join(" · ", new[] { Lancamento.Categoria, Lancamento.Contraparte, ClassificacaoTexto }.Where(t => !string.IsNullOrEmpty(t)));

    /// <summary>Tudo sobre a linha para o balãozinho: nome completo da classificação e, se cancelada, o motivo e quem cancelou.</summary>
    public string DetalheCompleto
    {
        get
        {
            var partes = new List<string> { string.Join(" · ", new[] { Lancamento.Categoria, Lancamento.Contraparte,
                Lancamento.Classificacao == ClassificacaoLancamento.Padrao ? null : RegrasFinanceiras.NomeClassificacao(Lancamento.Tipo, Lancamento.Classificacao) }
                .Where(t => !string.IsNullOrEmpty(t))) };
            if (Lancamento.Cancelado)
                partes.Add($"Cancelado: {Lancamento.MotivoCancelamento}" +
                    $"{(string.IsNullOrWhiteSpace(Lancamento.CanceladoPor) ? "" : " (" + Lancamento.CanceladoPor + ")")}" +
                    $"{(Lancamento.CanceladoEm is DateTime q ? " em " + q.ToString("dd/MM/yyyy", PtBr) : "")}");
            if (Lancamento.CorrigeLancamentoId is int original) partes.Add($"Corrige o lançamento #{original}");
            return string.Join("\n", partes.Where(t => !string.IsNullOrEmpty(t)));
        }
    }

    // Na lista a classificação aparece curta ("Outra entrada"); o nome inteiro fica no balãozinho.
    private string? ClassificacaoTexto => Lancamento.Classificacao == ClassificacaoLancamento.Padrao
        ? null : System.Text.RegularExpressions.Regex.Replace(RegrasFinanceiras.NomeClassificacao(Lancamento.Tipo, Lancamento.Classificacao), @"\s*\(.*\)$", "");
    public string TipoTexto => Lancamento.Tipo == TipoLancamento.Despesa ? "A pagar" : "A receber";
    public string ValorTexto => (Lancamento.Tipo == TipoLancamento.Despesa ? "−" : "+") + Dinheiro.Formatar(Lancamento.ValorCentavos);
    public string SituacaoTexto => Situacao switch
    {
        SituacaoLancamento.Pago => Lancamento.Tipo == TipoLancamento.Despesa ? "Pago" : "Recebido",
        SituacaoLancamento.Atrasado => "Atrasado",
        SituacaoLancamento.Cancelado => "Cancelado",
        _ => "Em aberto"
    };
    public bool Atrasado => Situacao == SituacaoLancamento.Atrasado;
    public bool Cancelado => Situacao == SituacaoLancamento.Cancelado;
    /// <summary>Cor da bolinha da situação (web .sit): ok verde, perigo vermelho, neutro cinza; em aberto fica na cor do texto.</summary>
    public string SituacaoTag => Situacao switch
    {
        SituacaoLancamento.Pago => "ok",
        SituacaoLancamento.Atrasado => "perigo",
        SituacaoLancamento.Cancelado => "neutro",
        _ => ""
    };
}

/// <summary>
/// Tela "Financeiro": contas a pagar e a receber (com parcelamento), pagar/estornar/cancelar e o resumo do período
/// (vendas do PDV + lançamentos). Nada é apagado: cancela-se com motivo.
/// </summary>
public partial class FinanceiroViewModel : ViewModelBase
{
    private readonly FinanceiroService _financeiro;
    private readonly CategoriaFinanceiraService? _categoriasServico;
    private readonly Func<DateTime> _agora;
    private IReadOnlyList<string> _categoriasDespesa = RegrasFinanceiras.CategoriasDespesa;
    private IReadOnlyList<string> _categoriasReceita = RegrasFinanceiras.CategoriasReceita;
    private int _versao;
    private bool _definindoPeriodo;
    private IReadOnlyList<Lancamento> _ultimaLista = Array.Empty<Lancamento>();

    public FinanceiroViewModel(FinanceiroService financeiro, Func<DateTime>? agora = null, CategoriaFinanceiraService? categorias = null)
    {
        _financeiro = financeiro;
        _categoriasServico = categorias;
        _agora = agora ?? (() => DateTime.Now);
        var hoje = _agora().Date;
        _de = new DateTime(hoje.Year, hoje.Month, 1);
        _ate = _de.Value.AddMonths(1).AddDays(-1);
        _formVencimento = hoje;
        _formForma = Formas[0];
        _pagarForma = Formas[0];
        _filtroTipo = FiltrosTipo[0];
        _filtroSituacao = FiltrosSituacao[0];
        _formClassificacao = OpcoesClassificacao(true)[0];
        Carregamento = CarregarAsync();
    }

    /// <summary>A primeira carga (os testes esperam por ela).</summary>
    public Task Carregamento { get; }

    // As caixas de janela ficam na View.
    public Func<string, string?> EscolherArquivoParaSalvar { get; set; } = _ => null;
    public Func<string, string?> PedirMotivo { get; set; } = _ => null;
    public Func<string, bool> Confirmar { get; set; } = _ => true;

    public IReadOnlyList<OpcaoFormaFinanceira> Formas { get; } = SelecaoPagamento.Formas
        .Where(f => f != FormaPagamento.APrazo).Select(f => new OpcaoFormaFinanceira(f, SelecaoPagamento.Nome(f))).ToList();

    public IReadOnlyList<OpcaoFiltro<TipoLancamento>> FiltrosTipo { get; } = new OpcaoFiltro<TipoLancamento>[]
    {
        new(null, "Tudo"), new(TipoLancamento.Despesa, "A pagar"), new(TipoLancamento.Receita, "A receber")
    };

    public IReadOnlyList<OpcaoFiltro<SituacaoLancamento>> FiltrosSituacao { get; } = new OpcaoFiltro<SituacaoLancamento>[]
    {
        new(null, "Todas"), new(SituacaoLancamento.Aberto, "Em aberto"), new(SituacaoLancamento.Atrasado, "Atrasadas"),
        new(SituacaoLancamento.Pago, "Pagas / recebidas"), new(SituacaoLancamento.Cancelado, "Canceladas")
    };

    public ObservableCollection<LinhaLancamento> Linhas { get; } = new();
    public ObservableCollection<string> DespesasPorCategoria { get; } = new();

    // ----- Lista da tela (igual à web): um segmento "A pagar | A receber" mostra só as contas daquele tipo -----
    /// <summary>As linhas do tipo escolhido no segmento (a lista completa continua em <see cref="Linhas"/>).</summary>
    public ObservableCollection<LinhaLancamento> LinhasDoTipo { get; } = new();
    [ObservableProperty] private bool _listaReceber;
    public bool ListaPagar { get => !ListaReceber; set { if (value) ListaReceber = false; } }
    partial void OnListaReceberChanged(bool value)
    {
        OnPropertyChanged(nameof(ListaPagar));
        OnPropertyChanged(nameof(TextoListaVazia));
        if (Selecionada is not null && (Selecionada.Lancamento.Tipo == TipoLancamento.Receita) != value) Selecionada = null;
        AtualizarLinhasDoTipo();
    }
    public bool ListaVazia => LinhasDoTipo.Count == 0;
    public string TextoListaVazia => ListaReceber ? "Nenhuma conta a receber neste período." : "Nenhuma conta a pagar neste período.";
    public string SegmentoPagarTexto => $"A pagar: {APagarTexto}";
    public string SegmentoReceberTexto => $"A receber: {AReceberTexto}";
    partial void OnAPagarTextoChanged(string value) => OnPropertyChanged(nameof(SegmentoPagarTexto));
    partial void OnAReceberTextoChanged(string value) => OnPropertyChanged(nameof(SegmentoReceberTexto));

    private void AtualizarLinhasDoTipo()
    {
        var tipo = ListaReceber ? TipoLancamento.Receita : TipoLancamento.Despesa;
        LinhasDoTipo.Clear();
        foreach (var l in Linhas.Where(l => l.Lancamento.Tipo == tipo)) LinhasDoTipo.Add(l);
        OnPropertyChanged(nameof(ListaVazia));
    }

    /// <summary>Categorias da lista de configuração só do tipo escolhido ("A pagar" ou "A receber"), como chips.</summary>
    public IEnumerable<LinhaCategoriaFinanceira> CategoriasDoTipo =>
        CategoriasGerenciadas.Where(c => c.TipoTexto == (NovaCategoriaEhDespesa ? "A pagar" : "A receber"));
    public bool NovaCategoriaEhReceita { get => !NovaCategoriaEhDespesa; set { if (value) NovaCategoriaEhDespesa = false; } }
    partial void OnNovaCategoriaEhDespesaChanged(bool value)
    {
        OnPropertyChanged(nameof(NovaCategoriaEhReceita));
        OnPropertyChanged(nameof(CategoriasDoTipo));
    }

    // ----- Atalho de período marcado no segmento (some quando a data é mudada à mão) -----
    [ObservableProperty] private string _atalho = "mes";
    partial void OnAtalhoChanged(string value)
    {
        OnPropertyChanged(nameof(AtalhoMes));
        OnPropertyChanged(nameof(AtalhoAnterior));
        OnPropertyChanged(nameof(AtalhoProximos));
    }
    public bool AtalhoMes { get => Atalho == "mes"; set { if (value && Atalho != "mes") MesAtual(); } }
    public bool AtalhoAnterior { get => Atalho == "anterior"; set { if (value && Atalho != "anterior") MesAnterior(); } }
    public bool AtalhoProximos { get => Atalho == "prox30"; set { if (value && Atalho != "prox30") ProximosTrintaDias(); } }

    /// <summary>Quantas vendas entraram no período ("43 vendas" embaixo do total).</summary>
    [ObservableProperty] private string _vendasDetalhe = "";
    /// <summary>Despesas por categoria e o que ficou fora do resultado, para o balãozinho dos números.</summary>
    [ObservableProperty] private string _despesasDetalhe = "";
    [ObservableProperty] private string _receitasDetalhe = "";

    /// <summary>A View pergunta o dia e a forma (como a web); nulo = usa a forma escolhida e agora.</summary>
    public Func<LinhaLancamento, (DateTime Dia, FormaPagamento Forma)?>? PedirPagamento { get; set; }

    public IReadOnlyList<string> Categorias => FormEhDespesa ? _categoriasDespesa : _categoriasReceita;

    /// <summary>As classificações que valem para o tipo escolhido (a primeira é a comum, que conta no resultado).</summary>
    public IReadOnlyList<OpcaoClassificacao> Classificacoes => OpcoesClassificacao(FormEhDespesa);

    private static IReadOnlyList<OpcaoClassificacao> OpcoesClassificacao(bool despesa)
    {
        var tipo = despesa ? TipoLancamento.Despesa : TipoLancamento.Receita;
        return RegrasFinanceiras.ClassificacoesDe(tipo)
            .Select(c => new OpcaoClassificacao(c, RegrasFinanceiras.NomeClassificacao(tipo, c), RegrasFinanceiras.AjudaClassificacao(tipo, c))).ToList();
    }

    public ObservableCollection<LinhaCategoriaFinanceira> CategoriasGerenciadas { get; } = new();
    [ObservableProperty] private string _novaCategoria = "";
    [ObservableProperty] private bool _novaCategoriaEhDespesa = true;

    // ----- Período e filtros -----
    [ObservableProperty] private DateTime? _de;
    [ObservableProperty] private DateTime? _ate;
    [ObservableProperty] private OpcaoFiltro<TipoLancamento>? _filtroTipo;
    [ObservableProperty] private OpcaoFiltro<SituacaoLancamento>? _filtroSituacao;
    [ObservableProperty] private string _busca = "";
    [ObservableProperty] private LinhaLancamento? _selecionada;

    partial void OnDeChanged(DateTime? value) { if (!_definindoPeriodo) { Atalho = ""; _ = CarregarAsync(); } }
    partial void OnAteChanged(DateTime? value) { if (!_definindoPeriodo) { Atalho = ""; _ = CarregarAsync(); } }
    partial void OnFiltroTipoChanged(OpcaoFiltro<TipoLancamento>? value) => _ = CarregarAsync();
    partial void OnFiltroSituacaoChanged(OpcaoFiltro<SituacaoLancamento>? value) => _ = CarregarAsync();
    partial void OnBuscaChanged(string value) => _ = CarregarAsync();

    // ----- Resumo -----
    [ObservableProperty] private string _vendasTexto = "";
    [ObservableProperty] private string _lucroBrutoTexto = "";
    [ObservableProperty] private string _receitasTexto = "";
    [ObservableProperty] private string _despesasTexto = "";
    [ObservableProperty] private string _resultadoTexto = "";
    [ObservableProperty] private bool _resultadoNegativo;
    [ObservableProperty] private string _aPagarTexto = "";
    [ObservableProperty] private string _aReceberTexto = "";
    [ObservableProperty] private string _entradasForaTexto = "";
    [ObservableProperty] private string _saidasForaTexto = "";
    [ObservableProperty] private bool _temForaDoResultado;
    [ObservableProperty] private string _atrasadosTexto = "";
    [ObservableProperty] private bool _temAtrasados;

    // ----- Formulário -----
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Categorias))]
    [NotifyPropertyChangedFor(nameof(Classificacoes))]
    private bool _formEhDespesa = true;
    [ObservableProperty] private OpcaoClassificacao _formClassificacao;
    partial void OnFormEhDespesaChanged(bool value)
    {
        FormClassificacao = OpcoesClassificacao(value)[0];
        OnPropertyChanged(nameof(FormEhReceita));
    }
    public bool FormEhReceita { get => !FormEhDespesa; set { if (value) FormEhDespesa = false; } }
    [ObservableProperty] private string _formDescricao = "";
    [ObservableProperty] private string _formCategoria = "";
    [ObservableProperty] private string _formContraparte = "";
    [ObservableProperty] private string _formValor = "";
    [ObservableProperty] private DateTime? _formVencimento;
    [ObservableProperty] private string _formParcelas = "1";
    [ObservableProperty] private bool _formJaPago;
    [ObservableProperty] private OpcaoFormaFinanceira _formForma;
    [ObservableProperty] private string _formObservacao = "";
    [ObservableProperty] private int? _editandoId;

    [ObservableProperty] private OpcaoFormaFinanceira _pagarForma;

    public bool Editando => EditandoId is not null;
    public bool PodeParcelar => !Editando;
    /// <summary>true = o formulário está corrigindo um lançamento JÁ PAGO (cancela o original e cria o corrigido).</summary>
    [ObservableProperty] private bool _corrigindo;
    partial void OnCorrigindoChanged(bool value)
    {
        OnPropertyChanged(nameof(TituloFormulario));
        OnPropertyChanged(nameof(TextoSalvar));
    }
    public string TextoSalvar => Corrigindo ? "Salvar correção" : "Salvar (Ctrl+S)";
    public string TituloFormulario => Corrigindo ? "Corrigir lançamento pago" : Editando ? "Editar lançamento" : "Novo lançamento";
    partial void OnEditandoIdChanged(int? value)
    {
        OnPropertyChanged(nameof(Editando));
        OnPropertyChanged(nameof(PodeParcelar));
        OnPropertyChanged(nameof(TituloFormulario));
    }

    // ----- Seleção: o que dá para fazer com a linha escolhida -----
    public bool PodePagar => Selecionada is { Situacao: SituacaoLancamento.Aberto or SituacaoLancamento.Atrasado };
    public bool PodeEstornar => Selecionada is { Situacao: SituacaoLancamento.Pago };
    public bool PodeCancelar => PodePagar;
    public bool PodeEditar => PodePagar;

    /// <summary>Lançamento já pago (que não veio de compra) só se corrige ou se retira: o original fica cancelado no histórico.</summary>
    public bool PodeCorrigirPago => Selecionada is { Situacao: SituacaoLancamento.Pago } s && s.Lancamento.CompraId is null;
    public string TextoPagar => Selecionada?.Lancamento.Tipo == TipoLancamento.Receita ? "Receber" : "Pagar";
    public bool TemSelecionada => Selecionada is not null;

    partial void OnSelecionadaChanged(LinhaLancamento? value)
    {
        OnPropertyChanged(nameof(PodePagar));
        OnPropertyChanged(nameof(PodeEstornar));
        OnPropertyChanged(nameof(PodeCancelar));
        OnPropertyChanged(nameof(PodeEditar));
        OnPropertyChanged(nameof(PodeCorrigirPago));
        OnPropertyChanged(nameof(TextoPagar));
        OnPropertyChanged(nameof(TemSelecionada));
    }

    // ================= período (atalhos) =================

    [RelayCommand] private void MesAtual() { Atalho = "mes"; DefinirPeriodo(Primeiro(_agora().Date), Primeiro(_agora().Date).AddMonths(1).AddDays(-1)); }
    [RelayCommand] private void MesAnterior() { Atalho = "anterior"; var p = Primeiro(_agora().Date).AddMonths(-1); DefinirPeriodo(p, p.AddMonths(1).AddDays(-1)); }
    [RelayCommand] private void ProximosTrintaDias() { Atalho = "prox30"; DefinirPeriodo(_agora().Date, _agora().Date.AddDays(30)); }

    private static DateTime Primeiro(DateTime d) => new(d.Year, d.Month, 1);

    private void DefinirPeriodo(DateTime de, DateTime ate)
    {
        _definindoPeriodo = true;
        De = de;
        Ate = ate;
        _definindoPeriodo = false;
        _ = CarregarTelaAsync(CarregarAsync);
    }

    // ================= carregar =================

    [RelayCommand]
    private Task CarregarAsync() => ExecutarAsync(async () =>
    {
        var versao = ++_versao;
        if (De is not DateTime de || Ate is not DateTime ate)
            throw new RegraDeNegocioException("Escolha as duas datas do período.");
        if (ate < de) throw new RegraDeNegocioException("A data final não pode ser antes da inicial.");

        var lista = await _financeiro.ListarAsync(new FiltroLancamentos(de, ate, FiltroTipo?.Valor, FiltroSituacao?.Valor, Busca));
        var resumo = await _financeiro.ResumoAsync(de, ate);
        if (_categoriasServico is not null) await CarregarCategoriasAsync();
        if (versao != _versao) return; // chegou uma consulta mais nova: esta resposta já é velha

        var hoje = _agora();
        var idSelecionado = Selecionada?.Id;
        _ultimaLista = lista;
        Linhas.Clear();
        foreach (var l in lista) Linhas.Add(new LinhaLancamento(l, RegrasFinanceiras.Situacao(l, hoje)));
        Selecionada = Linhas.FirstOrDefault(l => l.Id == idSelecionado);
        AtualizarLinhasDoTipo();

        VendasTexto = Dinheiro.Formatar(resumo.VendasCentavos);
        LucroBrutoTexto = Dinheiro.Formatar(resumo.LucroBrutoCentavos);
        ReceitasTexto = Dinheiro.Formatar(resumo.ReceitasRecebidasCentavos);
        DespesasTexto = Dinheiro.Formatar(resumo.DespesasPagasCentavos);
        ResultadoTexto = Dinheiro.Formatar(resumo.ResultadoCentavos);
        ResultadoNegativo = resumo.ResultadoCentavos < 0;
        APagarTexto = Dinheiro.Formatar(resumo.APagarCentavos);
        AReceberTexto = Dinheiro.Formatar(resumo.AReceberCentavos);
        TemForaDoResultado = resumo.EntradasForaDoResultadoCentavos + resumo.SaidasForaDoResultadoCentavos > 0;
        EntradasForaTexto = $"Entradas fora do resultado (aportes e outras): {Dinheiro.Formatar(resumo.EntradasForaDoResultadoCentavos)}";
        SaidasForaTexto = $"Saídas fora do resultado (retiradas e outras): {Dinheiro.Formatar(resumo.SaidasForaDoResultadoCentavos)}";
        TemAtrasados = resumo.QuantidadeAtrasados > 0;
        AtrasadosTexto = TemAtrasados
            ? $"{resumo.QuantidadeAtrasados} conta(s) atrasada(s): {Dinheiro.Formatar(resumo.AtrasadosCentavos)}"
            : "Nenhuma conta atrasada";
        DespesasPorCategoria.Clear();
        foreach (var c in resumo.DespesasPorCategoria) DespesasPorCategoria.Add($"{c.Categoria}: {Dinheiro.Formatar(c.TotalCentavos)}");
        VendasDetalhe = resumo.QuantidadeVendas == 1 ? "1 venda" : $"{resumo.QuantidadeVendas} vendas";
        DespesasDetalhe = string.Join("\n", DespesasPorCategoria.Append(SaidasForaTexto).Append(AtrasadosTexto));
        ReceitasDetalhe = EntradasForaTexto;
    });

    // ================= categorias =================

    private async Task CarregarCategoriasAsync()
    {
        var todas = await _categoriasServico!.ListarAsync(incluirInativas: true);
        _categoriasDespesa = todas.Where(c => c.Tipo == TipoLancamento.Despesa && c.Ativa).Select(c => c.Nome).ToList();
        _categoriasReceita = todas.Where(c => c.Tipo == TipoLancamento.Receita && c.Ativa).Select(c => c.Nome).ToList();
        CategoriasGerenciadas.Clear();
        foreach (var c in todas)
            CategoriasGerenciadas.Add(new LinhaCategoriaFinanceira(c.Id, c.Nome, c.Tipo == TipoLancamento.Despesa ? "A pagar" : "A receber", c.Ativa));
        OnPropertyChanged(nameof(Categorias));
        OnPropertyChanged(nameof(CategoriasDoTipo));
    }

    [RelayCommand]
    private Task AdicionarCategoriaAsync() => ExecutarAsync(async () =>
    {
        if (_categoriasServico is null) return;
        await _categoriasServico.CriarAsync(NovaCategoriaEhDespesa ? TipoLancamento.Despesa : TipoLancamento.Receita, NovaCategoria);
        NovaCategoria = "";
        await CarregarCategoriasAsync();
        MostrarSucesso("Categoria salva.");
    });

    [RelayCommand]
    private Task AlternarCategoriaAsync(LinhaCategoriaFinanceira? linha) => ExecutarAsync(async () =>
    {
        if (_categoriasServico is null || linha is null) return;
        await _categoriasServico.DefinirAtivaAsync(linha.Id, !linha.Ativa);
        await CarregarCategoriasAsync();
    });

    // ================= formulário =================

    [RelayCommand]
    private void Novo()
    {
        Corrigindo = false;
        EditandoId = null;
        FormDescricao = FormCategoria = FormContraparte = FormValor = FormObservacao = "";
        FormParcelas = "1";
        FormJaPago = false;
        FormClassificacao = Classificacoes[0];
        FormVencimento = _agora().Date;
        Mensagem = "";
    }

    [RelayCommand]
    private void EditarSelecionada()
    {
        if (Selecionada is not { } s || !PodeEditar) return;
        var l = s.Lancamento;
        EditandoId = l.Id;
        FormEhDespesa = l.Tipo == TipoLancamento.Despesa;
        FormClassificacao = Classificacoes.First(c => c.Valor == l.Classificacao);
        FormDescricao = l.Descricao;
        FormCategoria = l.Categoria ?? "";
        FormContraparte = l.Contraparte ?? "";
        FormValor = Dinheiro.FormatarParaEdicao(l.ValorCentavos);
        FormVencimento = l.Vencimento;
        FormObservacao = l.Observacao ?? "";
        FormJaPago = false;
        FormParcelas = "1";
        Mensagem = "";
    }

    [RelayCommand]
    private void CorrigirSelecionada()
    {
        if (Selecionada is not { } s || !PodeCorrigirPago) return;
        var l = s.Lancamento;
        EditandoId = l.Id;
        Corrigindo = true;
        FormEhDespesa = l.Tipo == TipoLancamento.Despesa;
        FormClassificacao = Classificacoes.First(c => c.Valor == l.Classificacao);
        FormDescricao = l.Descricao;
        FormCategoria = l.Categoria ?? "";
        FormContraparte = l.Contraparte ?? "";
        FormValor = Dinheiro.FormatarParaEdicao(l.ValorCentavos);
        FormVencimento = l.Vencimento;
        FormObservacao = l.Observacao ?? "";
        FormJaPago = false;
        FormParcelas = "1";
        Mensagem = "";
    }

    [RelayCommand]
    private Task RetirarAsync() => ExecutarAsync(async () =>
    {
        if (Selecionada is not { } s || !PodeCorrigirPago) return;
        var motivo = PedirMotivo($"Por que retirar \"{s.Descricao}\" ({s.ValorTexto})? Ele sai dos saldos e continua no histórico, cancelado.");
        if (motivo is null) return;
        await _financeiro.RetirarAsync(s.Id, motivo);
        MostrarSucesso("Lançamento retirado (continua no histórico, com o motivo).");
        await CarregarAsync();
    });

    [RelayCommand]
    private Task SalvarAsync() => ExecutarAsync(async () =>
    {
        if (!Dinheiro.TentarConverter(FormValor, out var valor))
            throw new RegraDeNegocioException("Informe o valor. Exemplo: 150,00");
        if (FormVencimento is not DateTime vencimento)
            throw new RegraDeNegocioException("Informe a data de vencimento.");

        string sucesso;
        if (Corrigindo && EditandoId is int idCorrigir)
        {
            var motivo = PedirMotivo("Por que está corrigindo este lançamento já pago? (o original fica cancelado no histórico)");
            if (motivo is null) return;
            await _financeiro.CorrigirAsync(idCorrigir, new DadosCorrecaoLancamento(FormDescricao, valor, vencimento,
                FormCategoria, FormContraparte, FormObservacao, FormClassificacao.Valor), motivo);
            sucesso = "Lançamento corrigido (o original ficou cancelado no histórico).";
        }
        else if (EditandoId is int id)
        {
            await _financeiro.EditarAsync(id, FormDescricao, valor, vencimento, FormCategoria, FormContraparte, FormObservacao, FormClassificacao.Valor);
            sucesso = "Lançamento atualizado.";
        }
        else
        {
            if (!int.TryParse(FormParcelas, out var parcelas)) throw new RegraDeNegocioException("Informe quantas parcelas (1 para à vista).");
            var criados = await _financeiro.CriarAsync(new DadosLancamento(
                FormEhDespesa ? TipoLancamento.Despesa : TipoLancamento.Receita, FormDescricao, valor, vencimento,
                FormCategoria, FormContraparte, FormObservacao, parcelas, FormJaPago, FormForma.Forma, FormClassificacao.Valor));
            sucesso = criados.Count > 1 ? $"{criados.Count} parcelas lançadas." : "Lançamento salvo.";
        }
        Novo();
        await CarregarAsync();
        MostrarSucesso(sucesso);
    });

    // ================= ações sobre a linha escolhida =================

    [RelayCommand]
    private Task PagarAsync() => ExecutarAsync(async () =>
    {
        if (Selecionada is not { } s || !PodePagar) return;
        if (PedirPagamento is not null)
        {
            if (PedirPagamento(s) is not { } escolha) return;
            var quando = escolha.Dia.Date == _agora().Date ? _agora() : escolha.Dia.Date.AddHours(12);
            await _financeiro.PagarAsync(s.Id, escolha.Forma, quando);
        }
        else await _financeiro.PagarAsync(s.Id, PagarForma.Forma);
        MostrarSucesso(s.Lancamento.Tipo == TipoLancamento.Receita ? "Recebimento registrado." : "Pagamento registrado.");
        // 8.3: a linha é riscada e some antes de a lista se refazer; os saldos contam até o valor novo.
        var limpar = AnimarContaPaga is null ? null : await AnimarContaPaga(s);
        await CarregarAsync();
        limpar?.Invoke();
    });

    /// <summary>A tela risca a linha paga e a faz sumir; devolve o que desfazer depois que a lista se refaz.</summary>
    public Func<LinhaLancamento, Task<Action?>>? AnimarContaPaga { get; set; }

    [RelayCommand]
    private Task EstornarAsync() => ExecutarAsync(async () =>
    {
        if (Selecionada is not { } s || !PodeEstornar) return;
        if (!Confirmar($"Estornar o pagamento de \"{s.Descricao}\"? Ele volta para \"em aberto\".")) return;
        await _financeiro.EstornarPagamentoAsync(s.Id);
        MostrarSucesso("Pagamento estornado.");
        await CarregarAsync();
    });

    [RelayCommand]
    private Task CancelarLancamentoAsync() => ExecutarAsync(async () =>
    {
        if (Selecionada is not { } s || !PodeCancelar) return;
        var motivo = PedirMotivo($"Por que cancelar \"{s.Descricao}\"?");
        if (motivo is null) return;
        await _financeiro.CancelarAsync(s.Id, motivo);
        MostrarSucesso("Lançamento cancelado (continua no histórico).");
        await CarregarAsync();
    });

    [RelayCommand]
    private Task ExportarAsync() => ExecutarAsync(() =>
    {
        var caminho = EscolherArquivoParaSalvar($"financeiro_{De:yyyy-MM-dd}_{Ate:yyyy-MM-dd}.csv");
        if (caminho is null) return Task.CompletedTask;
        ExportadorCsv.Salvar(caminho, ExportadorCsv.Lancamentos(_ultimaLista, _agora()));
        MostrarSucesso($"Arquivo salvo: {Path.GetFileName(caminho)}");
        return Task.CompletedTask;
    });
}
