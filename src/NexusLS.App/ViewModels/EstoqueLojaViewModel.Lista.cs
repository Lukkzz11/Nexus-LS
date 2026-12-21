using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Um tamanho na grade da lista: "P 5" (o zero sai em vermelho).</summary>
public record TamanhoNaLista(string Tamanho, int Quantidade)
{
    public bool Zerado => Quantidade <= 0;
}

/// <summary>
/// Uma linha da lista do Estoque da loja, como na web aprovada: grade, estoque com mínimo, preços, custo, margem,
/// quanto vendeu em 30 dias, a situação (o primeiro problema e "+N" quando há mais) e o tipo.
/// </summary>
/// <summary>Um problema no painel do produto, com a ação que corrige (codigo, custo, defeito ou nenhuma).</summary>
public record ProblemaFicha(string Texto, string Nivel, string Acao)
{
    public string TextoAcao => Acao switch { "codigo" => "Gerar código", "custo" => "Informar custo", "defeito" => "Ver peças", _ => "" };
    public bool TemAcao => Acao.Length > 0;
}

public class LinhaEstoque
{
    public LinhaEstoque(Produto produto, int vendeu30d, int comDefeito)
    {
        Produto = produto;
        Vendeu30d = vendeu30d;
        ComDefeito = comDefeito;
        Problemas = ProblemasDe(produto, comDefeito);
        var tamanhos = produto.Tamanhos.Where(t => !t.EhSemTamanho).OrderBy(t => t.Ordem).ToList();
        Grade = produto.VenderSemBaixa ? Array.Empty<TamanhoNaLista>()
            : tamanhos.Count == 0 ? new[] { new TamanhoNaLista("Único", produto.EstoqueAtual) }
            : tamanhos.Select(t => new TamanhoNaLista(t.Tamanho, t.Estoque)).ToList();
    }

    public Produto Produto { get; }
    public int Id => Produto.Id;
    public string Nome => Produto.Nome;
    public string Categoria => string.IsNullOrWhiteSpace(Produto.Categoria) ? "Sem categoria" : Produto.Categoria!;
    public bool Ativo => Produto.Ativo;
    public bool Sobra => Produto.Sobra;
    public bool SemBaixa => Produto.VenderSemBaixa;
    public int Vendeu30d { get; }
    public int ComDefeito { get; }
    public IReadOnlyList<TamanhoNaLista> Grade { get; }

    /// <summary>Linha de baixo do nome: "Ref. CAM-001 · 7890000370" (ou "sem código", em vermelho).</summary>
    public string Referencia => string.IsNullOrWhiteSpace(Produto.Referencia) ? "" : $"Ref. {Produto.Referencia}";
    public bool SemCodigo => string.IsNullOrWhiteSpace(Produto.CodigoBarras);
    public string Codigo => SemCodigo || Produto.CodigoBarras == Produto.Referencia ? "" : Produto.CodigoBarras!;

    public int Estoque => Produto.EstoqueAtual;
    /// <summary>Quanto da barrinha fina o estoque enche: cheia em 3x o mínimo (ou 20 peças se não há mínimo).</summary>
    public bool MostraBarra => !SemBaixa;
    public double BarraNivel => SemBaixa || Estoque <= 0 ? 0 : Math.Min(1.0, Estoque / (double)Math.Max(Produto.EstoqueMinimo * 3, 20));
    public string EstoqueTexto => SemBaixa ? "—" : Estoque.ToString(CultureInfo.InvariantCulture);
    public string MinimoTexto => SemBaixa ? "" : $"mín. {Produto.EstoqueMinimo}";
    /// <summary>perigo (acabou), aviso (abaixo do mínimo) ou "" (normal).</summary>
    public string NivelEstoque => SemBaixa ? "" : Estoque <= 0 ? "perigo" : Estoque < Produto.EstoqueMinimo ? "aviso" : "";

    public string VarejoTexto => Dinheiro.Formatar(Produto.PrecoVendaCentavos);
    public string AtacadoTexto => Produto.PrecoAtacadoCentavos > 0 && Produto.PrecoAtacadoCentavos != Produto.PrecoVendaCentavos
        ? Dinheiro.Formatar(Produto.PrecoAtacadoCentavos) : "—";
    public bool TemCusto => Produto.PrecoCustoCentavos > 0;
    public string CustoTexto => TemCusto ? Dinheiro.Formatar(Produto.PrecoCustoCentavos) : "sem custo";
    public decimal? Margem => TemCusto && Produto.PrecoVendaCentavos > 0
        ? (Produto.PrecoVendaCentavos - Produto.PrecoCustoCentavos) * 100m / Produto.PrecoVendaCentavos : null;
    public string MargemTexto => Margem is decimal m ? m.ToString("0.0", TextoBr.Cultura) + "%" : "—";
    public string Vendeu30dTexto => Vendeu30d.ToString(CultureInfo.InvariantCulture);

    /// <summary>Problemas na ordem da web: (nível, texto). Nível: perigo, aviso ou roxo.</summary>
    public IReadOnlyList<(string Nivel, string Texto)> Problemas { get; }

    public string SituacaoTexto => !Ativo ? "Inativo" : Problemas.Count == 0 ? "Ok" : Problemas[0].Texto;
    /// <summary>ok, aviso, perigo, roxo ou apagado.</summary>
    public string SituacaoNivel => !Ativo ? "apagado" : Problemas.Count == 0 ? "ok" : Problemas[0].Nivel;
    public string SituacaoMais => Ativo && Problemas.Count > 1 ? $"+{Problemas.Count - 1}" : "";
    public string SituacaoDica => string.Join(" · ", Problemas.Select(p => p.Texto));

    public static IReadOnlyList<(string Nivel, string Texto)> ProblemasDe(Produto p, int comDefeito)
    {
        var lista = new List<(string, string)>();
        if (!p.Ativo) return lista;
        var e = p.EstoqueAtual;
        if (!p.VenderSemBaixa && e <= 0) lista.Add(("perigo", "Esgotado"));
        else if (!p.VenderSemBaixa && p.EstoqueMinimo > 0 && e < p.EstoqueMinimo) lista.Add(("aviso", "Abaixo do mínimo"));
        if (!p.VenderSemBaixa && e > 0)
        {
            var zerados = p.Tamanhos.Where(t => !t.EhSemTamanho && t.Estoque == 0).OrderBy(t => t.Ordem).Select(t => t.Tamanho).ToList();
            if (zerados.Count > 0) lista.Add(("aviso", "Sem " + JuntarComE(zerados)));
        }
        if (string.IsNullOrWhiteSpace(p.CodigoBarras)) lista.Add(("perigo", "Sem código de barras"));
        if (p.PrecoCustoCentavos <= 0) lista.Add(("aviso", "Sem preço de custo"));
        if (comDefeito > 0) lista.Add(("roxo", $"{comDefeito} com defeito"));
        if (e < 0) lista.Add(("perigo", "Estoque negativo"));
        return lista;
    }

    private static string JuntarComE(IReadOnlyList<string> itens) =>
        itens.Count == 1 ? itens[0] : string.Join(", ", itens.Take(itens.Count - 1)) + " e " + itens[^1];

    // ----- Cabeçalho do painel do produto -----
    public string SubtituloFicha => string.Join(" · ", new[]
    {
        string.IsNullOrWhiteSpace(Produto.Referencia) ? null : $"Ref. {Produto.Referencia}",
        Categoria,
        string.IsNullOrWhiteSpace(Produto.Cores) ? null : Produto.Cores,
        Sobra ? "sobra" : null
    }.Where(t => t is not null));
    public string EstoqueDet => SemBaixa ? "sem baixa" : Estoque <= 0 ? "esgotado"
        : Estoque < Produto.EstoqueMinimo ? $"abaixo do mín. {Produto.EstoqueMinimo}" : $"mínimo {Produto.EstoqueMinimo}";
    public string AtacadoDet => "atacado " + (Produto.PrecoAtacadoCentavos > 0 ? Dinheiro.Formatar(Produto.PrecoAtacadoCentavos) : "—");
    public string CustoFicha => TemCusto ? Dinheiro.Formatar(Produto.PrecoCustoCentavos) : "—";
    public string CustoDet => Margem is null ? "sem custo" : "margem " + MargemTexto;
    /// <summary>Quanto o estoque dura no ritmo dos últimos 30 dias.</summary>
    public string DuraTexto
    {
        get
        {
            if (SemBaixa || Vendeu30d == 0) return "sem venda";
            if (Estoque <= 0) return "acabou";
            var dias = Estoque / (Vendeu30d / 30.0);
            return dias < 1 ? "acaba hoje" : dias < 2 ? "acaba amanhã" : $"~{Math.Round(dias):0} dias";
        }
    }
    public bool DuraAlerta => DuraTexto is "acabou" or "acaba hoje" or "acaba amanhã";

    /// <summary>Problemas que o painel mostra com o botão de corrigir (estoque e tamanhos já aparecem nos números).</summary>
    public IReadOnlyList<ProblemaFicha> ProblemasFicha => Problemas
        .Where(p => p.Texto is not ("Esgotado" or "Abaixo do mínimo") && !(p.Texto.StartsWith("Sem ") && p.Texto is not ("Sem código de barras" or "Sem preço de custo")))
        .Select(p => new ProblemaFicha(p.Texto, p.Nivel, p.Texto switch
        {
            "Sem código de barras" => "codigo",
            "Sem preço de custo" => "custo",
            _ when p.Texto.EndsWith("com defeito") => "defeito",
            _ => ""
        })).ToList();

    // Filtros da faixa de atenção (iguais aos da web)
    public bool Esgotado => Ativo && !SemBaixa && Estoque <= 0;
    public bool Acabando => Ativo && !SemBaixa && Estoque > 0 && Estoque < Produto.EstoqueMinimo;
    public bool TamanhoZerado => Ativo && !SemBaixa && Estoque > 0 && Produto.Tamanhos.Any(t => !t.EhSemTamanho && t.Estoque == 0);
    public bool SemCodigoAtivo => Ativo && SemCodigo;
    public bool SemCusto => Ativo && !TemCusto;
    public bool TemDefeito => Ativo && ComDefeito > 0;
}

public partial class EstoqueLojaViewModel
{
    private readonly VendaService? _vendas;

    /// <summary>A lista que a tela mostra (o mesmo filtro de <see cref="Produtos"/>, com os números de cada linha).</summary>
    public ObservableCollection<LinhaEstoque> Linhas { get; } = new();

    [ObservableProperty] private LinhaEstoque? _linhaSelecionada;

    partial void OnLinhaSelecionadaChanged(LinhaEstoque? value)
    {
        if (_silenciar) return;
        if (value is null) return;
        Selecionado = Produtos.FirstOrDefault(p => p.Id == value.Id);
    }

    // ----- Categorias -----
    public const string TodasAsCategorias = "Todas as categorias";
    public ObservableCollection<string> Categorias { get; } = new() { TodasAsCategorias };
    [ObservableProperty] private string _categoriaFiltro = TodasAsCategorias;
    private bool _montandoCategorias;
    partial void OnCategoriaFiltroChanged(string value)
    {
        if (value is null) { CategoriaFiltro = TodasAsCategorias; return; }
        if (!_montandoCategorias) _ = BuscarAsync();
    }

    // ----- Faixa de atenção: contadores que filtram ao clicar -----
    /// <summary>"" (todos), esgotado, baixo, semtam, semcod, semcusto ou defeito.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemFiltroAtencao))]
    private string _filtroAtencao = "";
    public bool TemFiltroAtencao => FiltroAtencao.Length > 0;
    partial void OnFiltroAtencaoChanged(string value) => _ = BuscarAsync();

    [ObservableProperty] private int _contagemTamanhoZerado;
    [ObservableProperty] private int _contagemComDefeito;

    [RelayCommand]
    private void FiltrarAtencao(string? filtro) => FiltroAtencao = filtro is null || filtro == FiltroAtencao ? "" : filtro;

    [RelayCommand]
    private void TirarFiltro() => FiltroAtencao = "";

    private static bool PassaNoFiltro(LinhaEstoque l, string filtro) => filtro switch
    {
        "esgotado" => l.Esgotado,
        "baixo" => l.Acabando,
        "semtam" => l.TamanhoZerado,
        "semcod" => l.SemCodigoAtivo,
        "semcusto" => l.SemCusto,
        "defeito" => l.TemDefeito,
        _ => true
    };

    // ----- Rodapé com os totais da lista -----
    [ObservableProperty] private string _rodapeProdutos = "";
    [ObservableProperty] private string _rodapePecas = "";
    [ObservableProperty] private string _rodapeVarejo = "";
    [ObservableProperty] private string _rodapeCusto = "";
    [ObservableProperty] private string _rodapeVendidos = "";

    /// <summary>Monta as linhas da lista, os contadores e o rodapé (chamado pela busca).</summary>
    private async Task MontarLinhasAsync(IReadOnlyList<Produto> mostrados, IReadOnlyList<Produto> todos, int versao)
    {
        var vendidos = _vendas is null ? new Dictionary<int, int>() : await _vendas.VendidosPorProdutoAsync(30);
        var defeitos = new Dictionary<int, int>();
        if (_trocas is not null)
            foreach (var g in (await _trocas.ListarDefeitosAsync(soAguardando: true)).GroupBy(d => d.ProdutoId))
                defeitos[g.Key] = g.Sum(d => d.Quantidade);
        if (versao != _versaoBusca) return;

        LinhaEstoque Linha(Produto p) => new(p, vendidos.GetValueOrDefault(p.Id), defeitos.GetValueOrDefault(p.Id));

        var todasLinhas = todos.Select(Linha).ToList();
        _linhasPorId = todasLinhas.ToDictionary(l => l.Id);
        OnPropertyChanged(nameof(Ficha));
        ContagemTamanhoZerado = todasLinhas.Count(l => l.TamanhoZerado);
        ContagemComDefeito = todasLinhas.Count(l => l.TemDefeito);
        ContagemAtencao = todasLinhas.Count(l => l.Ativo && l.Problemas.Count > 0);

        var categorias = todos.Select(p => string.IsNullOrWhiteSpace(p.Categoria) ? "Sem categoria" : p.Categoria!).Distinct()
            .OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (!categorias.SequenceEqual(Categorias.Skip(1)))
        {
            var escolhida = CategoriaFiltro;
            _montandoCategorias = true; // a lista do combo muda sem disparar outra busca
            try
            {
                Categorias.Clear();
                Categorias.Add(TodasAsCategorias);
                foreach (var c in categorias) Categorias.Add(c);
                if (!Categorias.Contains(escolhida)) escolhida = TodasAsCategorias;
                CategoriaFiltro = escolhida;
            }
            finally { _montandoCategorias = false; }
        }

        var linhas = mostrados.Select(Linha).Where(l => PassaNoFiltro(l, FiltroAtencao) && PassaNosValores(l))
            .OrderBy(l => l.Categoria, StringComparer.CurrentCultureIgnoreCase).ToList();

        _silenciar = true;
        try
        {
            Linhas.Clear();
            foreach (var l in linhas) Linhas.Add(l);
            LinhaSelecionada = IdEditando is int id ? Linhas.FirstOrDefault(l => l.Id == id) : null;
        }
        finally { _silenciar = false; }

        var comBaixa = linhas.Where(l => !l.SemBaixa).ToList();
        RodapeProdutos = linhas.Count == 1 ? "1 produto" : $"{linhas.Count} produtos";
        RodapePecas = $"{comBaixa.Sum(l => Math.Max(0, l.Estoque))} peças";
        RodapeVarejo = Dinheiro.Formatar(comBaixa.Sum(l => (long)Math.Max(0, l.Estoque) * l.Produto.PrecoVendaCentavos));
        RodapeCusto = Dinheiro.Formatar(comBaixa.Sum(l => (long)Math.Max(0, l.Estoque) * l.Produto.PrecoCustoCentavos));
        RodapeVendidos = linhas.Sum(l => l.Vendeu30d).ToString(CultureInfo.InvariantCulture);
    }

    // ----- Painel do produto: só aparece com um produto escolhido -----
    public bool PainelAberto => IdEditando is not null;

    private Dictionary<int, LinhaEstoque> _linhasPorId = new();
    /// <summary>Os números do produto aberto (cabeçalho do painel).</summary>
    public LinhaEstoque? Ficha => IdEditando is int id ? _linhasPorId.GetValueOrDefault(id) : null;
    partial void OnIdEditandoChanged(int? value) => OnPropertyChanged(nameof(Ficha));

    /// <summary>Quantas movimentações o histórico tem (número ao lado da aba).</summary>
    public int QtdHistorico => Movimentacoes.Count;

    [RelayCommand]
    private void FecharPainel()
    {
        Novo();
        _silenciar = true;
        try { LinhaSelecionada = null; }
        finally { _silenciar = false; }
    }

    // ----- Clique no número da grade: abre o produto já no tamanho -----
    private string? _tamanhoPedido;

    /// <summary>A aba do painel (0 Produto, 1 Tamanhos e estoque, 2 Histórico). Abre em Tamanhos, como na web.</summary>
    [ObservableProperty] private int _abaPainel = 1;

    public void AbrirTamanho(LinhaEstoque linha, string tamanho)
    {
        _tamanhoPedido = tamanho;
        AbaPainel = 1;
        if (IdEditando == linha.Id) { EscolherTamanhoPedido(); return; }
        LinhaSelecionada = linha;
    }

    private void EscolherTamanhoPedido()
    {
        if (_tamanhoPedido is not { } t) return;
        _tamanhoPedido = null;
        TamanhoSelecionado = Grade.FirstOrDefault(g => g.Tamanho == t) ?? (t == "Único" ? Grade.FirstOrDefault() : TamanhoSelecionado);
    }

    /// <summary>
    /// Enter na busca com um código de barras lido (do produto ou de um tamanho): abre o produto já no ajuste
    /// daquele tamanho e limpa a busca, como na web.
    /// </summary>
    [RelayCommand]
    private Task AbrirPeloCodigoAsync() => ExecutarAsync(async () =>
    {
        var codigo = Busca.Trim();
        if (codigo.Length == 0) return;
        string? tamanho = null;
        var produto = await _produtos.ObterPorCodigoBarrasAsync(codigo);
        if (produto is null && await _produtos.ObterPorCodigoDeTamanhoAsync(codigo) is { } achado)
            (produto, tamanho) = (achado.Produto, achado.Tamanho.Tamanho);
        if (produto is null) return; // não é código: a busca por texto continua valendo
        Busca = "";
        await AteALinhaAparecer(produto.Id);
        var linha = Linhas.FirstOrDefault(l => l.Id == produto.Id);
        if (linha is null) return;
        AbrirTamanho(linha, tamanho ?? linha.Grade.FirstOrDefault()?.Tamanho ?? "");
        MostrarSucesso("Achou: " + produto.Nome);
    });

    private async Task AteALinhaAparecer(int id)
    {
        for (var i = 0; i < 100 && Linhas.All(l => l.Id != id); i++) await Task.Delay(20);
    }

    // ----- Etiquetas -----
    /// <summary>Abre a tela de etiquetas (a janela principal preenche; nulo esconde o botão).</summary>
    public Action? AbrirEtiquetas { get; set; }
    public bool PodeAbrirEtiquetas => AbrirEtiquetas is not null;

    [RelayCommand]
    private async Task Etiquetas()
    {
        // Com um produto aberto na lista, as etiquetas já abrem com ele na fila; sem produto, abrem vazias como sempre.
        if (IdEditando is int id && AbrirEtiquetasDoProduto is { } direto && await _produtos.ObterAsync(id) is { } produto) { direto(produto); return; }
        AbrirEtiquetas?.Invoke();
    }
}
