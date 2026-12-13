using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Servicos;

/// <summary>
/// Manda a venda feita no celular para o Firebase do ERP, no MESMO formato que o Nexus do PC usa
/// (docs/FIREBASE_MESMO_BANCO_DO_ERP.md). Assim o PC da loja e os outros apps recebem a venda como qualquer outra.
/// Numa única operação (tudo ou nada): cria a venda (nunca sobrescreve), baixa o estoque por incremento atômico
/// (nunca regrava o saldo, que o PC também mexe) e deixa a linha no Kardex.
/// É a ÚNICA escrita do celular no Firebase do ERP.
/// </summary>
public static class EnviadorDeVenda
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    public sealed record Resultado(bool Sucesso, string Mensagem, string? DocId = null);

    public static string CodigoForma(string forma) => forma switch
    {
        "Pix" => "pix",
        "Dinheiro" => "dinheiro",
        "Cartão crédito" => "cartao_credito",
        "Cartão débito" => "cartao_debito",
        _ => "dinheiro"
    };

    public static async Task<Resultado> EnviarAsync(string cliente, ProdutoMobile produto, string tamanho, int quantidade, string forma, DateTime agora, CancellationToken ct = default)
    {
        if (!NuvemDaLoja.Entrou || NuvemDaLoja.Pareamento is not { } cfg)
            return new(false, "Conecte ao Firebase do ERP primeiro (Ajustes).");
        if (string.IsNullOrWhiteSpace(produto.Id))
            return new(false, "Este produto ainda não veio do Firebase. Atualize os dados e tente de novo.");
        if (quantidade <= 0) return new(false, "Quantidade inválida.");

        var temTamanho = !string.IsNullOrWhiteSpace(tamanho) && tamanho != "U";
        var guid = Guid.NewGuid();
        var docId = guid.ToString("D");
        var utc = agora.ToUniversalTime();
        var numero = "MB-" + agora.ToString("yyMMddHHmmss", CultureInfo.InvariantCulture);
        var total = produto.PrecoVenda * quantidade;
        var empresa = cfg.LojaId;
        var @base = $"projects/{cfg.ProjectId}/databases/(default)/documents";
        var nomeCliente = string.IsNullOrWhiteSpace(cliente) ? "Consumidor Final" : cliente.Trim();

        var venda = new JsonObject
        {
            ["numeroVenda"] = Texto(numero),
            ["dataHoraVenda"] = Texto(Iso(utc)),
            ["itens"] = Lista(Mapa(new()
            {
                ["id"] = Texto(produto.Id),
                ["nome"] = Texto(produto.Nome),
                ["referencia"] = Texto(produto.Referencia),
                ["tamanho"] = Texto(temTamanho ? tamanho : ""),
                ["quantidade"] = Inteiro(quantidade),
                ["precoUnitario"] = Numero((double)produto.PrecoVenda),
                ["subtotal"] = Numero((double)total)
            })),
            ["subtotal"] = Numero((double)total),
            ["desconto"] = Numero(0),
            ["tipoDesconto"] = Texto("reais"),
            ["total"] = Numero((double)total),
            ["formaPagamento"] = Texto(CodigoForma(forma)),
            ["infoPagamento"] = Mapa(new()
            {
                ["valorEntregue"] = Numero((double)total),
                ["troco"] = Numero(0),
                ["parcelas"] = Inteiro(1),
                ["taxaPercentual"] = Numero(0)
            }),
            ["tipoVenda"] = Texto("varejo"),
            ["origemVenda"] = Texto("pdv"),
            ["cliente"] = Mapa(new() { ["nome"] = Texto(nomeCliente) }),
            ["operador"] = Texto("Celular"),
            ["operadorId"] = new JsonObject { ["nullValue"] = null },
            ["unidadeId"] = Texto("matriz"),
            ["empresaId"] = Texto(empresa),
            ["criadoEm"] = new JsonObject { ["timestampValue"] = Iso(utc) },
            ["origem"] = Texto("nexus-mobile"),
            ["nexusGuid"] = Texto(docId)
        };

        var baixas = new JsonArray { Transformacao("estoqueTotal", -quantidade) };
        if (temTamanho) baixas.Add(Transformacao($"gradeTamanhos.{tamanho}", -quantidade));

        var movimentada = new JsonObject();
        if (temTamanho) movimentada[tamanho] = Inteiro(quantidade);

        var kardex = new JsonObject
        {
            ["tipo"] = Texto("SAIDA_VENDA"),
            ["produtoId"] = Texto(produto.Id),
            ["produtoNome"] = Texto(produto.Nome),
            ["referencia"] = Texto(produto.Referencia),
            ["quantidade"] = Inteiro(-quantidade),
            ["gradeMovimentada"] = new JsonObject { ["mapValue"] = new JsonObject { ["fields"] = movimentada } },
            ["origem"] = Texto("Estoque Loja (Celular)"),
            ["destino"] = Texto($"Venda {numero}"),
            ["motivo"] = Texto($"Venda {numero}"),
            ["justificativa"] = Texto("Movimento gerado pelo Nexus Mobile"),
            ["vendaId"] = Texto(docId),
            ["responsavel"] = Mapa(new() { ["nome"] = Texto("Celular") }),
            ["empresaId"] = Texto(empresa),
            ["criadoEm"] = new JsonObject { ["timestampValue"] = Iso(utc) }
        };

        var escritas = new JsonArray
        {
            Criar($"{@base}/empresas/{empresa}/vendas/{docId}", venda),
            // A baixa de estoque marca o produto como atualizado agora (numa escrita só): o PC da loja só relê um produto quando
            // essa data muda, e é por ela que ele fica sabendo do novo saldo.
            new JsonObject
            {
                ["update"] = new JsonObject
                {
                    ["name"] = $"{@base}/empresas/{empresa}/produtos/{produto.Id}",
                    ["fields"] = new JsonObject { ["atualizadoEm"] = new JsonObject { ["timestampValue"] = Iso(utc) } }
                },
                ["updateMask"] = new JsonObject { ["fieldPaths"] = new JsonArray((JsonNode?)JsonValue.Create("atualizadoEm")) },
                ["updateTransforms"] = baixas,
                ["currentDocument"] = new JsonObject { ["exists"] = true }
            },
            Criar($"{@base}/empresas/{empresa}/movimentacoes_estoque/mb-{guid:N}", kardex)
        };

        var corpo = new JsonObject { ["writes"] = escritas }.ToJsonString();
        var url = $"https://firestore.googleapis.com/v1/{@base}:commit";

        try
        {
            for (var tentativa = 1; ; tentativa++)
            {
                var token = await NuvemDaLoja.ObterIdTokenAsync(tentativa > 1, ct);
                if (string.IsNullOrEmpty(token)) return new(false, "Sessão expirada. Entre novamente na conta do ERP.");
                using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var resp = await Http.SendAsync(req, ct);
                var texto = await resp.Content.ReadAsStringAsync(ct);
                if (resp.StatusCode == HttpStatusCode.Unauthorized && tentativa == 1) continue;
                if (resp.IsSuccessStatusCode) return new(true, "Venda enviada para a loja.", docId);
                if (resp.StatusCode == HttpStatusCode.Forbidden || texto.Contains("PERMISSION_DENIED", StringComparison.Ordinal))
                    return new(false, "O Firebase não deixou gravar com este usuário (regras de permissão). A venda NÃO foi feita.");
                if (texto.Contains("NOT_FOUND", StringComparison.Ordinal))
                    return new(false, "O produto não existe mais no Firebase. Atualize os dados. A venda NÃO foi feita.");
                return new(false, $"O Firebase recusou a venda ({(int)resp.StatusCode}). A venda NÃO foi feita.");
            }
        }
        catch (HttpRequestException) { return new(false, "Sem internet. A venda NÃO foi feita."); }
        catch (TaskCanceledException) { return new(false, "O Firebase demorou para responder. Confira se a venda entrou antes de repetir."); }
    }

    private static JsonObject Criar(string nome, JsonObject campos) => new()
    {
        ["update"] = new JsonObject { ["name"] = nome, ["fields"] = campos },
        ["updateMask"] = new JsonObject { ["fieldPaths"] = new JsonArray(campos.Select(c => (JsonNode?)JsonValue.Create(Caminho(c.Key))).ToArray()) },
        ["currentDocument"] = new JsonObject { ["exists"] = false }
    };

    private static JsonObject Transformacao(string campo, int delta) => new()
    {
        ["fieldPath"] = Caminho(campo),
        ["increment"] = Inteiro(delta)
    };

    /// <summary>Nome de campo fora do padrão (ex.: tamanho "36") vai entre crases no caminho do Firestore.</summary>
    private static string Caminho(string campo) =>
        string.Join(".", campo.Split('.').Select(s =>
            System.Text.RegularExpressions.Regex.IsMatch(s, "^[A-Za-z_][A-Za-z0-9_]*$") ? s : $"`{s.Replace("`", "\\`")}`"));

    private static string Iso(DateTime utc) => utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
    private static JsonObject Texto(string v) => new() { ["stringValue"] = v };
    private static JsonObject Inteiro(int v) => new() { ["integerValue"] = v.ToString(CultureInfo.InvariantCulture) };
    private static JsonObject Numero(double v) => v == Math.Floor(v)
        ? new JsonObject { ["integerValue"] = ((long)v).ToString(CultureInfo.InvariantCulture) }
        : new JsonObject { ["doubleValue"] = v };
    private static JsonObject Mapa(Dictionary<string, JsonObject> campos)
    {
        var f = new JsonObject();
        foreach (var (k, v) in campos) f[k] = v;
        return new JsonObject { ["mapValue"] = new JsonObject { ["fields"] = f } };
    }
    private static JsonObject Lista(params JsonObject[] itens) =>
        new() { ["arrayValue"] = new JsonObject { ["values"] = new JsonArray(itens.Select(i => (JsonNode?)i).ToArray()) } };
}
