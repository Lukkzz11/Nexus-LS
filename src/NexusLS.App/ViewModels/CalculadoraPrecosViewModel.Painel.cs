using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Services;
using static NexusLS.Core.Services.PrecificacaoPro;

namespace NexusLS.App.ViewModels;

/// <summary>
/// Resultados "ao vivo" da calculadora para a tela: números separados (cartões, barra de composição, tabelas)
/// em vez de um bloco de texto. Recalcula a cada tecla; número ainda incompleto só deixa o painel como estava.
/// As contas continuam em <see cref="PrecificacaoPro"/>.
/// </summary>
public partial class CalculadoraPrecosViewModel
{
    // ---- grupos da coluna da esquerda (o total aparece no cabeçalho)
    [ObservableProperty] private string _totalCustoTexto = "R$ 0,00";
    [ObservableProperty] private string _totalVendaTexto = "0%";
    [ObservableProperty] private string _totalFixasTexto = "—";

    // ---- aba Preço
    [ObservableProperty] private bool _precoOk;
    [ObservableProperty] private string _precoErro = "Informe o custo da peça para ver o preço sugerido.";
    [ObservableProperty] private string _precoAvisos = "";
    [ObservableProperty] private string _precoSugeridoTexto = "—";
    [ObservableProperty] private string _precoVarejoArredondadoTexto = "—";
    [ObservableProperty] private string _margemAtacadoPct = "25";
    [ObservableProperty] private string _precoAtacadoTexto = "—";
    [ObservableProperty] private string _precoAtacadoArredondadoTexto = "—";
    [ObservableProperty] private string _detalhePrecoTexto = "—";
    [ObservableProperty] private string _detalheImpostoLabel = "− Imposto (0%)";
    [ObservableProperty] private string _detalheImpostoTexto = "R$ 0,00";
    [ObservableProperty] private string _detalheCartaoLabel = "− Taxa do cartão (0%)";
    [ObservableProperty] private string _detalheCartaoTexto = "R$ 0,00";
    [ObservableProperty] private string _detalheOutrasTexto = "R$ 0,00";
    [ObservableProperty] private bool _temDetalheOutras;
    [ObservableProperty] private string _detalheCustoTexto = "R$ 0,00";
    [ObservableProperty] private string _detalheSobraTexto = "R$ 0,00";
    [ObservableProperty] private string _lucroResumoTexto = "";
    [ObservableProperty] private string _lucroPecaTexto = "—";
    [ObservableProperty] private string _margemRealTexto = "—";
    [ObservableProperty] private string _markupTexto = "—";
    [ObservableProperty] private string _precoMinimoTexto = "—";
    [ObservableProperty] private string _textoUsarPreco = "Usar no produto";
    [ObservableProperty] private GridLength _barraCusto = new(1, GridUnitType.Star);
    [ObservableProperty] private GridLength _barraVenda = new(0, GridUnitType.Star);
    [ObservableProperty] private GridLength _barraFixas = new(0, GridUnitType.Star);
    [ObservableProperty] private GridLength _barraLucro = new(0, GridUnitType.Star);
    [ObservableProperty] private string _legCusto = "";
    [ObservableProperty] private string _legVenda = "";
    [ObservableProperty] private string _legFixas = "";
    [ObservableProperty] private string _legLucro = "";

    // ---- comparação com o preço atual do produto
    [ObservableProperty] private long? _precoAtualCentavos;
    [ObservableProperty] private bool _temComparacao;
    [ObservableProperty] private string _compPrecoTexto = "";
    [ObservableProperty] private string _compLucroTexto = "";
    [ObservableProperty] private string _compMargemTexto = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemAvisoPrecoAtual))] private string _avisoPrecoAtual = "";
    public bool TemAvisoPrecoAtual => AvisoPrecoAtual.Length > 0;

    // ---- aba Promoção
    [ObservableProperty] private bool _promoOk;
    [ObservableProperty] private string _promoErro = "Informe o preço normal e o desconto.";
    [ObservableProperty] private string _promoPrecoTexto = "—";
    [ObservableProperty] private string _promoDescontoTexto = "";
    [ObservableProperty] private string _promoLucroTexto = "";
    [ObservableProperty] private string _promoMargemTexto = "";
    [ObservableProperty] private string _promoVendaExtraTexto = "";
    [ObservableProperty] private string _promoAlertas = "";

    // ---- aba Quantidades
    [ObservableProperty] private string _qtdLucroPecaTexto = "—";
    [ObservableProperty] private string _qtdMetaTexto = "";
    [ObservableProperty] private string _qtdEquilibrioTexto = "";
    public ObservableCollection<LinhaQuantidadeTela> LinhasQuantidade { get; } = new();

    // ---- aba Formas de pagamento (linhas editáveis; espelham o texto FormasPagamento, que é o que fica guardado)
    public ObservableCollection<FormaPagamentoTela> Formas { get; } = new();
    [ObservableProperty] private string _pagamentosAviso = "";

    // ---- aba Custo de lote (linhas editáveis; espelham ItensLote e DespesasLote)
    public ObservableCollection<ItemLoteTela> ItensDoLote { get; } = new();
    public ObservableCollection<DespesaLoteTela> DespesasDoLote { get; } = new();
    [ObservableProperty] private string _loteTotalTexto = "";
    [ObservableProperty] private string _loteDespesasTexto = "";

    /// <summary>Margem como número, para o controle deslizante (o campo texto continua sendo a fonte).</summary>
    public double MargemSlider
    {
        get { try { return (double)Math.Clamp(Num(MargemPct), 0, 90); } catch (RegraDeNegocioException) { return 0; } }
        set { var v = Math.Round(value); if (Math.Abs(value - MargemSlider) >= 0.5) MargemPct = v.ToString("0", PtBr); }
    }

    private bool _sincronizando;

    private static readonly HashSet<string> CamposDaPromocao = new()
    { nameof(PrecoOriginal), nameof(Desconto), nameof(DescontoEmReais), nameof(PrecoMinimo), nameof(MargemMinima) };

    private static readonly HashSet<string> CamposDasQuantidades = new() { nameof(PrecoQuantidades), nameof(Quantidades), nameof(MetaLucro) };

    /// <summary>Chamado a cada mudança de campo: atualiza só o que depende dele.</summary>
    private void AoMudarCampo(string nome)
    {
        if (_sincronizando) return;
        var doPreco = CamposDoPreco.Contains(nome) || nome == nameof(MargemAtacadoPct);
        if (nome == nameof(MargemPct)) OnPropertyChanged(nameof(MargemSlider));
        if (doPreco || nome == nameof(PrecoAtualCentavos)) AtualizarPreco();
        if (doPreco || CamposDaPromocao.Contains(nome)) AtualizarPromocao();
        if (doPreco || CamposDasQuantidades.Contains(nome)) AtualizarQuantidades();
        if (doPreco || nome == nameof(PrecoPagamento)) AtualizarPagamentos();
        if (nome == nameof(FormasPagamento)) { CarregarFormas(); AtualizarPagamentos(); }
        if (nome is nameof(ItensLote) or nameof(DespesasLote)) { CarregarLote(); AtualizarLote(); }
    }

    private void IniciarPainel()
    {
        CarregarFormas();
        CarregarLote();
        AtualizarPreco();
        AtualizarPromocao();
        AtualizarQuantidades();
        AtualizarPagamentos();
        AtualizarLote();
    }

    private static string Pct(decimal parte, decimal todo) => todo <= 0 ? "0%" : P(Math.Round(parte * 100m / todo, 0));

    // ================= Preço =================

    private void AtualizarPreco()
    {
        Parametros p;
        try { p = MontarParametros(comMargem: true); }
        catch (RegraDeNegocioException) { return; }

        var (_, _, custoTotal) = CustoAquisicao(p);
        TotalCustoTexto = R(custoTotal);
        var pctVenda = p.ImpostosPct + p.ComissaoPct + p.OutrasVariaveisPct + p.TaxaPagamentoPct;
        TotalVendaTexto = P(pctVenda) + (p.OutrasVariaveisCentavos > 0 ? " + " + R(p.OutrasVariaveisCentavos) : "");
        var rateio = RateioFixoPorPeca(p);
        TotalFixasTexto = p.FixasPct > 0 || rateio > 0
            ? string.Join(" + ", new[] { p.FixasPct > 0 ? P(p.FixasPct) : null, rateio > 0 ? R(rateio) + "/peça" : null }.Where(x => x is not null))
            : "—";

        if (string.IsNullOrWhiteSpace(CustoCompra))
        {
            LimparPreco("Informe o custo da peça para ver o preço sugerido.");
            return;
        }

        var s = Precificar(p, TerminarEm90);
        if (!s.Ok)
        {
            LimparPreco(string.Join("\n", s.Erros));
            return;
        }

        var a = s.Analise!;
        _precoCalculado = a.PrecoCentavos;
        PrecoOk = true;
        PrecoErro = "";
        PrecoAvisos = string.Join("\n", s.Avisos);
        PrecoSugeridoTexto = R(a.PrecoCentavos);
        var arredV = ArredondarPara90(a.PrecoCentavos);
        PrecoVarejoArredondadoTexto = $"arredondado: {R(arredV)}";

        // Atacado (margem própria, igual à web)
        try
        {
            var mAtac = Math.Clamp(Num(MargemAtacadoPct), 0m, 95m);
            var sAtac = Precificar(p with { MargemPct = mAtac }, false);
            if (sAtac.Ok && sAtac.Analise is { } aa)
            {
                PrecoAtacadoTexto = R(aa.PrecoCentavos);
                PrecoAtacadoArredondadoTexto = $"arredondado: {R(ArredondarPara90(aa.PrecoCentavos))}";
            }
            else
            {
                PrecoAtacadoTexto = "—";
                PrecoAtacadoArredondadoTexto = "";
            }
        }
        catch (RegraDeNegocioException)
        {
            PrecoAtacadoTexto = "—";
            PrecoAtacadoArredondadoTexto = "";
        }

        // Como fica uma venda no varejo (igual à web)
        var impCent = (long)Math.Round(a.PrecoCentavos * p.ImpostosPct / 100m, MidpointRounding.AwayFromZero);
        var cartCent = (long)Math.Round(a.PrecoCentavos * p.TaxaPagamentoPct / 100m, MidpointRounding.AwayFromZero);
        var outrasCent = a.VariaveisCentavos - impCent - cartCent + a.FixasCentavos;
        DetalhePrecoTexto = R(a.PrecoCentavos);
        DetalheImpostoLabel = $"− Imposto ({P(p.ImpostosPct)})";
        DetalheImpostoTexto = R(impCent);
        DetalheCartaoLabel = $"− Taxa do cartão ({P(p.TaxaPagamentoPct)})";
        DetalheCartaoTexto = R(cartCent);
        TemDetalheOutras = outrasCent > 0;
        DetalheOutrasTexto = R(Math.Max(0, outrasCent));
        DetalheCustoTexto = R(a.CustoAquisicaoCentavos);
        DetalheSobraTexto = R(a.LucroCentavos);

        LucroResumoTexto = $"Lucro de {R(a.LucroCentavos)} por peça ({P(a.MargemPct)})";
        LucroPecaTexto = R(a.LucroCentavos);
        MargemRealTexto = P(a.MargemPct);
        MarkupTexto = a.MarkupPct is decimal m ? P(m) : "—";
        TextoUsarPreco = $"Usar {R(a.PrecoCentavos)} no produto";

        long? eq = PrecoDeEquilibrio(MontarParametros());
        PrecoMinimoTexto = eq is long e ? R(e) : "—";

        // barra "para onde vai cada real do preço"
        decimal preco = Math.Max(1, a.PrecoCentavos), lucro = Math.Max(0, a.LucroCentavos);
        BarraCusto = new GridLength(a.CustoAquisicaoCentavos, GridUnitType.Star);
        BarraVenda = new GridLength(a.VariaveisCentavos, GridUnitType.Star);
        BarraFixas = new GridLength(a.FixasCentavos, GridUnitType.Star);
        BarraLucro = new GridLength((double)lucro, GridUnitType.Star);
        LegCusto = $"Custo da peça {R(a.CustoAquisicaoCentavos)} · {Pct(a.CustoAquisicaoCentavos, preco)}";
        LegVenda = $"Despesas na venda {R(a.VariaveisCentavos)} · {Pct(a.VariaveisCentavos, preco)}";
        LegFixas = $"Despesas fixas {R(a.FixasCentavos)} · {Pct(a.FixasCentavos, preco)}";
        LegLucro = $"Lucro {R(a.LucroCentavos)} · {Pct(lucro, preco)}";

        // comparação com o preço que o produto tem hoje
        if (PrecoAtualCentavos is long atual && atual > 0)
        {
            var antes = Analisar(atual, p);
            TemComparacao = true;
            CompPrecoTexto = $"{R(atual)} → {R(a.PrecoCentavos)}";
            CompLucroTexto = $"{R(antes.LucroCentavos)} → {R(a.LucroCentavos)}";
            CompMargemTexto = $"{P(antes.MargemPct)} → {P(a.MargemPct)}";
            AvisoPrecoAtual = eq is long min && atual < min
                ? $"O preço atual ({R(atual)}) está abaixo do mínimo ({R(min)}): cada peça vendida hoje dá prejuízo."
                : "";
        }
        else
        {
            TemComparacao = false;
            AvisoPrecoAtual = "";
        }
    }

    private static long ArredondarPara90(long centavos)
    {
        if (centavos <= 0) return 0;
        var reais = (long)Math.Ceiling(centavos / 100m);
        return Math.Max(90, reais * 100 - 10);
    }

    private void LimparPreco(string erro)
    {
        _precoCalculado = null;
        PrecoOk = false;
        PrecoErro = erro;
        PrecoAvisos = "";
        PrecoSugeridoTexto = LucroPecaTexto = MargemRealTexto = MarkupTexto = PrecoMinimoTexto = PrecoAtacadoTexto = "—";
        PrecoVarejoArredondadoTexto = PrecoAtacadoArredondadoTexto = "";
        LucroResumoTexto = "";
        TextoUsarPreco = "Usar no produto";
        TemComparacao = false;
        AvisoPrecoAtual = "";
    }

    // ================= Promoção =================

    private void AtualizarPromocao()
    {
        if (string.IsNullOrWhiteSpace(PrecoOriginal) || string.IsNullOrWhiteSpace(Desconto))
        {
            PromoOk = false;
            PromoErro = "Informe o preço normal e o desconto.";
            return;
        }
        try
        {
            var valor = Num(Desconto);
            var r = SimularPromocao(Centavos(PrecoOriginal), DescontoEmReais, DescontoEmReais ? valor * 100m : valor, MontarParametros(),
                Centavos(PrecoMinimo), Num(MargemMinima));
            if (!r.Ok)
            {
                PromoOk = false;
                PromoErro = r.Erro ?? "";
                return;
            }
            PromoOk = true;
            PromoErro = "";
            PromoPrecoTexto = R(r.PrecoPromocionalCentavos);
            PromoDescontoTexto = $"Desconto de {R(r.DescontoCentavos)} ({P(r.DescontoPct)})";
            PromoLucroTexto = $"{R(r.Antes!.LucroCentavos)} → {R(r.Depois!.LucroCentavos)}";
            PromoMargemTexto = $"{P(r.Antes.MargemPct)} → {P(r.Depois.MargemPct)}";
            PromoVendaExtraTexto = r.VendaExtraNecessariaPct is decimal x
                ? $"Para ganhar o mesmo, precisa vender {P(x)} mais peças." : "";
            PromoAlertas = string.Join("\n", r.Alertas.Select(a => a.Texto));
        }
        catch (RegraDeNegocioException) { }
    }

    // ================= Quantidades =================

    private void AtualizarQuantidades()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(PrecoQuantidades)) { LinhasQuantidade.Clear(); QtdLucroPecaTexto = "—"; QtdMetaTexto = QtdEquilibrioTexto = ""; return; }
            var qtds = Quantidades.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(q => (int)Math.Floor(Num(q))).Where(q => q > 0).ToList();
            var r = SimularQuantidades(Centavos(PrecoQuantidades), MontarParametros(), qtds, Centavos(MetaLucro));
            QtdLucroPecaTexto = R(r.LucroPorPecaCentavos);
            QtdMetaTexto = r.MetaImpossivel ? "Neste preço não dá: o lucro por peça não é positivo."
                : r.QuantidadeParaMeta is long q ? $"{q} peça(s)" : "";
            QtdEquilibrioTexto = r.EquilibrioMensalPecas is long e ? $"{e} peça(s) por mês pagam as despesas fixas" : "Sem despesas fixas por mês informadas";
            LinhasQuantidade.Clear();
            foreach (var l in r.Linhas)
                LinhasQuantidade.Add(new LinhaQuantidadeTela(l.Quantidade.ToString(PtBr), R(l.FaturamentoCentavos), R(l.CustoMercadoriasCentavos),
                    R(l.VariaveisCentavos + l.FixasCentavos), R(l.LucroCentavos), l.LucroCentavos < 0));
        }
        catch (RegraDeNegocioException) { }
    }

    // ================= Formas de pagamento =================

    private void CarregarFormas()
    {
        foreach (var f in Formas) f.PropertyChanged -= FormaMudou;
        Formas.Clear();
        foreach (var linha in FormasPagamento.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var partes = linha.Split(';');
            var f = new FormaPagamentoTela { Rotulo = partes[0].Trim(), Taxa = partes.Length > 1 ? partes[1].Trim() : "" };
            f.PropertyChanged += FormaMudou;
            Formas.Add(f);
        }
    }

    private void FormaMudou(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(FormaPagamentoTela.Rotulo) or nameof(FormaPagamentoTela.Taxa))) return;
        SalvarFormasNoTexto();
        AtualizarPagamentos();
    }

    private void SalvarFormasNoTexto()
    {
        _sincronizando = true;
        try { FormasPagamento = string.Join("\n", Formas.Select(f => $"{f.Rotulo}; {f.Taxa}".TrimEnd())); }
        finally { _sincronizando = false; }
    }

    [RelayCommand]
    private void AdicionarForma()
    {
        var f = new FormaPagamentoTela { Rotulo = "Nova forma", Taxa = "" };
        f.PropertyChanged += FormaMudou;
        Formas.Add(f);
        SalvarFormasNoTexto();
        AtualizarPagamentos();
    }

    [RelayCommand]
    private void RemoverForma(FormaPagamentoTela? f)
    {
        if (f is null) return;
        f.PropertyChanged -= FormaMudou;
        Formas.Remove(f);
        SalvarFormasNoTexto();
        AtualizarPagamentos();
    }

    private void AtualizarPagamentos()
    {
        var preco = 0L;
        try { preco = Centavos(PrecoPagamento); } catch (RegraDeNegocioException) { return; }
        Parametros p;
        try { p = MontarParametros(); } catch (RegraDeNegocioException) { return; }
        var maior = 1L;
        var resultados = new List<(FormaPagamentoTela F, LinhaPagamento? L)>();
        foreach (var f in Formas)
        {
            decimal? taxa;
            try { taxa = Numero(f.Taxa); } catch (RegraDeNegocioException) { resultados.Add((f, null)); continue; }
            var l = preco > 0 ? PrecificacaoPro.CompararPagamentos(preco, p, new[] { new CenarioPagamento(f.Rotulo, taxa) })[0] : null;
            if (l is not null) maior = Math.Max(maior, Math.Abs(l.LucroCentavos));
            resultados.Add((f, l));
        }
        foreach (var (f, l) in resultados)
        {
            f.Recebe = l is null ? "—" : R(l.RecebidoCentavos);
            f.Lucro = l is null ? "—" : R(l.LucroCentavos);
            f.Margem = l is null ? "" : P(l.MargemPct);
            f.Negativo = l is not null && l.LucroCentavos < 0;
            f.Barra = l is null ? 0 : Math.Max(0, (double)l.LucroCentavos / maior);
        }
        PagamentosAviso = preco <= 0 ? "Informe o preço de venda para comparar."
            : Formas.Any(f => string.IsNullOrWhiteSpace(f.Taxa)) ? "Formas sem taxa contam como 0%. O recebido não considera prazo nem antecipação."
            : "O recebido é o preço menos a taxa; não considera prazo de recebimento nem antecipação.";
    }

    // ================= Custo de lote =================

    private void CarregarLote()
    {
        foreach (var i in ItensDoLote) i.PropertyChanged -= LoteMudou;
        foreach (var d in DespesasDoLote) d.PropertyChanged -= LoteMudou;
        ItensDoLote.Clear();
        DespesasDoLote.Clear();
        foreach (var linha in ItensLote.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = linha.Split(';');
            var i = new ItemLoteTela { Nome = p[0].Trim(), Quantidade = p.Length > 1 ? p[1].Trim() : "", Custo = p.Length > 2 ? p[2].Trim() : "" };
            i.PropertyChanged += LoteMudou;
            ItensDoLote.Add(i);
        }
        foreach (var linha in DespesasLote.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = linha.Split(';');
            var d = new DespesaLoteTela
            {
                Nome = p[0].Trim(), Valor = p.Length > 1 ? p[1].Trim() : "",
                PorQuantidade = p.Length > 2 && p[2].Trim().StartsWith("q", StringComparison.OrdinalIgnoreCase)
            };
            d.PropertyChanged += LoteMudou;
            DespesasDoLote.Add(d);
        }
    }

    private void LoteMudou(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ItemLoteTela.Resultado)) return;
        SalvarLoteNoTexto();
        AtualizarLote();
    }

    private void SalvarLoteNoTexto()
    {
        _sincronizando = true;
        try
        {
            ItensLote = string.Join("\n", ItensDoLote.Select(i => $"{i.Nome}; {i.Quantidade}; {i.Custo}"));
            DespesasLote = string.Join("\n", DespesasDoLote.Select(d => $"{d.Nome}; {d.Valor}; {(d.PorQuantidade ? "quantidade" : "proporcional")}"));
        }
        finally { _sincronizando = false; }
    }

    [RelayCommand]
    private void AdicionarItemLote()
    {
        var i = new ItemLoteTela { Nome = $"Item {ItensDoLote.Count + 1}" };
        i.PropertyChanged += LoteMudou;
        ItensDoLote.Add(i);
        SalvarLoteNoTexto();
    }

    [RelayCommand]
    private void RemoverItemLote(ItemLoteTela? i)
    {
        if (i is null) return;
        i.PropertyChanged -= LoteMudou;
        ItensDoLote.Remove(i);
        SalvarLoteNoTexto();
        AtualizarLote();
    }

    [RelayCommand]
    private void AdicionarDespesaLote()
    {
        var d = new DespesaLoteTela { Nome = "Despesa" };
        d.PropertyChanged += LoteMudou;
        DespesasDoLote.Add(d);
        SalvarLoteNoTexto();
    }

    [RelayCommand]
    private void RemoverDespesaLote(DespesaLoteTela? d)
    {
        if (d is null) return;
        d.PropertyChanged -= LoteMudou;
        DespesasDoLote.Remove(d);
        SalvarLoteNoTexto();
        AtualizarLote();
    }

    private void AtualizarLote()
    {
        foreach (var i in ItensDoLote) i.Resultado = "";
        LoteTotalTexto = LoteDespesasTexto = "";
        try
        {
            var validos = ItensDoLote.Where(i => !string.IsNullOrWhiteSpace(i.Quantidade) && !string.IsNullOrWhiteSpace(i.Custo)).ToList();
            if (validos.Count == 0) return;
            var itens = validos.Select(i => new ItemLote(i.Nome, (int)Math.Floor(Num(i.Quantidade)), Centavos(i.Custo))).ToList();
            var despesas = DespesasDoLote.Where(d => !string.IsNullOrWhiteSpace(d.Valor))
                .Select(d => new DespesaLote(d.Nome, Centavos(d.Valor), d.PorQuantidade)).ToList();
            var r = RatearLote(itens, despesas);
            for (var k = 0; k < validos.Count && k < r.Itens.Count; k++)
            {
                var x = r.Itens[k];
                validos[k].Resultado = $"{R(x.CustoComRateioCentavos)} por peça (+{R(x.RateioUnitarioCentavos)})";
            }
            LoteDespesasTexto = R(r.TotalDespesasCentavos);
            LoteTotalTexto = R(r.TotalLoteCentavos);
        }
        catch (RegraDeNegocioException) { }
    }
}

public sealed record LinhaQuantidadeTela(string Quantidade, string Faturamento, string Custo, string Despesas, string Lucro, bool Negativo);

public partial class FormaPagamentoTela : ObservableObject
{
    [ObservableProperty] private string _rotulo = "";
    [ObservableProperty] private string _taxa = "";
    [ObservableProperty] private string _recebe = "—";
    [ObservableProperty] private string _lucro = "—";
    [ObservableProperty] private string _margem = "";
    [ObservableProperty] private bool _negativo;
    [ObservableProperty] private double _barra;
}

public partial class ItemLoteTela : ObservableObject
{
    [ObservableProperty] private string _nome = "";
    [ObservableProperty] private string _quantidade = "";
    [ObservableProperty] private string _custo = "";
    [ObservableProperty] private string _resultado = "";
}

public partial class DespesaLoteTela : ObservableObject
{
    [ObservableProperty] private string _nome = "";
    [ObservableProperty] private string _valor = "";
    [ObservableProperty] private bool _porQuantidade;
}
