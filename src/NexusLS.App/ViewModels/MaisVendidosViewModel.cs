using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Ranking dos produtos mais vendidos num período (vendas canceladas não contam).</summary>
public partial class MaisVendidosViewModel : ViewModelBase
{
    private readonly RelatorioService _relatorio;
    private int _versao;

    public MaisVendidosViewModel(RelatorioService relatorio, DateTime? hoje = null)
    {
        _relatorio = relatorio;
        var dia = (hoje ?? DateTime.Today).Date;
        _de = dia.AddDays(-6); // como na web: começa em "7 dias" (campos diretos: não disparam o carregamento duas vezes)
        _ate = dia;
        _ = CarregarTelaAsync(CarregarAsync);
    }

    /// <summary>A tela define a caixa "Salvar como" (ver VendasViewModel).</summary>
    public Func<string, string?> EscolherArquivoParaSalvar { get; set; } = _ => null;

    public ObservableCollection<ProdutoMaisVendido> Ranking { get; } = new();
    /// <summary>As linhas da tabela da web: nome com "Ref. · categoria" embaixo e a barrinha da quantidade.</summary>
    public ObservableCollection<LinhaMaisVendido> Linhas { get; } = new();
    public bool SemVendas => Linhas.Count == 0;
    /// <summary>Como na web: a tela mostra os 40 primeiros; o CSV leva o ranking inteiro.</summary>
    public const int MaximoLinhas = 40;

    /// <summary>"01/12/2026 a 07/12/2026", ao lado do título.</summary>
    public string PeriodoTexto => De is DateTime de && Ate is DateTime ate ? $"{de:dd/MM/yyyy} a {ate:dd/MM/yyyy}" : "";

    // Os três segmentos da web (Hoje | 7 dias | Este mês): marcado quando as datas batem com o atalho.
    public bool PeriodoHoje { get => De == DateTime.Today && Ate == DateTime.Today; set { if (value) Hoje(); } }
    public bool PeriodoSeteDias { get => De == DateTime.Today.AddDays(-6) && Ate == DateTime.Today; set { if (value) UltimosSeteDias(); } }
    public bool PeriodoMes { get => De == new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1) && Ate == DateTime.Today && !PeriodoHoje && !PeriodoSeteDias; set { if (value) MesAtual(); } }

    private void AvisarPeriodo()
    {
        OnPropertyChanged(nameof(PeriodoTexto));
        OnPropertyChanged(nameof(PeriodoHoje));
        OnPropertyChanged(nameof(PeriodoSeteDias));
        OnPropertyChanged(nameof(PeriodoMes));
    }

    [ObservableProperty] private DateTime? _de;
    [ObservableProperty] private DateTime? _ate;
    [ObservableProperty] private bool _porTamanho;
    [ObservableProperty] private string _resumo = "";

    // Pizzas (como no ERP): os 6 que mais faturaram + "Outros", por categoria e por forma de pagamento. Sem canceladas.
    public ObservableCollection<FatiaDesenhada> PizzaProdutos { get; } = new();
    public ObservableCollection<FatiaDesenhada> PizzaCategorias { get; } = new();
    public ObservableCollection<FatiaDesenhada> PizzaFormas { get; } = new();
    [ObservableProperty] private bool _temPizzas;

    private bool _definindoPeriodo; // true enquanto um atalho troca as duas datas de uma vez (carrega só no fim)

    partial void OnDeChanged(DateTime? value) { AvisarPeriodo(); if (!_definindoPeriodo) _ = CarregarAsync(); }
    partial void OnAteChanged(DateTime? value) { AvisarPeriodo(); if (!_definindoPeriodo) _ = CarregarAsync(); }
    partial void OnPorTamanhoChanged(bool value) => _ = CarregarAsync();

    [RelayCommand]
    private Task CarregarAsync() => ExecutarAsync(async () =>
    {
        var versao = ++_versao;
        if (De is not DateTime de || Ate is not DateTime ate)
            throw new RegraDeNegocioException("Escolha as duas datas do período.");

        List<ProdutoMaisVendido> lista;
        ParticipacoesVendas part;
        try
        {
            lista = await _relatorio.MaisVendidosAsync(de, ate, PorTamanho);
            part = await _relatorio.ParticipacoesAsync(de, ate);
        }
        catch (RegraDeNegocioException)
        {
            if (versao == _versao)
            {
                Ranking.Clear(); Linhas.Clear(); OnPropertyChanged(nameof(SemVendas)); Resumo = "";
                PizzaProdutos.Clear(); PizzaCategorias.Clear(); PizzaFormas.Clear(); TemPizzas = false;
            }
            throw; // a mensagem (ex.: data final antes da inicial) aparece na tela
        }
        if (versao != _versao) return;

        Ranking.Clear();
        foreach (var p in lista) Ranking.Add(p);
        Linhas.Clear();
        var maior = Math.Max(1, lista.Count == 0 ? 1 : lista.Max(p => p.Quantidade));
        foreach (var p in lista.Take(MaximoLinhas)) Linhas.Add(new LinhaMaisVendido(p, (double)p.Quantidade / maior, PorTamanho));
        OnPropertyChanged(nameof(SemVendas));

        // As três pizzas usam a mesma base (itens líquidos, desconto da venda rateado) e fecham com o faturamento do cabeçalho.
        Preencher(PizzaProdutos, part.Produtos);
        Preencher(PizzaCategorias, part.Categorias);
        Preencher(PizzaFormas, part.Formas);
        // Como na web: cada forma tem a sua cor fixa (a mesma dos selos do Caixa).
        for (var i = 0; i < PizzaFormas.Count; i++) PizzaFormas[i] = PizzaFormas[i] with { ChaveCor = CorDaForma(PizzaFormas[i].Rotulo) };
        TemPizzas = PizzaProdutos.Count > 0;

        Mensagem = "";
        Resumo = lista.Count == 0
            ? "Nenhuma venda neste período."
            : $"{lista.Count} {(PorTamanho ? "linha(s)" : "produto(s)")} · {lista.Sum(p => p.Quantidade)} unidade(s) · " +
              $"Faturamento {Dinheiro.Formatar(part.TotalLiquidoCentavos)}" +
              (part.DescontosCentavos > 0 ? $" (já abatidos {Dinheiro.Formatar(part.DescontosCentavos)} de desconto)" : "");
    });

    public static string CorDaForma(string forma) => forma switch
    {
        "Pix" => "CorSerie1",
        "Dinheiro" => "CorSerie2",
        "A prazo" => "CorSerie3",
        "Cartão crédito" => "CorSerie5",
        "Cartão débito" => "CorSerie6",
        "Cheque" => "CorSerie7",
        _ => PizzaGrafico.CorOutros
    };

    private static void Preencher(ObservableCollection<FatiaDesenhada> destino, IEnumerable<(string Rotulo, long ValorCentavos)> itens)
    {
        destino.Clear();
        foreach (var f in PizzaGrafico.Desenhar(Participacao.Fatias(itens))) destino.Add(f);
    }

    // Atalhos de período
    [RelayCommand] private void Hoje() => Definir(DateTime.Today, DateTime.Today);
    [RelayCommand] private void UltimosSeteDias() => Definir(DateTime.Today.AddDays(-6), DateTime.Today);
    [RelayCommand] private void MesAtual() => Definir(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1), DateTime.Today);


    private void Definir(DateTime de, DateTime ate)
    {
        _definindoPeriodo = true;
        De = de;
        Ate = ate;
        _definindoPeriodo = false;
        _ = CarregarAsync();
    }

    /// <summary>Salva o ranking mostrado num CSV para abrir no Excel.</summary>
    [RelayCommand]
    private Task ExportarAsync() => ExecutarAsync(() =>
    {
        if (Ranking.Count == 0)
            throw new RegraDeNegocioException("Não há nada para exportar neste período.");

        var periodo = $"{De:yyyy-MM-dd}_a_{Ate:yyyy-MM-dd}";
        var caminho = EscolherArquivoParaSalvar($"mais-vendidos-{periodo}.csv");
        if (caminho is null) return Task.CompletedTask;

        ExportadorCsv.Salvar(caminho, ExportadorCsv.MaisVendidos(Ranking.ToList(), PorTamanho));
        MostrarSucesso($"Arquivo salvo: {caminho}");
        return Task.CompletedTask;
    });
}

/// <summary>Uma linha da tabela Mais vendidos (web): posição, nome com "Ref. X · Categoria", tamanho, barrinha e números.</summary>
public record LinhaMaisVendido(ProdutoMaisVendido Produto, double Fracao, bool PorTamanho)
{
    public int Posicao => Produto.Posicao;
    public string Nome => Produto.Nome;
    public string SubTexto => string.Join(" · ", new[]
    {
        string.IsNullOrWhiteSpace(Produto.Referencia) ? null : "Ref. " + Produto.Referencia,
        string.IsNullOrWhiteSpace(Produto.Categoria) ? null : Produto.Categoria
    }.Where(t => t is not null));
    public bool TemSubTexto => SubTexto.Length > 0;
    public string TamanhoTexto => string.IsNullOrWhiteSpace(Produto.Tamanho) || Produto.Tamanho == NexusLS.Core.Models.Tamanhos.SemTamanho ? "—" : Produto.Tamanho!;
    public int Quantidade => Produto.Quantidade;
    public string FaturamentoTexto => Dinheiro.Formatar(Produto.FaturamentoCentavos);
    public int Vendas => Produto.NumeroDeVendas;
    public System.Windows.GridLength ColunaCheia => new(Fracao, System.Windows.GridUnitType.Star);
    public System.Windows.GridLength ColunaVazia => new(1 - Fracao, System.Windows.GridUnitType.Star);
}
