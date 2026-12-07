using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using static NexusLS.Core.Services.DesempenhoVendas;

namespace NexusLS.App.ViewModels;

/// <summary>Uma barra de gráfico: <c>Fracao</c> vai de 0 a 1 (o maior valor da série = 1).</summary>
public sealed record BarraGrafico(string Rotulo, string Texto, double Fracao);

/// <summary>Um indicador do topo da tela, com a variação contra o período anterior.</summary>
public sealed record Indicador(string Titulo, string Valor, string Variacao, bool Subiu, bool Caiu);

/// <summary>Uma linha dos rankings (mais vendidos, menos vendidos, sem venda).</summary>
public sealed record LinhaRanking(string Nome, string Detalhe);

/// <summary>Uma venda onde apareceu a referência pesquisada.</summary>
public sealed record LinhaVendaBusca(string Data, string Numero, string Quantidade, string Valor);

/// <summary>Um número da faixa do topo (web): título, valor, cor do valor ("azul", "verde" ou ""), a seta com o % e a nota.</summary>
public sealed record KpiDesempenho(string Titulo, string Valor, string Cor, string Seta, bool Subiu, string Nota)
{
    public bool TemSeta => Seta.Length > 0;
}

/// <summary>Uma barra horizontal da web (barrasH): nome à esquerda, valor em negrito e nota à direita, trilho embaixo.</summary>
public sealed record BarraWeb(string Nome, string Valor, string Nota, double Fracao)
{
    public System.Windows.GridLength Cheia => new(Math.Max(0, Fracao), System.Windows.GridUnitType.Star);
    public System.Windows.GridLength Vazia => new(Math.Max(0, 1 - Fracao), System.Windows.GridUnitType.Star);
}

/// <summary>Uma coluna de gráfico de barras em pé (dias da semana, tamanhos).</summary>
public sealed record ColunaWeb(string Rotulo, double Fracao, string Dica);

/// <summary>Uma linha do mapa de calor: o dia e uma casa por hora.</summary>
public sealed record LinhaCalor(string Dia, IReadOnlyList<CelulaCalor> Celulas);

/// <summary>Uma casa do mapa de calor: quanto mais vendeu, mais forte o azul (como o color-mix da web).</summary>
public sealed record CelulaCalor(double Intensidade, string Dica)
{
    public double Opacidade => Intensidade <= 0 ? 0 : Math.Round(Intensidade * 0.9 + 0.08, 3);
}

/// <summary>Uma linha da tabela "Vendas em que apareceu" da pesquisa por referência.</summary>
public sealed record LinhaVendaRef(int Venda, string Data, string Tamanho, int Quantidade, string Valor);

/// <summary>
/// Desempenho de vendas: indicadores do período contra o anterior, vendas no tempo, rankings e quebras por categoria,
/// forma de pagamento e quem vendeu. Os gráficos são barras desenhadas pela própria tela (sem biblioteca).
/// </summary>
public partial class DesempenhoVendasViewModel : ViewModelBase
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private readonly DesempenhoService _servico;
    private readonly ResumoVendasService? _resumo;
    private ResumoVendas.Completo? _ultimoResumo;
    private ResumoVendas.ResultadoBusca? _ultimaBusca;
    private int _versaoResumo;
    private readonly Func<DateTime> _hoje;
    private int _versao;
    private bool _definindo; // true enquanto um atalho troca período e datas de uma vez (carrega só no fim)

    public DesempenhoVendasViewModel(DesempenhoService servico, Func<DateTime>? hoje = null, ResumoVendasService? resumo = null)
    {
        _servico = servico;
        _resumo = resumo;
        _hoje = hoje ?? (() => DateTime.Today);
        _ate = _hoje().Date;
        _de = _ate.Value.AddDays(-29);
        _tipo = TipoPeriodo.Ultimos30Dias;
        _ = CarregarTelaAsync(AtualizarAsync);
    }

    public ObservableCollection<Indicador> Indicadores { get; } = new();

    // ---------- layout da web aprovada ----------
    /// <summary>"08/11/2026 a 07/12/2026", ao lado do título.</summary>
    [ObservableProperty] private string _periodoCurto = "";
    public ObservableCollection<KpiDesempenho> Kpis { get; } = new();
    [ObservableProperty] private System.Collections.IList _serieValores = Array.Empty<double>();
    [ObservableProperty] private System.Collections.IList _serieAnteriores = Array.Empty<double>();
    [ObservableProperty] private System.Collections.IList _serieRotulos = Array.Empty<string>();
    public string PorTexto => Granularidade switch { Granularidade.Semana => "por semana", Granularidade.Mes => "por mês", _ => "por dia" };
    public ObservableCollection<FatiaDesenhada> RoscaCategorias { get; } = new();
    public ObservableCollection<BarraWeb> BarrasForma { get; } = new();
    public ObservableCollection<BarraWeb> BarrasVendedor { get; } = new();
    public ObservableCollection<BarraWeb> BarrasMais { get; } = new();
    public ObservableCollection<BarraWeb> BarrasMenos { get; } = new();
    public ObservableCollection<ColunaWeb> DiasDaSemana { get; } = new();
    public ObservableCollection<string> HorasCalor { get; } = new();
    public ObservableCollection<LinhaCalor> Calor { get; } = new();
    public ObservableCollection<BarraWeb> BarrasPorQuantidade { get; } = new();
    public ObservableCollection<BarraWeb> BarrasPorValor { get; } = new();
    public ObservableCollection<FatiaDesenhada> RoscaFormasResumo { get; } = new();
    [ObservableProperty] private string _buscaNome = "";
    [ObservableProperty] private string _buscaDetalhe = "";
    public ObservableCollection<LinhaVendaRef> BuscaVendasRef { get; } = new();
    public ObservableCollection<ColunaWeb> BuscaTamanhos { get; } = new();

    // Os segmentos da web: Hoje | 7 dias | 30 dias | Este mês (nenhum marcado quando as datas foram escolhidas à mão).
    public bool PeriodoHoje { get => Tipo == TipoPeriodo.Hoje; set { if (value) Hoje(); } }
    public bool PeriodoSete { get => Tipo == TipoPeriodo.Ultimos7Dias; set { if (value) UltimosSeteDias(); } }
    public bool PeriodoTrinta { get => Tipo == TipoPeriodo.Ultimos30Dias; set { if (value) UltimosTrintaDias(); } }
    public bool PeriodoMes { get => Tipo == TipoPeriodo.MesAtual; set { if (value) MesAtual(); } }

    partial void OnTipoChanged(TipoPeriodo value)
    {
        OnPropertyChanged(nameof(PeriodoHoje)); OnPropertyChanged(nameof(PeriodoSete));
        OnPropertyChanged(nameof(PeriodoTrinta)); OnPropertyChanged(nameof(PeriodoMes));
    }

    /// <summary>Valor sem centavos, como o R0 da web ("R$ 1.316").</summary>
    private static string Curto(long centavos) => "R$ " + Math.Round(centavos / 100m, MidpointRounding.AwayFromZero).ToString("N0", PtBr);

    /// <summary>"▲ 12%" / "▼ 3%" (o sinal da web), vazio sem base de comparação.</summary>
    private static (string Seta, bool Subiu) Sinal(decimal? pct) => pct is decimal v
        ? ($"{(v >= 0 ? "▲" : "▼")} {Math.Abs(Math.Round(v, MidpointRounding.AwayFromZero)).ToString("0", PtBr)}%", v >= 0)
        : ("", false);

    private static void Barras(ObservableCollection<BarraWeb> alvo, IEnumerable<(string Nome, long Valor, string Texto, string Nota)> itens)
    {
        var lista = itens.ToList();
        var maior = Math.Max(1, lista.Count == 0 ? 1 : lista.Max(i => i.Valor));
        alvo.Clear();
        foreach (var i in lista) alvo.Add(new BarraWeb(i.Nome, i.Texto, i.Nota, (double)i.Valor / maior));
    }
    public ObservableCollection<BarraGrafico> VendasNoTempo { get; } = new();
    public ObservableCollection<BarraGrafico> PorCategoriaBarras { get; } = new();
    public ObservableCollection<BarraGrafico> PorFormaBarras { get; } = new();
    public ObservableCollection<BarraGrafico> PorOperadorBarras { get; } = new();
    public ObservableCollection<LinhaRanking> MaisVendidosLista { get; } = new();
    public ObservableCollection<LinhaRanking> MenosVendidosLista { get; } = new();
    public ObservableCollection<LinhaRanking> SemVendasLista { get; } = new();

    // Resumo completo de vendas e pesquisa por referência/produto
    public ObservableCollection<Indicador> ResumoIndicadores { get; } = new();
    public ObservableCollection<LinhaRanking> ResumoFormas { get; } = new();
    public ObservableCollection<LinhaRanking> ResumoDias { get; } = new();
    public ObservableCollection<LinhaRanking> ResumoHorarios { get; } = new();
    public ObservableCollection<LinhaRanking> ResumoPorQuantidade { get; } = new();
    public ObservableCollection<LinhaRanking> ResumoPorValor { get; } = new();
    public ObservableCollection<LinhaRanking> ResumoVendedores { get; } = new();
    public ObservableCollection<LinhaRanking> BuscaVariacoes { get; } = new();
    public ObservableCollection<LinhaVendaBusca> BuscaVendas { get; } = new();

    [ObservableProperty] private string _pesquisaReferencia = "";
    [ObservableProperty] private string _buscaTotais = "";
    [ObservableProperty] private string _buscaAviso = "";
    [ObservableProperty] private string _resumoCancelamentos = "";
    [ObservableProperty] private string _avisoVendedores = "";
    [ObservableProperty] private bool _temBusca;
    [ObservableProperty] private bool _temResumo;

    partial void OnPesquisaReferenciaChanged(string value) => _ = ExecutarAsync(CarregarResumoAsync);

    private const string Todas = "Todas";
    private bool _preenchendoFiltros;

    public ObservableCollection<string> OpcoesCategoria { get; } = new() { Todas };
    public ObservableCollection<string> OpcoesOperador { get; } = new() { Todas };
    public IReadOnlyList<string> OpcoesForma { get; } =
        new[] { Todas }.Concat(SelecaoPagamento.Formas.Select(SelecaoPagamento.Nome)).ToList();

    [ObservableProperty] private string _filtroCategoria = Todas;
    [ObservableProperty] private string _filtroOperador = Todas;
    [ObservableProperty] private string _filtroForma = Todas;
    [ObservableProperty] private string _filtroProduto = "";

    /// <summary>Pergunta onde salvar o CSV (a tela define; nulo = cancelou).</summary>
    public Func<string, string?> EscolherArquivoParaSalvar { get; set; } = _ => null;

    partial void OnFiltroCategoriaChanged(string value) => FiltroMudou();
    partial void OnFiltroOperadorChanged(string value) => FiltroMudou();
    partial void OnFiltroFormaChanged(string value) => FiltroMudou();
    partial void OnFiltroProdutoChanged(string value) => FiltroMudou();

    private void FiltroMudou()
    {
        if (!_preenchendoFiltros) _ = AtualizarAsync();
    }

    private FiltroDesempenho MontarFiltro() => new(
        FiltroCategoria is null or Todas ? null : FiltroCategoria,
        string.IsNullOrWhiteSpace(FiltroProduto) ? null : FiltroProduto,
        FiltroForma is null or Todas ? null : SelecaoPagamento.Formas.FirstOrDefault(f => SelecaoPagamento.Nome(f) == FiltroForma),
        FiltroOperador is null or Todas ? null : FiltroOperador);

    public bool TemFiltro => !MontarFiltro().Vazio;

    [RelayCommand]
    private void LimparFiltros()
    {
        _preenchendoFiltros = true;
        FiltroCategoria = FiltroOperador = FiltroForma = Todas;
        FiltroProduto = "";
        _preenchendoFiltros = false;
        _ = AtualizarAsync();
    }

    /// <summary>Atualiza as listas de categoria/operador sem perder o que está escolhido.</summary>
    private void AtualizarOpcoes(ObservableCollection<string> alvo, IEnumerable<string> novas, string atual, Action<string> restaurar)
    {
        var lista = new[] { Todas }.Concat(novas).ToList();
        if (atual != Todas && !lista.Contains(atual)) lista.Add(atual);
        if (alvo.SequenceEqual(lista)) return;
        _preenchendoFiltros = true;
        alvo.Clear();
        foreach (var i in lista) alvo.Add(i);
        restaurar(atual);
        _preenchendoFiltros = false;
    }

    /// <summary>Salva em CSV as linhas vendidas do período, respeitando os filtros da tela.</summary>
    [RelayCommand]
    private Task ExportarAsync() => ExecutarAsync(async () =>
    {
        if (De is not DateTime de || Ate is not DateTime ate)
            throw new RegraDeNegocioException("Escolha as duas datas do período.");
        var periodo = Resolver(TipoPeriodo.Personalizado, _hoje(), de, ate);
        var linhas = await _servico.LinhasAsync(periodo, MontarFiltro());
        if (linhas.Count == 0)
            throw new RegraDeNegocioException("Não há vendas neste período e com estes filtros para exportar.");

        var caminho = EscolherArquivoParaSalvar($"desempenho-{de:yyyy-MM-dd}_a_{ate:yyyy-MM-dd}.csv");
        if (caminho is null) return;
        ExportadorCsv.Salvar(caminho, ExportadorCsv.Desempenho(linhas));
        MostrarSucesso($"Arquivo salvo: {caminho} ({linhas.Count} linha(s)).");
    });

    [ObservableProperty] private TipoPeriodo _tipo;
    [ObservableProperty] private DateTime? _de;
    [ObservableProperty] private DateTime? _ate;
    [ObservableProperty] private Granularidade _granularidade = Granularidade.Dia;
    [ObservableProperty] private string _textoPeriodo = "";
    [ObservableProperty] private string _avisoLucro = "";
    [ObservableProperty] private string _avisoOperador = "";
    [ObservableProperty] private bool _temVendas;

    public bool PorDia { get => Granularidade == Granularidade.Dia; set { if (value) Granularidade = Granularidade.Dia; } }
    public bool PorSemana { get => Granularidade == Granularidade.Semana; set { if (value) Granularidade = Granularidade.Semana; } }
    public bool PorMes { get => Granularidade == Granularidade.Mes; set { if (value) Granularidade = Granularidade.Mes; } }

    partial void OnGranularidadeChanged(Granularidade value)
    {
        OnPropertyChanged(nameof(PorDia)); OnPropertyChanged(nameof(PorSemana)); OnPropertyChanged(nameof(PorMes)); OnPropertyChanged(nameof(PorTexto));
        _ = AtualizarAsync();
    }

    partial void OnDeChanged(DateTime? value) { if (!_definindo) { Tipo = TipoPeriodo.Personalizado; _ = AtualizarAsync(); } }
    partial void OnAteChanged(DateTime? value) { if (!_definindo) { Tipo = TipoPeriodo.Personalizado; _ = AtualizarAsync(); } }

    private void Escolher(TipoPeriodo tipo)
    {
        var p = Resolver(tipo, _hoje());
        _definindo = true;
        Tipo = tipo; De = p.Inicio; Ate = p.Fim;
        _definindo = false;
        _ = AtualizarAsync();
    }

    [RelayCommand] private void Hoje() => Escolher(TipoPeriodo.Hoje);
    [RelayCommand] private void UltimosSeteDias() => Escolher(TipoPeriodo.Ultimos7Dias);
    [RelayCommand] private void UltimosTrintaDias() => Escolher(TipoPeriodo.Ultimos30Dias);
    [RelayCommand] private void MesAtual() => Escolher(TipoPeriodo.MesAtual);

    [RelayCommand]
    private Task AtualizarAsync() => ExecutarAsync(async () =>
    {
        var versao = ++_versao;
        if (De is not DateTime de || Ate is not DateTime ate)
            throw new RegraDeNegocioException("Escolha as duas datas do período.");
        var periodo = Resolver(TipoPeriodo.Personalizado, _hoje(), de, ate);

        var r = await _servico.GerarAsync(periodo, Granularidade, MontarFiltro());
        if (versao != _versao) return; // chegou uma resposta mais nova

        Mensagem = "";
        AtualizarOpcoes(OpcoesCategoria, r.Categorias, FiltroCategoria, v => FiltroCategoria = v);
        AtualizarOpcoes(OpcoesOperador, r.Operadores, FiltroOperador, v => FiltroOperador = v);
        OnPropertyChanged(nameof(TemFiltro));
        TextoPeriodo = $"{r.Periodo.Inicio:dd/MM/yyyy} a {r.Periodo.Fim:dd/MM/yyyy} ({r.Periodo.Dias} dia(s)), comparado com {r.Anterior.Inicio:dd/MM} a {r.Anterior.Fim:dd/MM}";
        TemVendas = r.Atual.Vendas > 0;

        Indicadores.Clear();
        Indicadores.Add(Montar("Faturamento", Dinheiro.Formatar(r.Atual.FaturamentoCentavos), Variacao(r.Atual.FaturamentoCentavos, r.Antes.FaturamentoCentavos)));
        Indicadores.Add(Montar("Vendas", r.Atual.Vendas.ToString(PtBr), Variacao(r.Atual.Vendas, r.Antes.Vendas)));
        Indicadores.Add(Montar("Peças vendidas", r.Atual.Pecas.ToString(PtBr), Variacao(r.Atual.Pecas, r.Antes.Pecas)));
        Indicadores.Add(Montar("Ticket médio", Dinheiro.Formatar(r.Atual.TicketMedioCentavos), Variacao(r.Atual.TicketMedioCentavos, r.Antes.TicketMedioCentavos)));
        Indicadores.Add(r.Atual.LucroCentavos is long lucro
            ? Montar("Lucro estimado", $"{Dinheiro.Formatar(lucro)} ({r.Atual.MargemPct?.ToString("0.#", PtBr)}%)",
                r.Antes.LucroCentavos is long antes ? Variacao(lucro, antes) : null)
            : new Indicador("Lucro estimado", "—", "", false, false));
        AvisoLucro = r.Atual.LucroCentavos is null && r.Atual.Vendas > 0
            ? $"O lucro não é mostrado porque o custo é conhecido em só {(r.Atual.CoberturaCusto * 100).ToString("0", PtBr)}% do valor vendido. Cadastre o custo dos produtos."
            : "";

        Preencher(VendasNoTempo, r.Serie.Select(p => (p.Rotulo, (decimal)p.FaturamentoCentavos, $"{Dinheiro.Formatar(p.FaturamentoCentavos)} · {p.Vendas} venda(s)")));
        Preencher(PorCategoriaBarras, r.PorCategoria.Select(g => (g.Categoria, (decimal)g.ValorCentavos, $"{Dinheiro.Formatar(g.ValorCentavos)} · {g.Pecas} peça(s)")));
        Preencher(PorFormaBarras, r.PorForma.Select(g => (SelecaoPagamento.Nome(g.Forma), (decimal)g.ValorCentavos, $"{Dinheiro.Formatar(g.ValorCentavos)} · {g.Vendas} venda(s)")));
        if (r.PorOperador is { } ops)
        {
            Preencher(PorOperadorBarras, ops.Select(g => (g.Operador, (decimal)g.ValorCentavos, $"{Dinheiro.Formatar(g.ValorCentavos)} · {g.Vendas} venda(s)")));
            AvisoOperador = "";
        }
        else
        {
            PorOperadorBarras.Clear();
            AvisoOperador = r.Atual.Vendas > 0 ? "Ninguém foi identificado nas vendas deste período, então não dá para separar por quem vendeu." : "";
        }

        // ---- layout da web ----
        PeriodoCurto = $"{r.Periodo.Inicio:dd/MM/yyyy} a {r.Periodo.Fim:dd/MM/yyyy}";
        Kpis.Clear();
        var (sFat, uFat) = Sinal(Variacao(r.Atual.FaturamentoCentavos, r.Antes.FaturamentoCentavos));
        Kpis.Add(new KpiDesempenho("Faturamento", Dinheiro.Formatar(r.Atual.FaturamentoCentavos), "azul", sFat.Length > 0 ? sFat + " " : "", uFat, "contra o período anterior"));
        Kpis.Add(r.Atual.LucroCentavos is long lucroBruto
            ? new KpiDesempenho("Lucro bruto", Dinheiro.Formatar(lucroBruto), "verde", "", false,
                $"{Math.Round(r.Atual.MargemPct ?? 0, MidpointRounding.AwayFromZero).ToString("0", PtBr)}% do vendido")
            : new KpiDesempenho("Lucro bruto", "—", "", "", false, r.Atual.Vendas > 0 ? "falta o custo dos produtos" : ""));
        var (sV, uV) = Sinal(Variacao(r.Atual.Vendas, r.Antes.Vendas));
        Kpis.Add(new KpiDesempenho("Vendas", r.Atual.Vendas.ToString(PtBr), "", sV, uV, ""));
        var (sP, uP) = Sinal(Variacao(r.Atual.Pecas, r.Antes.Pecas));
        Kpis.Add(new KpiDesempenho("Peças", r.Atual.Pecas.ToString(PtBr), "", sP, uP, ""));
        var (sT, uT) = Sinal(Variacao(r.Atual.TicketMedioCentavos, r.Antes.TicketMedioCentavos));
        Kpis.Add(new KpiDesempenho("Ticket médio", Dinheiro.Formatar(r.Atual.TicketMedioCentavos), "", sT, uT, ""));

        SerieRotulos = r.Serie.Select(p => p.Rotulo).ToList();
        SerieValores = r.Serie.Select(p => (double)p.FaturamentoCentavos).ToList();
        var anteriores = (r.SerieAnterior ?? Array.Empty<PontoSerie>()).Select(p => (double)p.FaturamentoCentavos).Take(r.Serie.Count).ToList();
        while (anteriores.Count < r.Serie.Count) anteriores.Add(0);
        SerieAnteriores = anteriores;

        RoscaCategorias.Clear();
        foreach (var f in PizzaGrafico.Desenhar(Participacao.Fatias(r.PorCategoria.Select(g => (g.Categoria, g.ValorCentavos))))) RoscaCategorias.Add(f);
        Barras(BarrasForma, r.PorForma.Select(g => (SelecaoPagamento.Nome(g.Forma), g.ValorCentavos, Curto(g.ValorCentavos), "")));
        Barras(BarrasVendedor, (r.PorOperador ?? new List<GrupoOperador>()).Select(g => (g.Operador, g.ValorCentavos, Curto(g.ValorCentavos), $"{g.Vendas} vendas")));
        Barras(BarrasMais, r.MaisVendidos.Take(6).Select(p => (p.Nome, (long)p.Pecas, $"{p.Pecas} pç", Curto(p.ValorCentavos))));
        Barras(BarrasMenos, r.MenosVendidos.Take(5).Select(p => (p.Nome, (long)p.Pecas, $"{p.Pecas} pç", Curto(p.ValorCentavos))));

        Preencher(MaisVendidosLista, r.MaisVendidos.Select(p => new LinhaRanking(p.Nome, $"{p.Pecas} peça(s) · {Dinheiro.Formatar(p.ValorCentavos)}")));
        Preencher(MenosVendidosLista, r.MenosVendidos.Select(p => new LinhaRanking(p.Nome, $"{p.Pecas} peça(s) · {Dinheiro.Formatar(p.ValorCentavos)}")));
        Preencher(SemVendasLista, r.SemVendas.Select(p => new LinhaRanking(p.Nome, $"{p.Categoria} · estoque {p.Estoque}")));
        await CarregarResumoAsync();
    });

    /// <summary>Resumo completo (sem os filtros acima) e pesquisa por referência, do período escolhido.</summary>
    private async Task CarregarResumoAsync()
    {
        if (_resumo is null || De is not DateTime de || Ate is not DateTime ate) return;
        var versao = ++_versaoResumo;
        var periodo = Resolver(TipoPeriodo.Personalizado, _hoje(), de, ate);
        var (r, busca) = await _resumo.GerarAsync(periodo, PesquisaReferencia);
        if (versao != _versaoResumo) return;
        _ultimoResumo = r;
        _ultimaBusca = busca;
        TemResumo = r.Vendas.Atual > 0 || r.Canceladas > 0;

        ResumoIndicadores.Clear();
        ResumoIndicadores.Add(Montar("Total vendido", Dinheiro.Formatar(r.Total.Atual), r.Total.VariacaoPct));
        ResumoIndicadores.Add(Montar("Número de vendas", r.Vendas.Atual.ToString(PtBr), r.Vendas.VariacaoPct));
        ResumoIndicadores.Add(Montar("Ticket médio", Dinheiro.Formatar(r.TicketMedio.Atual), r.TicketMedio.VariacaoPct));
        ResumoIndicadores.Add(Montar("Peças vendidas", r.Pecas.Atual.ToString(PtBr), r.Pecas.VariacaoPct));
        ResumoIndicadores.Add(new Indicador("Descontos concedidos", Dinheiro.Formatar(r.DescontosCentavos), "", false, false));
        ResumoIndicadores.Add(new Indicador("Período anterior", Dinheiro.Formatar(r.Total.Anterior),
            $"{r.Anterior.Inicio:dd/MM} a {r.Anterior.Fim:dd/MM}", false, false));
        ResumoCancelamentos = r.Canceladas > 0
            ? $"{r.Canceladas} venda(s) cancelada(s), {Dinheiro.Formatar(r.CanceladasCentavos)}, fora de todos os totais acima."
            : "Nenhuma venda cancelada no período.";

        var pt = PtBr.DateTimeFormat;
        Preencher(ResumoFormas, r.PorForma.Select(f => new LinhaRanking(SelecaoPagamento.Nome(f.Forma), $"{Dinheiro.Formatar(f.ValorCentavos)} · {f.Vendas} venda(s)")));
        Preencher(ResumoDias, r.MelhoresDias.Select(d => new LinhaRanking(Maiuscula(pt.GetDayName(d.Dia)), $"{Dinheiro.Formatar(d.ValorCentavos)} · {d.Vendas} venda(s)")));
        Preencher(ResumoHorarios, r.MelhoresHorarios.Select(h => new LinhaRanking($"{h.Hora:00}h às {h.Hora:00}h59", $"{Dinheiro.Formatar(h.ValorCentavos)} · {h.Vendas} venda(s)")));
        Preencher(ResumoPorQuantidade, r.MaisVendidosPorQuantidade.Select(p => new LinhaRanking(p.Nome, $"{p.Pecas} peça(s) · {Dinheiro.Formatar(p.ValorCentavos)}")));
        Preencher(ResumoPorValor, r.MaisVendidosPorValor.Select(p => new LinhaRanking(p.Nome, $"{Dinheiro.Formatar(p.ValorCentavos)} · {p.Pecas} peça(s)")));
        Preencher(ResumoVendedores, (r.PorVendedor ?? Array.Empty<ResumoVendas.VendedorTotal>()).Select(v => new LinhaRanking(v.Vendedor, $"{Dinheiro.Formatar(v.ValorCentavos)} · {v.Vendas} venda(s)")));
        AvisoVendedores = r.PorVendedor is null && r.Vendas.Atual > 0 ? "Ninguém foi identificado nas vendas deste período." : "";

        // ---- layout da web: dias da semana, mapa de calor, top 5 e a rosca das formas ----
        var nomesDia = new Dictionary<DayOfWeek, string> { [DayOfWeek.Monday] = "seg", [DayOfWeek.Tuesday] = "ter", [DayOfWeek.Wednesday] = "qua",
            [DayOfWeek.Thursday] = "qui", [DayOfWeek.Friday] = "sex", [DayOfWeek.Saturday] = "sáb", [DayOfWeek.Sunday] = "dom" };
        var maiorDia = Math.Max(1, r.PorDiaSemana.Count == 0 ? 1 : r.PorDiaSemana.Max(d => d.ValorCentavos));
        DiasDaSemana.Clear();
        foreach (var d in r.PorDiaSemana)
            DiasDaSemana.Add(new ColunaWeb(nomesDia[d.Dia], (double)d.ValorCentavos / maiorDia, $"{nomesDia[d.Dia]}: {Dinheiro.Formatar(d.ValorCentavos)}"));

        var calor = r.Calor ?? Array.Empty<ResumoVendas.CalorTotal>();
        var primeira = Math.Min(9, calor.Count == 0 ? 9 : calor.Min(c => c.Hora));
        var ultima = Math.Max(18, calor.Count == 0 ? 18 : calor.Max(c => c.Hora));
        var maiorCasa = Math.Max(1, calor.Count == 0 ? 1 : calor.Max(c => c.ValorCentavos));
        HorasCalor.Clear();
        for (var h = primeira; h <= ultima; h++) HorasCalor.Add($"{h}h");
        Calor.Clear();
        foreach (var dia in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday })
        {
            var casas = new List<CelulaCalor>();
            for (var h = primeira; h <= ultima; h++)
            {
                var c = calor.FirstOrDefault(x => x.Dia == dia && x.Hora == h);
                var valor = c?.ValorCentavos ?? 0;
                casas.Add(new CelulaCalor((double)valor / maiorCasa, $"{nomesDia[dia]} {h}h: {Dinheiro.Formatar(valor)}"));
            }
            Calor.Add(new LinhaCalor(nomesDia[dia], casas));
        }
        Barras(BarrasPorQuantidade, r.MaisVendidosPorQuantidade.Take(5).Select(p => (p.Nome, (long)p.Pecas, $"{p.Pecas} pç", "")));
        Barras(BarrasPorValor, r.MaisVendidosPorValor.Take(5).Select(p => (p.Nome, p.ValorCentavos, Curto(p.ValorCentavos), "")));
        RoscaFormasResumo.Clear();
        foreach (var f in PizzaGrafico.Desenhar(Participacao.Fatias(r.PorForma.Select(x => (SelecaoPagamento.Nome(x.Forma), x.ValorCentavos)))))
            RoscaFormasResumo.Add(f with { ChaveCor = MaisVendidosViewModel.CorDaForma(f.Rotulo) });

        BuscaVendasRef.Clear();
        BuscaTamanhos.Clear();
        BuscaNome = busca.Achou ? busca.Vendas[0].Produto + (busca.ProdutosEncontrados > 1 ? $" (+{busca.ProdutosEncontrados - 1})" : "") : "";
        BuscaDetalhe = busca.Achou ? $"{busca.Unidades} peças · {Dinheiro.Formatar(busca.ValorCentavos)}" : "";
        if (busca.Achou)
        {
            foreach (var x in busca.Vendas.OrderByDescending(v => v.DataHora).Take(8))
                BuscaVendasRef.Add(new LinhaVendaRef(x.VendaId, x.DataHora.ToString("dd/MM/yyyy"), string.IsNullOrEmpty(x.Tamanho) ? "—" : x.Tamanho, x.Quantidade, Dinheiro.Formatar(x.ValorCentavos)));
            var maiorTam = Math.Max(1, busca.Variacoes.Max(v => v.Unidades));
            foreach (var v in busca.Variacoes)
                BuscaTamanhos.Add(new ColunaWeb(v.Tamanho.Length == 0 ? "único" : v.Tamanho, (double)v.Unidades / maiorTam, $"{(v.Tamanho.Length == 0 ? "único" : v.Tamanho)}: {v.Unidades}"));
        }

        BuscaVariacoes.Clear();
        BuscaVendas.Clear();
        TemBusca = busca.Achou;
        if (string.IsNullOrWhiteSpace(PesquisaReferencia)) { BuscaTotais = ""; BuscaAviso = ""; }
        else if (!busca.Achou) { BuscaTotais = ""; BuscaAviso = $"Nenhuma venda de \"{PesquisaReferencia.Trim()}\" neste período."; }
        else
        {
            BuscaAviso = "";
            BuscaTotais = $"{busca.Unidades} unidade(s) vendida(s) · {Dinheiro.Formatar(busca.ValorCentavos)} · {busca.Vendas.Select(v => v.VendaId).Distinct().Count()} venda(s)";
            foreach (var x in busca.Variacoes)
                BuscaVariacoes.Add(new LinhaRanking(x.Tamanho.Length == 0 ? "Sem tamanho" : $"Tamanho {x.Tamanho}", $"{x.Unidades} un. · {Dinheiro.Formatar(x.ValorCentavos)}"));
            foreach (var x in busca.Vendas)
                BuscaVendas.Add(new LinhaVendaBusca($"{x.DataHora:dd/MM/yyyy HH:mm}", $"Venda {x.VendaId}", $"{x.Quantidade} un.", Dinheiro.Formatar(x.ValorCentavos)));
        }
    }

    private static string Maiuscula(string t) => t.Length == 0 ? t : char.ToUpper(t[0], PtBr) + t[1..];

    /// <summary>Salva em CSV o resumo completo do período (e a pesquisa por referência, se houver).</summary>
    [RelayCommand]
    private Task ExportarResumoAsync() => ExecutarAsync(async () =>
    {
        if (_resumo is null) throw new RegraDeNegocioException("O resumo de vendas não está disponível.");
        if (De is not DateTime de || Ate is not DateTime ate)
            throw new RegraDeNegocioException("Escolha as duas datas do período.");
        if (_ultimoResumo is null) await CarregarResumoAsync();
        var r = _ultimoResumo;
        if (r is null || (r.Vendas.Atual == 0 && r.Canceladas == 0))
            throw new RegraDeNegocioException("Não há vendas neste período para exportar o resumo.");

        var caminho = EscolherArquivoParaSalvar($"resumo-vendas-{de:yyyy-MM-dd}_a_{ate:yyyy-MM-dd}.csv");
        if (caminho is null) return;
        ExportadorCsv.Salvar(caminho, ExportadorCsv.ResumoDeVendas(r, _ultimaBusca));
        MostrarSucesso($"Resumo salvo: {caminho}");
    });

    private static Indicador Montar(string titulo, string valor, decimal? variacao) => variacao is decimal v
        ? new Indicador(titulo, valor, $"{(v > 0 ? "▲" : v < 0 ? "▼" : "=")} {Math.Abs(v).ToString("0.#", PtBr)}% sobre o período anterior", v > 0, v < 0)
        : new Indicador(titulo, valor, "sem base de comparação", false, false);

    private static decimal? Variacao(long atual, long anterior) => DesempenhoVendas.Variacao(atual, anterior);

    private static void Preencher<T>(ObservableCollection<T> alvo, IEnumerable<T> itens)
    {
        alvo.Clear();
        foreach (var i in itens) alvo.Add(i);
    }

    private static void Preencher(ObservableCollection<BarraGrafico> alvo, IEnumerable<(string Rotulo, decimal Valor, string Texto)> pontos)
    {
        var lista = pontos.ToList();
        var maior = lista.Count == 0 ? 0 : lista.Max(p => p.Valor);
        alvo.Clear();
        foreach (var p in lista)
            alvo.Add(new BarraGrafico(p.Rotulo, p.Texto, maior > 0 ? (double)(p.Valor / maior) : 0));
    }
}
