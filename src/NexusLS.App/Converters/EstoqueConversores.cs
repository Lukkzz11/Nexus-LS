using System.Globalization;
using System.Windows.Data;
using NexusLS.Core.Models;

namespace NexusLS.App.Converters;

/// <summary>
/// Situação de um produto na lista do Estoque (visual novo): um texto curto e o nível do sinal.
/// A tela pinta o pontinho e o texto pelo nível (ok, aviso, perigo, apagado) usando as cores do tema.
/// </summary>
public static class SituacaoProduto
{
    public static (string Texto, string Nivel) De(Produto p)
    {
        if (!p.Ativo) return ("Inativo", "apagado");
        if (!p.VenderSemBaixa && p.EstoqueAtual <= 0) return ("Esgotado", "perigo");
        if (p.EstoqueBaixo) return ("Acabando", "aviso");
        if (p.PrecoCustoCentavos <= 0) return ("Sem custo", "aviso");
        if (string.IsNullOrWhiteSpace(p.CodigoBarras)) return ("Sem código", "aviso");
        return ("Ok", "ok");
    }
}

/// <summary>Parâmetro "texto" devolve o texto da situação; "nivel" devolve ok, aviso, perigo ou apagado.</summary>
public class SituacaoProdutoConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not Produto p) return string.Empty;
        var (texto, nivel) = SituacaoProduto.De(p);
        return parameter as string == "nivel" ? nivel : texto;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Grade compacta da lista: "P 5 · M 7 · G 0". Produto sem tamanhos mostra "Único 12".</summary>
public class GradeCompactaConverter : IValueConverter
{
    public static string Texto(Produto p)
    {
        var tamanhos = p.Tamanhos.Where(t => !t.EhSemTamanho).OrderBy(t => t.Ordem).ToList();
        if (tamanhos.Count == 0) return p.VenderSemBaixa ? "Sem baixa" : $"Único {p.EstoqueAtual}";
        return string.Join("  ·  ", tamanhos.Select(t => $"{t.Tamanho} {t.Estoque}"));
    }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Produto p ? Texto(p) : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Linha de baixo do nome do produto: "Ref. 1403 · 7891234567890" (só o que existir).</summary>
public class RefECodigoConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not Produto p) return string.Empty;
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(p.Referencia)) partes.Add("Ref. " + p.Referencia);
        if (!string.IsNullOrWhiteSpace(p.CodigoBarras)) partes.Add(p.CodigoBarras!);
        return partes.Count == 0 ? "sem referência e sem código" : string.Join("  ·  ", partes);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Número maior que zero vira verdadeiro (para mostrar uma faixa só quando há o que contar).</summary>
public class MaiorQueZeroConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int n && n > 0;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Visível quando qualquer um dos valores for verdadeiro.</summary>
public class QualquerVerdadeiroConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Any(v => v is true) ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
