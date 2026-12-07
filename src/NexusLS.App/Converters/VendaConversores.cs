using System.Globalization;
using System.Windows.Data;
using NexusLS.Core.Models;

namespace NexusLS.App.Converters;

/// <summary>Nome do item no detalhe da venda: "Camiseta Básica · G". Item sem grade mostra só o nome.</summary>
public class NomeItemVendaConverter : IValueConverter
{
    public static string Texto(ItemVenda i) =>
        string.IsNullOrWhiteSpace(i.Tamanho) || i.Tamanho == Tamanhos.SemTamanho
            ? i.NomeProduto
            : $"{i.NomeProduto} · {i.Tamanho}";

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is ItemVenda i ? Texto(i) : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
