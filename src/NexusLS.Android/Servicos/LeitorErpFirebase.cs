using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Servicos;

/// <summary>
/// Lê produtos e vendas direto do Firebase do ERP PDV Life pela API REST do Firestore.
/// Aqui é SOMENTE LEITURA (apenas :runQuery). A única escrita do celular no ERP é a venda, em EnviadorDeVenda.
/// </summary>
public static class LeitorErpFirebase
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private static readonly HashSet<string> VendasConhecidas = [];
    private static bool _primeiraLeituraConcluida;
    private static string _ultimaAssinatura = "";

    // Leitura incremental: cada leitura completa gasta uma leitura do Firebase por documento (cobrado). Depois da primeira, só se busca o
    // que mudou desde a última vez; tudo o que já veio fica guardado aqui. De tempos em tempos relê tudo, para tirar vendas antigas e conferir.
    private static readonly Dictionary<string, ProdutoMobile> ProdutosPorId = [];
    private static readonly Dictionary<string, VendaMobile> VendasPorId = [];
    private static readonly Dictionary<string, ClienteMobile> ClientesPorId = [];
    private static DateTime? _cursorUtc;
    private static DateTime _ultimaCompleta = DateTime.MinValue;
    private static readonly TimeSpan Folga = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RelerTudoACada = TimeSpan.FromMinutes(30);
    private static readonly SemaphoreSlim Trava = new(1, 1);
    // Hora do servidor (cabeçalho Date) na primeira resposta deste ciclo: o cursor não depende do relógio do celular.
    private static DateTime? _horaServidorDoCiclo;

    public sealed record ResultadoSync(bool Sucesso, string Mensagem, int ProdutosLidos, int VendasLidas, List<VendaMobile> NovasVendas);

    public static async Task<ResultadoSync> SincronizarAgoraAsync(bool notificarNovas = true, CancellationToken ct = default)
    {
        if (!NuvemDaLoja.Entrou || NuvemDaLoja.Pareamento is not { } cfg)
            return new(false, "Não conectado ao Firebase do ERP.", 0, 0, []);

        if (!await Trava.WaitAsync(0, ct))
            return new(true, "Sincronização já em andamento.", 0, 0, []);

        try
        {
            var token = await NuvemDaLoja.ObterIdTokenAsync(false, ct);
            if (string.IsNullOrEmpty(token))
                return new(false, "Sessão expirada. Entre novamente na conta do ERP.", 0, 0, []);

            var inicio = DateTime.UtcNow;
            _horaServidorDoCiclo = null;
            var completa = _cursorUtc is null || inicio - _ultimaCompleta >= RelerTudoACada;
            List<(string Id, JsonObject Campos)> docsProdutos, docsVendas, docsClientes;
            if (completa)
            {
                // Produtos: todos (de 300 em 300, até 5.000). Vendas: os últimos 40 dias (cobre "mês" e "7 dias" completos), até 3.000.
                docsProdutos = await LerTudoAsync(cfg.ProjectId, cfg.LojaId, "produtos", null, null, 5000, token, ct);
                var desde = DateTime.UtcNow.Date.AddDays(-40);
                docsVendas = await LerTudoAsync(cfg.ProjectId, cfg.LojaId, "vendas", "criadoEm", desde, 3000, token, ct);
                docsClientes = await LerTudoAsync(cfg.ProjectId, cfg.LojaId, "clientes", null, null, 2000, token, ct);
                ProdutosPorId.Clear();
                VendasPorId.Clear();
                ClientesPorId.Clear();
            }
            else
            {
                // Só o que mudou desde a última leitura. Venda feita por um PC sem internet e enviada depois traz "atualizadoEm" novo.
                var d = _cursorUtc!.Value;
                docsProdutos = await LerTudoAsync(cfg.ProjectId, cfg.LojaId, "produtos", "atualizadoEm", d, 5000, token, ct);
                var porCriacao = await LerTudoAsync(cfg.ProjectId, cfg.LojaId, "vendas", "criadoEm", d, 3000, token, ct);
                var porAtualizacao = await LerTudoAsync(cfg.ProjectId, cfg.LojaId, "vendas", "atualizadoEm", d, 3000, token, ct);
                docsVendas = porCriacao.Concat(porAtualizacao).GroupBy(x => x.Id).Select(g => g.First()).ToList();
                docsClientes = await LerTudoAsync(cfg.ProjectId, cfg.LojaId, "clientes", "atualizadoEm", d, 2000, token, ct);
            }

            // Um documento com campo fora do formato é pulado (e anotado); não derruba a sincronização inteira.
            var pulados = 0;
            foreach (var doc in docsProdutos)
            {
                if (Converter(doc.Id, "produto", () => ConverterProduto(doc), ref pulados) is { } p) ProdutosPorId[doc.Id] = p; else ProdutosPorId.Remove(doc.Id);
            }
            foreach (var doc in docsClientes)
            {
                if (Converter(doc.Id, "cliente", () => ConverterCliente(doc), ref pulados) is { } cl) ClientesPorId[doc.Id] = cl; else ClientesPorId.Remove(doc.Id);
            }
            var vendasComDocId = new List<(string DocId, VendaMobile Venda)>();
            foreach (var doc in docsVendas)
            {
                if (Converter(doc.Id, "venda", () => ConverterVenda(doc.Id, doc.Campos), ref pulados) is { } v) { VendasPorId[doc.Id] = v; vendasComDocId.Add((doc.Id, v)); }
                else VendasPorId.Remove(doc.Id); // cancelada, sem data ou fora do formato
            }
            var limite = DateTime.Now.Date.AddDays(-40);
            foreach (var velha in VendasPorId.Where(x => x.Value.DataHora < limite).Select(x => x.Key).ToList()) VendasPorId.Remove(velha);
            _cursorUtc = (_horaServidorDoCiclo ?? inicio) - Folga;
            if (completa) _ultimaCompleta = inicio;
            var produtos = ProdutosPorId.Values.ToList();

            var novas = new List<VendaMobile>();
            foreach (var (docId, venda) in vendasComDocId)
            {
                if (VendasConhecidas.Add(docId) && _primeiraLeituraConcluida)
                    novas.Add(venda);
            }
            _primeiraLeituraConcluida = true;

            var todasVendas = VendasPorId.Values.OrderByDescending(v => v.DataHora).ToList();
            var clientes = ClientesPorId.Values.ToList();
            var assinatura = $"{produtos.Count}|{produtos.Sum(p => p.EstoqueTotal)}|{todasVendas.Count}|{todasVendas.Sum(v => v.Total)}|{clientes.Count}|{(todasVendas.Count > 0 ? todasVendas[0].Id : 0)}|{string.Concat(produtos.Select(p => p.VersaoServidor)).GetHashCode()}|{todasVendas.Sum(v => v.Acrescimo)}";

            if (assinatura != _ultimaAssinatura)
            {
                _ultimaAssinatura = assinatura;
                DadosLocais.AplicarDadosDoErp(produtos, todasVendas, clientes);
            }

            if (notificarNovas && AjustesApp.NotificarVendas)
            {
                foreach (var nova in novas.Take(3))
                    NotificadorVendasAndroid.NotificarNovaVenda(nova);
            }

            var aviso = pulados > 0 ? $" · {pulados} registro(s) fora do formato ignorado(s)" : "";
            return new(true, $"Sincronizado ({produtos.Count} produtos · {todasVendas.Count} vendas){aviso}", produtos.Count, todasVendas.Count, novas);
        }
        catch (HttpRequestException)
        {
            return new(false, "Sem internet para falar com o Firebase do ERP.", 0, 0, []);
        }
        catch (TaskCanceledException)
        {
            return new(false, "O Firebase demorou para responder.", 0, 0, []);
        }
        catch (Exception ex)
        {
            return new(false, ex.Message, 0, 0, []);
        }
        finally
        {
            Trava.Release();
        }
    }

    private static T? Converter<T>(string id, string tipo, Func<T?> converter, ref int pulados) where T : class
    {
        try { return converter(); }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or OverflowException or ArgumentException)
        {
            pulados++;
            RegistroDeFalhas.Gravar($"ler {tipo} {id} do Firebase (campo fora do formato)", ex);
            return null;
        }
    }

    /// <summary>Venda que este celular acabou de enviar: não vira notificação de "nova venda" na próxima leitura.</summary>
    public static void MarcarVendaPropria(string docId) => VendasConhecidas.Add(docId);

    public static void ResetarEstado()
    {
        VendasConhecidas.Clear();
        _primeiraLeituraConcluida = false;
        _ultimaAssinatura = "";
        ProdutosPorId.Clear();
        VendasPorId.Clear();
        ClientesPorId.Clear();
        _cursorUtc = null;
        _ultimaCompleta = DateTime.MinValue;
    }

    /// <summary>
    /// Lê a coleção inteira em páginas, continuando do último documento da página anterior (cursor).
    /// Não usa "offset": o Firestore cobra os documentos pulados, e cada página releria todas as anteriores.
    /// </summary>
    private static async Task<List<(string Id, JsonObject Campos)>> LerTudoAsync(
        string projeto, string empresa, string colecao, string? ordenarDescPor, DateTime? aPartirDe, int maximo, string token, CancellationToken ct)
    {
        const int Pagina = 300;
        var todos = new List<(string Id, JsonObject Campos)>();
        JsonArray? cursor = null;
        while (todos.Count < maximo)
        {
            var (lote, proximo) = await RunQueryAsync(projeto, empresa, colecao, ordenarDescPor, Pagina, token, ct, cursor, aPartirDe);
            todos.AddRange(lote);
            if (lote.Count < Pagina || proximo is null) break;
            cursor = proximo;
        }
        return todos;
    }

    private static async Task<(List<(string Id, JsonObject Campos)> Lote, JsonArray? Cursor)> RunQueryAsync(
        string projeto, string empresa, string colecao, string? ordenarDescPor, int limite, string token, CancellationToken ct,
        JsonArray? depoisDe = null, DateTime? aPartirDe = null)
    {
        var consulta = new JsonObject
        {
            ["from"] = new JsonArray(new JsonObject { ["collectionId"] = colecao }),
            ["limit"] = limite
        };
        if (aPartirDe is { } desde && !string.IsNullOrEmpty(ordenarDescPor))
        {
            consulta["where"] = new JsonObject
            {
                ["fieldFilter"] = new JsonObject
                {
                    ["field"] = new JsonObject { ["fieldPath"] = ordenarDescPor },
                    ["op"] = "GREATER_THAN_OR_EQUAL",
                    ["value"] = new JsonObject { ["timestampValue"] = desde.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) }
                }
            };
        }
        // Ordem estável (campo + id do documento) para o cursor continuar exatamente de onde parou.
        var ordem = new JsonArray();
        if (!string.IsNullOrEmpty(ordenarDescPor))
            ordem.Add(new JsonObject { ["field"] = new JsonObject { ["fieldPath"] = ordenarDescPor }, ["direction"] = "DESCENDING" });
        ordem.Add(new JsonObject
        {
            ["field"] = new JsonObject { ["fieldPath"] = "__name__" },
            ["direction"] = string.IsNullOrEmpty(ordenarDescPor) ? "ASCENDING" : "DESCENDING"
        });
        consulta["orderBy"] = ordem;
        if (depoisDe is not null)
            consulta["startAt"] = new JsonObject { ["values"] = depoisDe.DeepClone(), ["before"] = false };

        var corpo = new JsonObject { ["structuredQuery"] = consulta }.ToJsonString();
        var url = $"https://firestore.googleapis.com/v1/projects/{Uri.EscapeDataString(projeto)}/databases/(default)/documents/empresas/{Uri.EscapeDataString(empresa)}:runQuery";

        for (int tentativa = 1; tentativa <= 2; tentativa++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(corpo, Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await Http.SendAsync(req, ct);
            var texto = await resp.Content.ReadAsStringAsync(ct);
            if (_horaServidorDoCiclo is null && resp.Headers.Date is { } hora) _horaServidorDoCiclo = hora.UtcDateTime;

            if (resp.StatusCode == HttpStatusCode.Unauthorized && tentativa == 1)
            {
                var renovado = await NuvemDaLoja.ObterIdTokenAsync(true, ct);
                if (!string.IsNullOrEmpty(renovado)) { token = renovado; continue; }
            }

            if (resp.StatusCode == HttpStatusCode.Forbidden)
                throw new InvalidOperationException("Permissão negada pelas regras do Firebase do ERP para este usuário.");
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"Erro ao ler {colecao} do Firebase ({(int)resp.StatusCode}).");

            var lista = new List<(string, JsonObject)>();
            JsonArray? proximo = null;
            if (JsonNode.Parse(texto) is JsonArray arr)
            {
                foreach (var item in arr)
                {
                    if (item?["document"] is not JsonObject doc) continue;
                    var nome = doc["name"]?.GetValue<string>() ?? "";
                    var id = nome.Contains('/') ? nome[(nome.LastIndexOf('/') + 1)..] : nome;
                    var bruto = doc["fields"] as JsonObject;
                    var campos = DecodificarCampos(bruto);
                    if (doc["updateTime"] is JsonValue ut) campos["__updateTime"] = ut.GetValue<string>();
                    lista.Add((id, campos));

                    // Cursor = valor do campo de ordem (como veio do Firestore) + nome completo do documento.
                    proximo = new JsonArray();
                    if (!string.IsNullOrEmpty(ordenarDescPor))
                    {
                        if (bruto?[ordenarDescPor] is not JsonObject valorBruto) { proximo = null; continue; }
                        proximo.Add(valorBruto.DeepClone());
                    }
                    proximo.Add(new JsonObject { ["referenceValue"] = nome });
                }
            }
            return (lista, proximo);
        }
        return ([], null);
    }

    private static ProdutoMobile? ConverterProduto((string Id, JsonObject Campos) doc)
    {
        var c = doc.Campos;
        var nome = Texto(c, "nome");
        if (string.IsNullOrWhiteSpace(nome)) return null;
        if (Booleano(c, "ativo") == false) return null;

        var grade = new Dictionary<string, int>();
        if (c["gradeTamanhos"] is JsonObject g)
        {
            foreach (var (tam, val) in g)
                grade[tam.Trim()] = Math.Max(0, (int)Math.Round(Numero(val)));
        }
        if (grade.Count == 0)
            grade["U"] = Math.Max(0, (int)Math.Round(Numero(c["estoqueTotal"])));

        return new ProdutoMobile(
            Texto(c, "referencia") ?? doc.Id[..Math.Min(6, doc.Id.Length)],
            Texto(c, "codigoBarras") ?? "",
            nome,
            Texto(c, "categoria") ?? "Geral",
            (decimal)Numero(c["precoVarejo"]),
            (decimal)Numero(c["custoUnitario"]),
            Math.Max(1, (int)Math.Round(Numero(c["estoqueMinimo"]))),
            0,
            grade,
            doc.Id,
            (decimal)Numero(c["precoAtacado"]),
            (Booleano(c, "venderSemBaixa") ?? Booleano(c, "semBaixaEstoque")) == true,
            Texto(c, "__updateTime"));
    }

    private static ClienteMobile? ConverterCliente((string Id, JsonObject Campos) doc)
    {
        var c = doc.Campos;
        var nome = Texto(c, "nome");
        if (string.IsNullOrWhiteSpace(nome)) return null;
        if (Booleano(c, "ativo") == false) return null;

        var tel = Texto(c, "telefone") ?? Texto(c, "whatsapp") ?? Texto(c, "celular") ?? "";
        var docNum = Texto(c, "documento") ?? Texto(c, "cpf") ?? Texto(c, "cnpj") ?? "";
        var atacado = (Booleano(c, "atacado") ?? Booleano(c, "precoAtacado")) == true
            || string.Equals(Texto(c, "tipoPreco"), "atacado", StringComparison.OrdinalIgnoreCase);

        return new ClienteMobile(
            doc.Id,
            nome,
            tel,
            docNum,
            atacado,
            (decimal)Numero(c["limiteCredito"]),
            (decimal)Numero(c["saldoDevedor"]));
    }

    private static VendaMobile? ConverterVenda(string docId, JsonObject c)
    {
        if (string.Equals(Texto(c, "status"), "cancelada", StringComparison.OrdinalIgnoreCase))
            return null;

        // Sem data não dá para saber o dia: não entra (antes virava "venda de hoje" e inflava o dia).
        if ((LerData(c, "dataHoraVenda") ?? LerData(c, "criadoEm")) is not { } data) return null;
        var forma = TraduzirForma(Texto(c, "formaPagamento"));
        if (c["infoPagamento"] is JsonObject info && info["partes"] is JsonArray partes && partes.Count > 1)
            forma = "Dividido: " + string.Join(" + ", partes.OfType<JsonObject>().Select(pt => TraduzirForma(Texto(pt, "forma"))).Distinct());
        var clienteNome = (c["cliente"] as JsonObject) is { } cli ? Texto(cli, "nome") : Texto(c, "clienteNome");
        var origemTxt = Texto(c, "origem");
        var origem = string.Equals(origemTxt, "nexus-ls", StringComparison.OrdinalIgnoreCase) ? "Nexus PC"
            : string.Equals(origemTxt, "nexus-mobile", StringComparison.OrdinalIgnoreCase) ? "Celular" : "ERP Loja";

        var itens = new List<ItemVendaMobile>();
        if (c["itens"] is JsonArray arr)
        {
            foreach (var node in arr.OfType<JsonObject>())
            {
                var nomeItem = Texto(node, "nome") ?? "Produto";
                var tam = Texto(node, "tamanho");
                if (!string.IsNullOrWhiteSpace(tam) && !tam.Equals("Sem tamanho", StringComparison.OrdinalIgnoreCase))
                    nomeItem = $"{nomeItem} · {tam}";
                var qtd = Math.Max(1, (int)Math.Round(Numero(node["quantidade"])));
                var unit = (decimal)Numero(node["precoUnitario"]);
                // O subtotal gravado manda (preço editado no celular/PC); sem ele, quantidade × preço.
                decimal? subGravado = node["subtotal"] is not null ? Math.Round((decimal)Numero(node["subtotal"]), 2) : null;
                if (subGravado <= 0m) subGravado = null;
                if (unit <= 0 && subGravado is { } sg) unit = Math.Round(sg / qtd, 2);
                itens.Add(new ItemVendaMobile(nomeItem, qtd, unit, subGravado, Texto(node, "id") ?? Texto(node, "produtoId"), tam));
            }
        }

        if (itens.Count == 0)
        {
            var tot = (decimal)Numero(c["total"]);
            if (tot <= 0) return null;
            itens.Add(new ItemVendaMobile("Venda na loja", 1, tot));
        }

        var desconto = (decimal)Numero(c["desconto"]);
        // Total gravado (já com o acréscimo do cartão de crédito); o acréscimo é o que passa de itens − desconto.
        decimal? totalGravado = c["total"] is not null && Numero(c["total"]) > 0 ? Math.Round((decimal)Numero(c["total"]), 2) : null;
        var somaItens = itens.Sum(i => i.Subtotal);
        var acrescimo = totalGravado is { } tg ? Math.Max(0m, tg - (somaItens - desconto)) : 0m;
        var parcelas = c["infoPagamento"] is JsonObject infoP ? Math.Max(1, (int)Math.Round(Numero(infoP["parcelas"]))) : 1;
        var telCli = (c["cliente"] as JsonObject) is { } cliTel ? Texto(cliTel, "telefone") : null;
        var idNum = c["nexusVendaId"] is JsonValue nv && (int)Numero(nv) > 0 ? (int)Numero(nv) : IdDaVenda(docId);
        return new VendaMobile(
            idNum,
            string.IsNullOrWhiteSpace(clienteNome) ? "Cliente balcão" : clienteNome,
            forma,
            data.ToString("HH:mm"),
            origem,
            data,
            itens,
            Desconto: desconto,
            Acrescimo: acrescimo,
            Parcelas: parcelas,
            TelefoneCliente: telCli,
            DocId: docId,
            TotalGravado: totalGravado);
    }

    /// <summary>
    /// Número curto da venda tirado do id do documento. Sempre o mesmo para o mesmo id (em qualquer celular e a cada abertura);
    /// 6 dígitos, para quase nunca repetir. (Antes usava GetHashCode, que muda a cada abertura do app.)
    /// </summary>
    public static int IdDaVenda(string docId)
    {
        uint h = 2166136261;
        foreach (var ch in docId) { h ^= ch; h *= 16777619; }
        return (int)(h % 900000) + 100000;
    }

    private static string TraduzirForma(string? raw) => (raw ?? "").Trim().ToLowerInvariant() switch
    {
        "pix" => "Pix",
        "dinheiro" => "Dinheiro",
        "credito" or "cartão crédito" or "cartao_credito" or "cartao credito" => "Cartão crédito",
        "debito" or "cartão débito" or "cartao_debito" or "cartao debito" => "Cartão débito",
        "a_prazo" or "a prazo" or "crediario" or "crediário" or "prazo" => "A prazo",
        "cheque" => "Cheque",
        "vale_troca" or "vale troca" => "Vale-troca",
        _ => string.IsNullOrWhiteSpace(raw) ? "Pix" : raw
    };

    private static JsonObject DecodificarCampos(JsonObject? campos)
    {
        var o = new JsonObject();
        if (campos is null) return o;
        foreach (var (k, v) in campos) o[k] = DecodificarValor(v as JsonObject);
        return o;
    }

    private static JsonNode? DecodificarValor(JsonObject? v)
    {
        if (v is null) return null;
        if (v["stringValue"] is { } s) return JsonValue.Create(s.GetValue<string>());
        if (v["integerValue"] is { } i) return JsonValue.Create(long.Parse(i.GetValue<string>(), CultureInfo.InvariantCulture));
        if (v["doubleValue"] is { } d) return JsonValue.Create(d.GetValue<double>());
        if (v["booleanValue"] is { } b) return JsonValue.Create(b.GetValue<bool>());
        if (v["timestampValue"] is { } t) return JsonValue.Create(t.GetValue<string>());
        if (v["mapValue"] is JsonObject m) return DecodificarCampos(m["fields"] as JsonObject);
        if (v["arrayValue"] is JsonObject a && a["values"] is JsonArray vals)
        {
            var outArr = new JsonArray();
            foreach (var item in vals) outArr.Add(DecodificarValor(item as JsonObject));
            return outArr;
        }
        return null;
    }

    /// <summary>Texto do campo; número ou verdadeiro/falso viram texto (um código de barras gravado como número não pode derrubar a leitura).</summary>
    private static string? Texto(JsonObject c, string campo)
    {
        if (c[campo] is not JsonValue v) return null;
        if (v.TryGetValue<string>(out var s)) return s.Trim();
        if (v.TryGetValue<long>(out var l)) return l.ToString(CultureInfo.InvariantCulture);
        if (v.TryGetValue<double>(out var d)) return d.ToString(CultureInfo.InvariantCulture);
        if (v.TryGetValue<bool>(out var b)) return b ? "true" : "false";
        return null;
    }
    private static bool? Booleano(JsonObject c, string campo) => c[campo] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;

    private static double Numero(JsonNode? n)
    {
        if (n is not JsonValue v) return 0;
        if (v.TryGetValue<double>(out var d)) return d;
        if (v.TryGetValue<long>(out var l)) return l;
        if (v.TryGetValue<string>(out var s) && double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var p)) return p;
        return 0;
    }

    private static DateTime? LerData(JsonObject c, string campo)
    {
        var s = Texto(c, campo);
        if (string.IsNullOrEmpty(s)) return null;
        return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var dt)
            ? dt.ToLocalTime()
            : null;
    }
}
