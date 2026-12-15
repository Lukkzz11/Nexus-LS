using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>
/// Filtros por valor do Estoque da loja (botão "Filtros"): preço de venda de/até, quantidade em estoque de/até,
/// margem mínima e "sem venda nos últimos 30 dias". Campo vazio ou inválido não filtra.
/// </summary>
public partial class EstoqueLojaViewModel
{
    [ObservableProperty] private string _precoDe = "";
    [ObservableProperty] private string _precoAte = "";
    [ObservableProperty] private string _estoqueDe = "";
    [ObservableProperty] private string _estoqueAte = "";
    [ObservableProperty] private string _margemMinima = "";
    [ObservableProperty] private bool _semVendaEm30Dias;

    partial void OnPrecoDeChanged(string value) => AoMudarFiltroDeValor();
    partial void OnPrecoAteChanged(string value) => AoMudarFiltroDeValor();
    partial void OnEstoqueDeChanged(string value) => AoMudarFiltroDeValor();
    partial void OnEstoqueAteChanged(string value) => AoMudarFiltroDeValor();
    partial void OnMargemMinimaChanged(string value) => AoMudarFiltroDeValor();
    partial void OnSemVendaEm30DiasChanged(bool value) => AoMudarFiltroDeValor();

    private void AoMudarFiltroDeValor()
    {
        OnPropertyChanged(nameof(FiltrosDeValorAtivos));
        OnPropertyChanged(nameof(TextoBotaoFiltros));
        OnPropertyChanged(nameof(TemFiltroDeValor));
        _ = BuscarAsync();
    }

    private static long? Centavos(string texto) => Dinheiro.TentarConverter(texto, out var c) ? c : null;
    private static int? Inteiro(string texto) => int.TryParse(texto.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;
    private static decimal? Percentual(string texto) =>
        decimal.TryParse(texto.Replace("%", "").Trim(), NumberStyles.Number, TextoBr.Cultura, out var n) ? n : null;

    /// <summary>Quantos filtros de valor estão valendo (aparece no botão).</summary>
    public int FiltrosDeValorAtivos =>
        (Centavos(PrecoDe) is null ? 0 : 1) + (Centavos(PrecoAte) is null ? 0 : 1)
        + (Inteiro(EstoqueDe) is null ? 0 : 1) + (Inteiro(EstoqueAte) is null ? 0 : 1)
        + (Percentual(MargemMinima) is null ? 0 : 1) + (SemVendaEm30Dias ? 1 : 0);

    public bool TemFiltroDeValor => FiltrosDeValorAtivos > 0;
    public string TextoBotaoFiltros => FiltrosDeValorAtivos > 0 ? $"Filtros ({FiltrosDeValorAtivos})" : "Filtros";

    [RelayCommand]
    private void LimparFiltrosDeValor()
    {
        PrecoDe = PrecoAte = EstoqueDe = EstoqueAte = MargemMinima = "";
        SemVendaEm30Dias = false;
    }

    private bool PassaNosValores(LinhaEstoque l)
    {
        if (Centavos(PrecoDe) is long de && l.Produto.PrecoVendaCentavos < de) return false;
        if (Centavos(PrecoAte) is long ate && l.Produto.PrecoVendaCentavos > ate) return false;
        if (Inteiro(EstoqueDe) is int ed && l.Estoque < ed) return false;
        if (Inteiro(EstoqueAte) is int ea && l.Estoque > ea) return false;
        if (Percentual(MargemMinima) is decimal mm && (l.Margem is not decimal m || m < mm)) return false;
        if (SemVendaEm30Dias && l.Vendeu30d > 0) return false;
        return true;
    }
}
