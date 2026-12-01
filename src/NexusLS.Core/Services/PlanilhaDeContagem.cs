using System.Globalization;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>Uma linha preenchida da planilha de contagem. Campo nulo = célula vazia (não muda nada).</summary>
public record LinhaContada(int Linha, int ProdutoId, string Nome, string Tamanho, int NoSistema, int? Contado,
    long? CustoCentavos, long? VarejoCentavos);

public record AnaliseDeContagem(IReadOnlyList<LinhaContada> Linhas, IReadOnlyList<ProblemaImportacao> Problemas);

public record MudancaDeQuantidade(int ProdutoId, string Nome, string Tamanho, int De, int Para);
public record MudancaDeValor(int ProdutoId, string Nome, long De, long Para);

/// <summary>O que a planilha de contagem vai mudar, calculado contra o estoque de agora. Nada foi gravado ainda.</summary>
public record PlanoDeContagem(
    IReadOnlyList<MudancaDeQuantidade> Quantidades,
    IReadOnlyList<MudancaDeValor> Custos,
    IReadOnlyList<MudancaDeValor> Precos,
    IReadOnlyList<ProblemaImportacao> Problemas)
{
    public bool Vazio => Quantidades.Count == 0 && Custos.Count == 0 && Precos.Count == 0;
}

/// <summary>
/// A planilha para contar o estoque: uma linha por produto e tamanho, com "Contado", custo e preço para preencher. Na volta,
/// célula vazia não apaga nada, e quantidade que mudou no sistema depois de gerar a planilha (uma venda, por exemplo) não é
/// gravada: a contagem estaria comparando com um número velho.
/// </summary>
public static class PlanilhaDeContagem
{
    public const string ColunaCodigo = "Código Nexus";
    public const string ColunaNome = "Produto";
    public const string ColunaTamanho = "Tamanho";
    public const string ColunaNoSistema = "No sistema";
    public const string ColunaContado = "Contado";
    public const string ColunaCusto = "Preço de custo";
    public const string ColunaVarejo = "Preço de varejo";
    public const string Motivo = "Contagem pela planilha";

    public static string Gerar(IEnumerable<Produto> produtos)
    {
        var linhas = new List<string[]>
        {
            new[] { ColunaCodigo, ColunaNome, "Referência", ColunaTamanho, ColunaNoSistema, ColunaContado, ColunaCusto, ColunaVarejo }
        };
        foreach (var p in produtos.Where(p => p.Ativo).OrderBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Id))
            foreach (var t in p.Tamanhos.OrderBy(t => NexusLS.Core.Models.GradesDeTamanho.Posicao(t.Tamanho)).ThenBy(t => t.Id))
                linhas.Add(new[]
                {
                    p.Id.ToString(CultureInfo.InvariantCulture), p.Nome, p.Referencia ?? "", t.EhSemTamanho ? "" : t.Tamanho,
                    t.Estoque.ToString(CultureInfo.InvariantCulture), "",
                    p.PrecoCustoCentavos > 0 ? Dinheiro.FormatarSimples(p.PrecoCustoCentavos) : "",
                    Dinheiro.FormatarSimples(p.PrecoVendaCentavos)
                });
        return ExportadorCsv.Tabela(linhas);
    }

    /// <summary>Nulo se o arquivo não é uma planilha de contagem.</summary>
    public static AnaliseDeContagem? Analisar(string csv)
    {
        var linhas = ImportadorProdutos.LerCsv(csv ?? "");
        if (linhas.Count == 0) return null;

        var titulos = linhas[0].Select(t => t.Trim()).ToList();
        int Coluna(string nome) => titulos.FindIndex(t => string.Equals(t, nome, StringComparison.CurrentCultureIgnoreCase));
        int codigo = Coluna(ColunaCodigo), nome = Coluna(ColunaNome), tamanho = Coluna(ColunaTamanho),
            sistema = Coluna(ColunaNoSistema), contado = Coluna(ColunaContado), custo = Coluna(ColunaCusto), varejo = Coluna(ColunaVarejo);
        if (codigo < 0 || nome < 0 || tamanho < 0 || sistema < 0 || contado < 0) return null;

        var lidas = new List<LinhaContada>();
        var problemas = new List<ProblemaImportacao>();
        var vistos = new HashSet<(int, string)>();

        for (var n = 1; n < linhas.Count; n++)
        {
            var l = linhas[n];
            if (l.All(string.IsNullOrWhiteSpace)) continue;
            string Valor(int i) => i >= 0 && i < l.Length ? l[i].Trim().TrimStart('\'') : "";
            var numero = n + 1;
            var produto = Valor(nome);
            void Problema(string texto) => problemas.Add(new(numero, $"{produto}: {texto}"));

            if (!int.TryParse(Valor(codigo), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            {
                Problema($"a coluna \"{ColunaCodigo}\" foi apagada ou alterada.");
                continue;
            }
            if (!vistos.Add((id, Valor(tamanho).ToUpperInvariant()))) { Problema("linha repetida."); continue; }

            int noSistema = 0;
            int? quantidade = null;
            if (Valor(contado).Length > 0)
            {
                if (int.TryParse(Valor(contado), NumberStyles.None, CultureInfo.InvariantCulture, out var q)
                    && int.TryParse(Valor(sistema), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out noSistema))
                    quantidade = q;
                else
                    Problema($"quantidade inválida (\"{Valor(contado)}\"). Use um número inteiro.");
            }

            long? Dinheirinho(int coluna, string rotulo)
            {
                var texto = Valor(coluna);
                if (texto.Length == 0) return null;
                if (Dinheiro.TentarConverter(texto, out var centavos) && centavos >= 0) return centavos == 0 ? null : centavos;
                Problema($"{rotulo} inválido (\"{texto}\"). Exemplo: 12,50");
                return null;
            }

            lidas.Add(new LinhaContada(numero, id, produto, Valor(tamanho), noSistema, quantidade,
                Dinheirinho(custo, ColunaCusto), Dinheirinho(varejo, ColunaVarejo)));
        }
        return new AnaliseDeContagem(lidas, problemas);
    }

    /// <summary>Compara a planilha com o estoque de agora.</summary>
    public static PlanoDeContagem Planejar(AnaliseDeContagem analise, IEnumerable<Produto> estoque)
    {
        static string N(string t) => t.Replace(" ", "").ToUpperInvariant();

        var produtos = estoque.ToDictionary(p => p.Id);
        var quantidades = new List<MudancaDeQuantidade>();
        var custos = new List<MudancaDeValor>();
        var precos = new List<MudancaDeValor>();
        var problemas = analise.Problemas.ToList();

        foreach (var grupo in analise.Linhas.GroupBy(l => l.ProdutoId))
        {
            var primeira = grupo.First();
            if (!produtos.TryGetValue(grupo.Key, out var p) || grupo.Any(l => N(l.Nome) != N(p.Nome)))
            {
                problemas.Add(new(primeira.Linha, $"{primeira.Nome}: não confere com o produto nº {grupo.Key} do estoque. Gere a planilha de novo."));
                continue;
            }

            foreach (var l in grupo.Where(l => l.Contado is not null))
            {
                var t = p.Tamanhos.FirstOrDefault(t => l.Tamanho.Length == 0
                    ? t.EhSemTamanho
                    : string.Equals(t.Tamanho, l.Tamanho, StringComparison.OrdinalIgnoreCase));
                if (t is null)
                    problemas.Add(new(l.Linha, $"{p.Nome}: não tem o tamanho \"{l.Tamanho}\"."));
                else if (t.Estoque == l.Contado)
                    continue;
                else if (t.Estoque != l.NoSistema)
                    problemas.Add(new(l.Linha, $"{p.Nome} {l.Tamanho}: o estoque mudou de {l.NoSistema} para {t.Estoque} depois que a planilha foi gerada. Gere de novo e confira."));
                else
                    quantidades.Add(new(p.Id, p.Nome, t.EhSemTamanho ? "" : t.Tamanho, t.Estoque, l.Contado!.Value));
            }

            // Custo e preço são do produto, mas aparecem em cada linha de tamanho: vale a célula que foi alterada.
            void Valor(Func<LinhaContada, long?> ler, long atual, List<MudancaDeValor> destino, string rotulo)
            {
                var novos = grupo.Select(ler).Where(v => v is not null && v != atual).Select(v => v!.Value).Distinct().ToList();
                if (novos.Count == 1) destino.Add(new(p.Id, p.Nome, atual, novos[0]));
                else if (novos.Count > 1) problemas.Add(new(primeira.Linha, $"{p.Nome}: há mais de um {rotulo} diferente entre os tamanhos."));
            }
            Valor(l => l.CustoCentavos, p.PrecoCustoCentavos, custos, "preço de custo");
            Valor(l => l.VarejoCentavos, p.PrecoVendaCentavos, precos, "preço de varejo");
        }
        return new PlanoDeContagem(quantidades, custos, precos, problemas);
    }
}
