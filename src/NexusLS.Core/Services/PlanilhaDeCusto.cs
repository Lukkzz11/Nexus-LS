using System.Globalization;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>O custo preenchido numa linha da planilha. O nome vai junto para conferir que o número é do mesmo produto.</summary>
public record CustoInformado(int Linha, int ProdutoId, string Nome, long CustoCentavos);

public record AnaliseDeCustos(
    IReadOnlyList<CustoInformado> Custos,
    IReadOnlyList<ProblemaImportacao> Problemas,
    int EmBranco);

/// <summary>
/// A planilha para preencher o preço de custo de todos os produtos de uma vez (gerada por <see cref="ExportadorCsv.Custos"/>).
/// Na volta, só o custo é gravado: nome, preços de venda e estoque não mudam, e célula vazia não apaga nada.
/// </summary>
public static class PlanilhaDeCusto
{
    public const string ColunaCodigo = "Código Nexus";
    public const string ColunaNome = "Produto";
    public const string ColunaCusto = "Preço de custo";

    /// <summary>Nulo se o arquivo não é uma planilha de custo (aí vale a importação comum de produtos).</summary>
    public static AnaliseDeCustos? Analisar(string csv)
    {
        var linhas = ImportadorProdutos.LerCsv(csv ?? "");
        if (linhas.Count == 0) return null;

        var titulos = linhas[0].Select(t => t.Trim()).ToList();
        int Coluna(string nome) => titulos.FindIndex(t => string.Equals(t, nome, StringComparison.CurrentCultureIgnoreCase));
        var (codigo, nome, custo) = (Coluna(ColunaCodigo), Coluna(ColunaNome), Coluna(ColunaCusto));
        if (codigo < 0 || nome < 0 || custo < 0) return null;

        var custos = new List<CustoInformado>();
        var problemas = new List<ProblemaImportacao>();
        var vistos = new HashSet<int>();
        var emBranco = 0;

        for (var n = 1; n < linhas.Count; n++)
        {
            var l = linhas[n];
            if (l.All(string.IsNullOrWhiteSpace)) continue;
            string Valor(int i) => i < l.Length ? l[i].Trim() : "";

            var numero = n + 1;
            var produto = Valor(nome).TrimStart('\'');
            if (Valor(custo).Length == 0) { emBranco++; continue; }

            if (!int.TryParse(Valor(codigo), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                problemas.Add(new(numero, $"{produto}: a coluna \"{ColunaCodigo}\" foi apagada ou alterada."));
            else if (!Dinheiro.TentarConverter(Valor(custo), out var centavos) || centavos < 0)
                problemas.Add(new(numero, $"{produto}: custo inválido (\"{Valor(custo)}\"). Exemplo: 12,50"));
            else if (centavos == 0)
                emBranco++;
            else if (!vistos.Add(id))
                problemas.Add(new(numero, $"{produto}: produto repetido na planilha."));
            else
                custos.Add(new CustoInformado(numero, id, produto, centavos));
        }
        return new AnaliseDeCustos(custos, problemas, emBranco);
    }
}
