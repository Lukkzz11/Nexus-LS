using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using NexusLS.Core.Models;

namespace NexusLS.App.ViewModels;

/// <summary>Uma linha da grade de tamanhos do painel: tamanho, código, quantidade, quanto vendeu em 30 dias e quanto dura.</summary>
public class TamanhoFicha
{
    public TamanhoFicha(ProdutoTamanho tamanho, int vendeu30d)
    {
        Tamanho = tamanho;
        Vendeu30d = vendeu30d;
    }

    public ProdutoTamanho Tamanho { get; }
    public int Vendeu30d { get; }
    public string Nome => Tamanho.Tamanho;
    public bool SemCodigo => string.IsNullOrWhiteSpace(Tamanho.CodigoBarras);
    public string Codigo => SemCodigo ? "sem código" : Tamanho.CodigoBarras!;
    public int Quantidade => Tamanho.Estoque;
    /// <summary>perigo (zerado), aviso (1 peça) ou "".</summary>
    public string NivelQuantidade => Quantidade <= 0 ? "perigo" : Quantidade <= 1 ? "aviso" : "";
    public string DuraTexto
    {
        get
        {
            if (Vendeu30d == 0) return "—";
            if (Quantidade <= 0) return "acabou";
            var dias = Quantidade / (Vendeu30d / 30.0);
            return dias < 1 ? "acaba hoje" : dias < 2 ? "acaba amanhã" : $"~{Math.Round(dias):0} dias";
        }
    }
    /// <summary>perigo (acabou), aviso (acaba hoje ou amanhã), apagado (sem venda) ou "".</summary>
    public string NivelDura => DuraTexto switch { "acabou" => "perigo", "acaba hoje" or "acaba amanhã" => "aviso", "—" => "apagado", _ => "" };
}

/// <summary>Aba "Tamanhos e estoque" do painel, como na web: a grade com vendas, o ajuste em segmentos e a prévia.</summary>
public partial class EstoqueLojaViewModel
{
    public ObservableCollection<TamanhoFicha> GradeFicha { get; } = new();

    [ObservableProperty] private TamanhoFicha? _tamanhoFichaSelecionado;
    private bool _sincronizandoTamanho;

    partial void OnTamanhoFichaSelecionadoChanged(TamanhoFicha? value)
    {
        if (_sincronizandoTamanho || value is null) return;
        TamanhoSelecionado = Grade.FirstOrDefault(g => g.Id == value.Tamanho.Id) ?? value.Tamanho;
    }

    private void AoMudarTamanhoDaFicha()
    {
        _sincronizandoTamanho = true;
        try { TamanhoFichaSelecionado = TamanhoSelecionado is { } t ? GradeFicha.FirstOrDefault(g => g.Tamanho.Id == t.Id) : null; }
        finally { _sincronizandoTamanho = false; }
        OnPropertyChanged(nameof(TituloAjuste));
        OnPropertyChanged(nameof(TemHoje));
        OnPropertyChanged(nameof(PreviaAjuste));
        OnPropertyChanged(nameof(TextoRemoverTamanho));
        OnPropertyChanged(nameof(PodeRemoverTamanhoAgora));
    }

    private async Task MontarGradeFichaAsync(int produtoId, IReadOnlyList<ProdutoTamanho> grade)
    {
        var vendidos = _vendas is null ? new Dictionary<string, int>() : await _vendas.VendidosPorTamanhoAsync(produtoId, 30);
        // Com tamanhos de verdade, o "Sem tamanho" só aparece se tiver peça (como na web, que não mostra a linha vazia).
        var mostrar = grade.Any(t => !t.EhSemTamanho) ? grade.Where(t => !t.EhSemTamanho || t.Estoque != 0) : grade;
        GradeFicha.Clear();
        foreach (var t in mostrar) GradeFicha.Add(new TamanhoFicha(t, vendidos.GetValueOrDefault(t.Tamanho)));
        OnPropertyChanged(nameof(GradeResumo));
    }

    /// <summary>"28 peças · mínimo 4", ao lado do título da grade.</summary>
    public string GradeResumo => $"{EstoqueTotalEditando} {(EstoqueTotalEditando == 1 ? "peça" : "peças")} · mínimo {EstoqueMinimo}";

    public string TituloAjuste => "Ajuste de estoque · " + (TamanhoSelecionado is null or { EhSemTamanho: true } ? "sem tamanho" : "tamanho " + TamanhoSelecionado.Tamanho);
    public int TemHoje => TamanhoSelecionado?.Estoque ?? 0;
    public string TextoRemoverTamanho => TamanhoSelecionado is { EhSemTamanho: false } t ? "Remover " + t.Tamanho : "Remover";
    public bool PodeRemoverTamanhoAgora => TamanhoSelecionado is { EhSemTamanho: false, Estoque: 0 };

    // ----- Tipo do ajuste em segmentos (Entrada, Perda, Correção) -----
    public bool AjusteEntrada
    {
        get => TipoSelecionado.Tipo == TipoMovimentacao.Entrada;
        set { if (value) TipoSelecionado = Opcoes[0]; }
    }
    public bool AjustePerda
    {
        get => TipoSelecionado.Tipo == TipoMovimentacao.Perda;
        set { if (value) TipoSelecionado = Opcoes[1]; }
    }
    public bool AjusteCorrecao
    {
        get => TipoSelecionado.Tipo == TipoMovimentacao.Correcao;
        set { if (value) TipoSelecionado = Opcoes[2]; }
    }
    public string RotuloQuantidadeCurto => AjusteCorrecao ? "Contagem" : "Quantidade";
    public string ExemploMotivo => TipoSelecionado.Tipo switch
    {
        TipoMovimentacao.Entrada => "Ex.: chegou do fornecedor",
        TipoMovimentacao.Perda => "Ex.: peça manchada",
        _ => "Ex.: contagem do mês"
    };

    private void AoMudarTipoDoAjuste()
    {
        OnPropertyChanged(nameof(AjusteEntrada));
        OnPropertyChanged(nameof(AjustePerda));
        OnPropertyChanged(nameof(AjusteCorrecao));
        OnPropertyChanged(nameof(RotuloQuantidadeCurto));
        OnPropertyChanged(nameof(ExemploMotivo));
        OnPropertyChanged(nameof(PreviaAjuste));
    }

    partial void OnQuantidadeTextoChanged(string value) => OnPropertyChanged(nameof(PreviaAjuste));
    partial void OnEstoqueTotalEditandoChanged(int value) => OnPropertyChanged(nameof(GradeResumo));
    partial void OnEstoqueMinimoChanged(string value) => OnPropertyChanged(nameof(GradeResumo));

    /// <summary>"Vai ficar com 7 peças." enquanto digita a quantidade.</summary>
    public string PreviaAjuste
    {
        get
        {
            if (TamanhoSelecionado is null || !int.TryParse(QuantidadeTexto, out var n)) return "";
            var atual = TamanhoSelecionado.Estoque;
            var fica = TipoSelecionado.Tipo switch
            {
                TipoMovimentacao.Entrada => atual + n,
                TipoMovimentacao.Perda => atual - n,
                _ => n
            };
            return $"Vai ficar com {fica} {(fica == 1 ? "peça" : "peças")}{(fica < 0 ? " (negativo)" : "")}.";
        }
    }
}
