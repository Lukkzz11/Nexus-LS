using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Uma barra de gráfico: nome, texto do valor e a largura em % (0 a 100).</summary>
public record BarraEstoque(string Rotulo, string Valor, double Percentual, bool Alerta = false);

/// <summary>Linha de movimentações já desenhada: caminhos (Path) das entradas e das saídas, numa área de 300 x 100.</summary>
public sealed record LinhaMovimentacao(string CaminhoEntradas, string CaminhoSaidas, string Escala, string PrimeiroRotulo, string UltimoRotulo,
    int TotalEntradas, int TotalSaidas, bool Vazia);

/// <summary>Uma coluna do "Entradas x saídas" da web: "10/11 ent." (cinza) ou "10/11 saí." (azul).</summary>
public sealed record ColunaEstoque(string Rotulo, double Fracao, string Dica, bool Entrada);

/// <summary>Uma linha da tabela "Estoque por categoria" (peças, custo e venda sem centavos).</summary>
public sealed record LinhaCategoriaEstoque(string Categoria, int Pecas, string Custo, string Venda);

/// <summary>Um produto do "Estoque baixo ou esgotado": o trilho mostra o estoque como parte do mínimo.</summary>
public sealed record LinhaEstoqueBaixo(string Nome, string Referencia, int Estoque, int Minimo, double Fracao)
{
    public bool Esgotado => Estoque <= 0;
    public bool TemReferencia => Referencia.Length > 0;
    public System.Windows.GridLength Cheia => new(Fracao, System.Windows.GridUnitType.Star);
    public System.Windows.GridLength Vazia => new(1 - Fracao, System.Windows.GridUnitType.Star);
}

/// <summary>
/// Resumo do estoque no layout da web aprovada: faixa de 5 números, entradas x saídas das últimas 4 semanas, o que mais
/// sai (7 dias, 30 dias ou este mês), participação por categoria, estoque normal x sobras, peças por tamanho, tabela por
/// categoria, estoque baixo ou esgotado e os produtos com mais valor e mais peças.
/// </summary>
public partial class ResumoEstoqueViewModel : ViewModelBase
{
    public const double LarguraLinha = 300, AlturaLinha = 100;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly LinhaMovimentacao LinhaVazia = new("", "", "", "", "", 0, 0, true);

    private readonly ProdutoService _produtos;
    private readonly RelatorioService _relatorio;
    private readonly EstoqueService? _estoque;
    private readonly Func<DateTime> _hoje;
    private int _versao;

    public ResumoEstoqueViewModel(ProdutoService produtos, RelatorioService relatorio, Func<DateTime>? hoje = null, EstoqueService? estoque = null)
    {
        _produtos = produtos;
        _relatorio = relatorio;
        _estoque = estoque;
        _hoje = hoje ?? (() => DateTime.Today);
        _ = CarregarTelaAsync(CarregarAsync);
    }

    /// <summary>"Ver estoque da loja" (o MainViewModel abre a tela).</summary>
    public Action? AbrirEstoque { get; set; }
    /// <summary>"ver quais": abre o Estoque da loja só com os abaixo do mínimo.</summary>
    public Action? VerAbaixoDoMinimo { get; set; }

    [RelayCommand] private void IrParaEstoque() => AbrirEstoque?.Invoke();
    [RelayCommand] private void VerBaixos() => VerAbaixoDoMinimo?.Invoke();

    public ObservableCollection<ColunaEstoque> EntradasSaidas { get; } = new();
    public ObservableCollection<BarraWeb> MaisSaem { get; } = new();
    public ObservableCollection<FatiaDesenhada> PizzaCategorias { get; } = new();
    public ObservableCollection<FatiaDesenhada> PizzaSobras { get; } = new();
    public ObservableCollection<ColunaWeb> PorTamanho { get; } = new();
    public ObservableCollection<LinhaCategoriaEstoque> PorCategoria { get; } = new();
    public ObservableCollection<LinhaEstoqueBaixo> EstoqueBaixo { get; } = new();
    public ObservableCollection<BarraWeb> MaioresValores { get; } = new();
    public ObservableCollection<BarraWeb> MaioresEstoques { get; } = new();

    [ObservableProperty] private string _produtosAtivos = "0";
    [ObservableProperty] private string _pecasEmEstoque = "0";
    [ObservableProperty] private string _valorCusto = "R$ 0";
    [ObservableProperty] private string _valorVenda = "R$ 0";
    [ObservableProperty] private string _lucroPotencial = "R$ 0";
    [ObservableProperty] private string _margemTexto = "0% sobre a venda";
    [ObservableProperty] private string _qtdAbaixoMinimo = "0";
    [ObservableProperty] private bool _temAbaixoMinimo;
    [ObservableProperty] private string _qtdBaixo = "0";
    [ObservableProperty] private string _qtdEsgotado = "0";
    [ObservableProperty] private string _periodoTexto = "";
    [ObservableProperty] private int _dias = 30;
    [ObservableProperty] private LinhaMovimentacao _movimentacoes = LinhaVazia;

    // Período do "O que mais sai": 7 dias, 30 dias ou este mês (como os segmentos da web).
    [ObservableProperty] private bool _periodoSete;
    [ObservableProperty] private bool _periodoTrinta = true;
    [ObservableProperty] private bool _periodoMes;

    partial void OnPeriodoSeteChanged(bool value) { if (value) { PeriodoTrinta = false; PeriodoMes = false; Dias = 7; } }
    partial void OnPeriodoTrintaChanged(bool value) { if (value) { PeriodoSete = false; PeriodoMes = false; Dias = 30; } }
    partial void OnPeriodoMesChanged(bool value) { if (value) { PeriodoSete = false; PeriodoTrinta = false; Dias = _hoje().Day; } }

    partial void OnDiasChanged(int value) => _ = CarregarAsync();

    public IReadOnlyList<int> OpcoesDias { get; } = new[] { 7, 15, 30, 60, 90 };

    public bool SemMaisSaem => MaisSaem.Count == 0;
    public bool SemBaixos => EstoqueBaixo.Count == 0;
    public bool SemEntradasSaidas => EntradasSaidas.All(c => c.Fracao <= 0);

    /// <summary>Dinheiro sem centavos, como a web ("R$ 4.069").</summary>
    public static string Curto(long centavos) => "R$ " + Math.Round(centavos / 100m, MidpointRounding.AwayFromZero).ToString("N0", PtBr);

    [RelayCommand]
    private Task CarregarAsync() => ExecutarAsync(async () =>
    {
        var versao = ++_versao;
        var produtos = (await _produtos.ListarComTamanhosAsync(incluirInativos: false)).ToList();
        var controlados = produtos.Where(p => p.Ativo && !p.VenderSemBaixa).ToList();

        var t = ResumoEstoqueCalculo.Totais(produtos);
        ProdutosAtivos = t.ProdutosAtivos.ToString();
        PecasEmEstoque = t.Pecas.ToString("N0", PtBr);
        ValorCusto = Curto(t.CustoCentavos);
        ValorVenda = Curto(t.VendaCentavos);
        LucroPotencial = Curto(t.LucroPotencialCentavos);
        MargemTexto = $"{(t.VendaCentavos > 0 ? Math.Round(100.0 * t.LucroPotencialCentavos / t.VendaCentavos) : 0):0}% sobre a venda";

        // Abaixo do mínimo, como a web: estoque menor que o mínimo (esgotado ou baixo).
        var baixos = controlados.Where(p => p.EstoqueAtual < p.EstoqueMinimo).OrderBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        QtdAbaixoMinimo = baixos.Count.ToString();
        TemAbaixoMinimo = baixos.Count > 0;
        QtdBaixo = baixos.Count(p => p.EstoqueAtual > 0).ToString();
        QtdEsgotado = baixos.Count(p => p.EstoqueAtual <= 0).ToString();
        Preencher(EstoqueBaixo, baixos.Select(p => new LinhaEstoqueBaixo(p.Nome, p.Referencia?.Trim() ?? "", Math.Max(0, p.EstoqueAtual), p.EstoqueMinimo,
            Math.Clamp((double)Math.Max(0, p.EstoqueAtual) / p.EstoqueMinimo, 0.03, 1))));
        OnPropertyChanged(nameof(SemBaixos));

        var categorias = ResumoEstoqueCalculo.PorCategoria(produtos);
        Preencher(PorCategoria, categorias.OrderByDescending(c => c.CustoCentavos).ThenBy(c => c.Categoria, StringComparer.CurrentCultureIgnoreCase)
            .Select(c => new LinhaCategoriaEstoque(c.Categoria, c.Pecas, Curto(c.CustoCentavos), Curto(c.VendaCentavos))));
        Preencher(PizzaCategorias, PizzaGrafico.Desenhar(Participacao.Fatias(categorias.Select(c => (c.Categoria, c.CustoCentavos)))));

        var partes = ResumoEstoqueCalculo.SobrasXNormal(produtos);
        Preencher(PizzaSobras, PizzaGrafico.Desenhar(Participacao.Fatias(new[]
            {
                ("Estoque normal", partes.CustoNormalCentavos), ("Sobras da loja", partes.CustoSobrasCentavos)
            }))
            .Select(f => f with { ChaveCor = f.Rotulo == "Estoque normal" ? "CorSerie1" : "CorSerie3" }));

        var tamanhos = ResumoEstoqueCalculo.PorTamanho(produtos);
        var maiorTamanho = Math.Max(1, tamanhos.Select(x => x.Pecas).DefaultIfEmpty(0).Max());
        Preencher(PorTamanho, tamanhos.Select(x => new ColunaWeb(x.Tamanho, (double)x.Pecas / maiorTamanho, $"{x.Tamanho}: {x.Pecas:N0} peça(s)")));

        var valores = ResumoEstoqueCalculo.MaioresPorValor(produtos, 6);
        var maiorValor = Math.Max(1, valores.Select(v => v.CustoCentavos).DefaultIfEmpty(0).Max());
        Preencher(MaioresValores, valores.Select(v => new BarraWeb(v.Nome, Curto(v.CustoCentavos), "", (double)v.CustoCentavos / maiorValor)));

        var porPecas = controlados.Where(p => p.EstoqueAtual > 0).OrderByDescending(p => p.EstoqueAtual)
            .ThenBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase).Take(6).ToList();
        var maiorPecas = Math.Max(1, porPecas.Select(p => p.EstoqueAtual).DefaultIfEmpty(0).Max());
        Preencher(MaioresEstoques, porPecas.Select(p => new BarraWeb(p.Nome, $"{p.EstoqueAtual} pç", "", (double)p.EstoqueAtual / maiorPecas)));

        // O que mais sai no período escolhido.
        var ate = _hoje().Date;
        var de = ate.AddDays(-(Math.Max(1, Dias) - 1));
        PeriodoTexto = $"{de:dd/MM} a {ate:dd/MM}";
        var vendidos = await _relatorio.MaisVendidosAsync(de, ate, porTamanho: false, limite: 6);
        if (versao != _versao) return;
        var estoquePorId = produtos.ToDictionary(p => p.Id, p => p.EstoqueAtual);
        var maiorVendido = Math.Max(1, vendidos.Select(v => v.Quantidade).DefaultIfEmpty(0).Max());
        Preencher(MaisSaem, vendidos.Select(v => new BarraWeb(v.Nome, $"{v.Quantidade} pç",
            estoquePorId.TryGetValue(v.ProdutoId, out var e) ? $"{e} em estoque" : "", (double)v.Quantidade / maiorVendido)));
        OnPropertyChanged(nameof(SemMaisSaem));

        // Entradas x saídas das últimas 4 semanas: entradas são os movimentos que somaram estoque (compras, fábrica,
        // ajustes); saídas são as peças vendidas (sem as canceladas).
        var semanas = new List<(DateTime Ini, DateTime Fim, int Ent, int Sai)>();
        var movs = _estoque is null ? new List<MovimentacaoEstoque>() : await _estoque.ListarMovimentacoesPeriodoAsync(ate.AddDays(-27), ate);
        for (var i = 0; i < 4; i++)
        {
            var fim = ate.AddDays(-7 * (3 - i));
            var ini = fim.AddDays(-6);
            var ent = movs.Where(m => m.Quantidade > 0 && m.DataHora.Date >= ini && m.DataHora.Date <= fim && !EhVenda(m)).Sum(m => m.Quantidade);
            var sai = (await _relatorio.MaisVendidosAsync(ini, fim, porTamanho: false, limite: int.MaxValue)).Sum(v => v.Quantidade);
            semanas.Add((ini, fim, ent, sai));
        }
        if (versao != _versao) return;
        var maiorSemana = Math.Max(1, semanas.Max(s => Math.Max(s.Ent, s.Sai)));
        EntradasSaidas.Clear();
        foreach (var s in semanas)
        {
            EntradasSaidas.Add(new ColunaEstoque($"{s.Ini:dd/MM} ent.", (double)s.Ent / maiorSemana, $"{s.Ini:dd/MM} a {s.Fim:dd/MM}: {s.Ent} peça(s) entraram", true));
            EntradasSaidas.Add(new ColunaEstoque($"{s.Ini:dd/MM} saí.", (double)s.Sai / maiorSemana, $"{s.Ini:dd/MM} a {s.Fim:dd/MM}: {s.Sai} peça(s) vendidas", false));
        }
        OnPropertyChanged(nameof(SemEntradasSaidas));

        Movimentacoes = DesenharLinha(ResumoEstoqueCalculo.Movimentacoes(movs, ate.AddDays(-27), ate));
    });

    /// <summary>Devolução de venda cancelada também soma estoque, mas não é entrada de mercadoria.</summary>
    private static bool EhVenda(MovimentacaoEstoque m) => m.VendaId is not null;

    /// <summary>Largura da barra em % (mínimo 2 para sempre aparecer um tracinho).</summary>
    public static double Escala(long valor, long maior) => maior <= 0 ? 2 : Math.Max(2, 100.0 * Math.Max(0, valor) / maior);

    /// <summary>Converte os pontos em dois caminhos (entradas e saídas) numa área de 300 x 100, com a mesma escala nos dois.</summary>
    public static LinhaMovimentacao DesenharLinha(IReadOnlyList<PontoMovimentacao> pontos)
    {
        var entradas = pontos.Sum(p => p.Entradas);
        var saidas = pontos.Sum(p => p.Saidas);
        if (pontos.Count == 0 || (entradas == 0 && saidas == 0)) return LinhaVazia;

        var maior = Math.Max(1, pontos.Max(p => Math.Max(p.Entradas, p.Saidas)));
        static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        string Caminho(Func<PontoMovimentacao, int> valor)
        {
            var partes = new List<string>();
            for (var i = 0; i < pontos.Count; i++)
            {
                var x = pontos.Count == 1 ? LarguraLinha / 2 : LarguraLinha * i / (pontos.Count - 1);
                var y = AlturaLinha - AlturaLinha * valor(pontos[i]) / maior;
                partes.Add($"{(i == 0 ? "M" : "L")} {N(x)},{N(y)}");
            }
            if (pontos.Count == 1) partes.Add($"L {N(LarguraLinha / 2 + 0.01)},{N(AlturaLinha - AlturaLinha * valor(pontos[0]) / maior)}");
            return string.Join(" ", partes);
        }
        return new LinhaMovimentacao(Caminho(p => p.Entradas), Caminho(p => p.Saidas), $"Escala até {maior:N0} peça(s)",
            pontos[0].Rotulo, pontos[^1].Rotulo, entradas, saidas, false);
    }

    private static void Preencher<T>(ObservableCollection<T> alvo, IEnumerable<T> novos)
    {
        alvo.Clear();
        foreach (var b in novos) alvo.Add(b);
    }
}
