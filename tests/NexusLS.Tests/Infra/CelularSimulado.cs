using System.Globalization;
using System.Text.Json.Nodes;
using NexusLS.Core.Importacao.Erp;

namespace NexusLS.Tests.Infra;

/// <summary>
/// O Nexus Mobile, simulado. NÃO usa o código do app (que é só para Android e não entra no projeto de testes): replica o
/// formato que ele lê (LeitorErpFirebase) e grava (EnviadorDeVenda) no Firebase do ERP. Se o app mudar esse formato,
/// este arquivo precisa mudar junto.
/// </summary>
internal sealed class CelularSimulado
{
    private readonly FirestoreSimulado _nuvem;
    private readonly string _empresa;
    private int _contador;

    public CelularSimulado(FirestoreSimulado nuvem, string empresa = FirestoreSimulado.EmpresaSim) { _nuvem = nuvem; _empresa = empresa; }

    public sealed record ProdutoVisto(string Id, string Nome, Dictionary<string, int> Grade, long PrecoCentavos)
    {
        public int Total => Grade.Values.Sum();
    }
    public sealed record VendaVista(string Id, string Numero, long TotalCentavos, string Forma, string Cliente, string Origem, int Itens);

    /// <summary>O que o celular tem na tela depois de "atualizar": produtos e vendas lidos da nuvem (como o app converte).</summary>
    public List<ProdutoVisto> Produtos { get; private set; } = new();
    public List<VendaVista> Vendas { get; private set; } = new();

    public async Task AtualizarAsync()
    {
        var produtos = await _nuvem.LerAsync("produtos", "atualizadoEm", null, int.MaxValue);
        Produtos = produtos.Select(d =>
        {
            var c = d.Campos;
            var nome = c["nome"]?.GetValue<string>();
            if (nome is null) return null;
            var grade = new Dictionary<string, int>();
            if (c["gradeTamanhos"] is JsonObject g)
                foreach (var (tam, q) in g) grade[tam] = (int)Math.Round(q!.GetValue<double>());
            if (grade.Count == 0) grade["U"] = Math.Max(0, (int)Math.Round(c["estoqueTotal"]?.GetValue<double>() ?? 0));
            return new ProdutoVisto(d.Id, nome, grade, (long)Math.Round((c["precoVarejo"]?.GetValue<double>() ?? 0) * 100));
        }).Where(x => x is not null).Select(x => x!).ToList();

        var vendas = await _nuvem.LerAsync("vendas", "dataHoraVenda", null, int.MaxValue);
        Vendas = vendas.Where(d => !string.Equals(d.Campos["status"]?.GetValue<string>(), "cancelada", StringComparison.OrdinalIgnoreCase))
            .Select(d => new VendaVista(d.Id,
                d.Campos["numeroVenda"]?.GetValue<string>() ?? "",
                (long)Math.Round((d.Campos["total"]?.GetValue<double>() ?? 0) * 100),
                d.Campos["formaPagamento"]?.GetValue<string>() ?? "",
                (d.Campos["cliente"] as JsonObject)?["nome"]?.GetValue<string>() ?? "",
                d.Campos["origem"]?.GetValue<string>() ?? "",
                (d.Campos["itens"] as JsonArray)?.Count ?? 0)).ToList();
    }

    /// <summary>
    /// Vende uma linha (um produto, um tamanho), como o EnviadorDeVenda: cria a venda (nunca sobrescreve), baixa o estoque por
    /// incremento atômico e deixa a linha no Kardex, tudo numa operação. Vende em cima do que o celular VÊ (pode estar velho).
    /// </summary>
    public async Task VenderAsync(ProdutoVisto produto, string tamanho, int quantidade, string formaCodigo, string cliente, DateTime agora)
    {
        var temTamanho = !string.IsNullOrWhiteSpace(tamanho) && tamanho != "U";
        var guid = Guid.NewGuid();
        var docId = guid.ToString("D");
        var iso = agora.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        var numero = "MB-" + agora.ToString("yyMMddHHmmss", CultureInfo.InvariantCulture) + (++_contador).ToString("D3", CultureInfo.InvariantCulture);
        var total = produto.PrecoCentavos * quantidade / 100.0;
        var preco = produto.PrecoCentavos / 100.0;

        var venda = new Dictionary<string, object?>
        {
            ["numeroVenda"] = numero,
            ["dataHoraVenda"] = iso, // o app grava como TEXTO (stringValue), não como timestamp
            ["itens"] = new List<object?>
            {
                new Dictionary<string, object?>
                {
                    ["id"] = produto.Id, ["nome"] = produto.Nome, ["referencia"] = "", ["tamanho"] = temTamanho ? tamanho : "",
                    ["quantidade"] = (long)quantidade, ["precoUnitario"] = preco, ["subtotal"] = total
                }
            },
            ["subtotal"] = total, ["desconto"] = 0.0, ["tipoDesconto"] = "reais", ["total"] = total,
            ["formaPagamento"] = formaCodigo,
            ["infoPagamento"] = new Dictionary<string, object?> { ["valorEntregue"] = total, ["troco"] = 0.0, ["parcelas"] = 1L, ["taxaPercentual"] = 0.0 },
            ["tipoVenda"] = "varejo", ["origemVenda"] = "pdv",
            ["cliente"] = new Dictionary<string, object?> { ["nome"] = string.IsNullOrWhiteSpace(cliente) ? "Consumidor Final" : cliente },
            ["operador"] = "Celular", ["operadorId"] = null, ["unidadeId"] = "matriz", ["empresaId"] = _empresa,
            ["criadoEm"] = iso, ["origem"] = "nexus-mobile", ["nexusGuid"] = docId
        };

        var baixas = new Dictionary<string, double> { ["estoqueTotal"] = -quantidade };
        if (temTamanho) baixas[$"gradeTamanhos.{tamanho}"] = -quantidade;
        var movimentada = new Dictionary<string, object?>();
        if (temTamanho) movimentada[tamanho] = (long)quantidade;

        var kardex = new Dictionary<string, object?>
        {
            ["tipo"] = "SAIDA_VENDA", ["produtoId"] = produto.Id, ["produtoNome"] = produto.Nome, ["referencia"] = "",
            ["quantidade"] = (long)-quantidade, ["gradeMovimentada"] = movimentada,
            ["origem"] = "Estoque Loja (Celular)", ["destino"] = $"Venda {numero}", ["motivo"] = $"Venda {numero}",
            ["justificativa"] = "Movimento gerado pelo Nexus Mobile", ["vendaId"] = docId,
            ["responsavel"] = new Dictionary<string, object?> { ["nome"] = "Celular" }, ["empresaId"] = _empresa, ["criadoEm"] = iso
        };

        await _nuvem.GravarAsync(new[]
        {
            new DocumentoGravacaoErp($"empresas/{_empresa}/vendas/{docId}", venda, venda.Keys.ToArray(), true),
            new DocumentoGravacaoErp($"empresas/{_empresa}/produtos/{produto.Id}", new Dictionary<string, object?> { ["atualizadoEm"] = iso }, new[] { "atualizadoEm" }, false, baixas),
            new DocumentoGravacaoErp($"empresas/{_empresa}/movimentacoes_estoque/mb-{guid:N}", kardex, kardex.Keys.ToArray(), true)
        });
    }
}
