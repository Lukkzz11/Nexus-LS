using System.Globalization;
using System.Xml.Linq;
using NexusLS.Core.Services;

namespace NexusLS.Core.Fiscal;

/// <summary>Um produto da nota do fornecedor, como veio no XML.</summary>
public sealed record ItemDaNota(string Codigo, string? CodigoBarras, string Nome, string? Ncm, string Unidade, decimal Quantidade, long CustoUnitarioCentavos, long TotalCentavos);

/// <summary>Uma parcela da cobrança da nota (duplicata).</summary>
public sealed record ParcelaDaNota(string Numero, DateTime Vencimento, long ValorCentavos);

/// <summary>O que o Nexus aproveita de uma NF-e de compra: quem vendeu, número, itens e parcelas.</summary>
public sealed record NotaDeCompra(
    string? Chave, string? Numero, string? Serie, DateTime? Emissao,
    string? FornecedorDocumento, string? FornecedorNome, string? FornecedorTelefone, string? FornecedorEmail,
    long TotalCentavos, IReadOnlyList<ItemDaNota> Itens, IReadOnlyList<ParcelaDaNota> Parcelas);

/// <summary>
/// Lê o XML de uma NF-e (modelo 55) que o fornecedor mandou, só para preencher a compra. Aceita a nota com ou sem o
/// envelope de protocolo (nfeProc) e não depende do prefixo de namespace. Nada é gravado aqui.
/// </summary>
public static class LeitorXmlNfe
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static NotaDeCompra Ler(string xml)
    {
        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch (System.Xml.XmlException) { throw new RegraDeNegocioException("Esse arquivo não é um XML válido."); }

        var inf = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "infNFe")
            ?? throw new RegraDeNegocioException("Esse XML não é uma nota fiscal (NF-e): não achei a parte \"infNFe\".");

        string? Texto(XElement? pai, string nome) => pai?.Elements().FirstOrDefault(e => e.Name.LocalName == nome)?.Value.Trim();
        XElement? Filho(XElement? pai, string nome) => pai?.Elements().FirstOrDefault(e => e.Name.LocalName == nome);

        var ide = Filho(inf, "ide");
        var emit = Filho(inf, "emit");
        var ender = Filho(emit, "enderEmit");
        var chave = inf.Attribute("Id")?.Value is { } id ? id.Replace("NFe", "") : null;

        var itens = new List<ItemDaNota>();
        foreach (var det in inf.Elements().Where(e => e.Name.LocalName == "det"))
        {
            var prod = Filho(det, "prod");
            if (prod is null) continue;
            var ean = Texto(prod, "cEAN");
            if (string.IsNullOrWhiteSpace(ean) || !ean.All(char.IsDigit)) ean = null; // "SEM GTIN" não é código
            var barrasTrib = Texto(prod, "cEANTrib");
            if (ean is null && !string.IsNullOrWhiteSpace(barrasTrib) && barrasTrib.All(char.IsDigit)) ean = barrasTrib;
            var qtd = Decimal(Texto(prod, "qCom"));
            var total = Centavos(Texto(prod, "vProd"));
            var unitario = Centavos(Texto(prod, "vUnCom"));
            if (unitario == 0 && qtd > 0) unitario = (long)Math.Round(total / qtd, MidpointRounding.AwayFromZero);
            itens.Add(new ItemDaNota(
                Texto(prod, "cProd") ?? "", ean, Texto(prod, "xProd") ?? "", Texto(prod, "NCM"),
                Texto(prod, "uCom") ?? "UN", qtd, unitario, total));
        }
        if (itens.Count == 0) throw new RegraDeNegocioException("A nota não tem nenhum produto.");

        var parcelas = new List<ParcelaDaNota>();
        foreach (var dup in inf.Descendants().Where(e => e.Name.LocalName == "dup"))
        {
            if (!DateTime.TryParse(Texto(dup, "dVenc"), Inv, DateTimeStyles.None, out var venc)) continue;
            parcelas.Add(new ParcelaDaNota(Texto(dup, "nDup") ?? (parcelas.Count + 1).ToString(Inv), venc.Date, Centavos(Texto(dup, "vDup"))));
        }

        DateTime? emissao = DateTime.TryParse(Texto(ide, "dhEmi") ?? Texto(ide, "dEmi"), Inv, DateTimeStyles.None, out var e2) ? e2 : null;
        var totais = Filho(Filho(inf, "total"), "ICMSTot");
        var totalNota = Centavos(Texto(totais, "vNF"));
        if (totalNota == 0) totalNota = itens.Sum(i => i.TotalCentavos);

        var doc2 = Texto(emit, "CNPJ") ?? Texto(emit, "CPF");
        return new NotaDeCompra(
            chave, Texto(ide, "nNF"), Texto(ide, "serie"), emissao,
            doc2, Texto(emit, "xNome") ?? Texto(emit, "xFant"), Texto(ender, "fone"), null,
            totalNota, itens, parcelas);
    }

    private static decimal Decimal(string? t) =>
        decimal.TryParse(t, NumberStyles.Number, Inv, out var d) ? d : 0m;

    private static long Centavos(string? t) =>
        (long)Math.Round(Decimal(t) * 100m, MidpointRounding.AwayFromZero);
}
