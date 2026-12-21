using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using NexusLS.Android.Dados;

namespace NexusLS.Android.Servicos;

/// <summary>
/// Manda a venda feita no celular para o Firebase do ERP, no MESMO formato do Nexus do PC
/// (seção 14.3 do NEXUS_MOBILE.md / MontadorErp.Venda).
/// Numa única operação (:commit, tudo ou nada): cria a venda (exists=false, idempotente pelo mesmo Guid),
/// baixa o estoque de cada produto/tamanho por incremento atômico (pulando produtos VenderSemBaixa)
/// e grava uma linha em movimentacoes_estoque (SAIDA_VENDA) por produto.
/// </summary>
public static class EnviadorDeVenda
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };

    /// <param name="Incerto">A internet caiu ou demorou no meio: a venda PODE ter entrado. Reenviar só com o mesmo conteúdo (mesmo Guid).</param>
    public sealed record Resultado(bool Sucesso, string Mensagem, string? DocId = null, bool JaExistia = false, bool Incerto = false, bool EstoqueMudou = false);

    public sealed record PedidoEnvioVenda(
        Guid VendaGuid,
        string ClienteNome,
        ClienteMobile? Cliente,
        List<ItemCarrinho> Itens,
        ResumoCalculoVenda Calculo,
        bool Atacado,
        DateTime Agora,
        bool ConferirEstoque = false); // venda nova na tela: recusa se o produto mudou no Firebase desde a última leitura (outro aparelho vendeu)

    public static string CodigoForma(string forma) => forma switch
    {
        "Pix" => "pix",
        "Dinheiro" => "dinheiro",
        "Cartão crédito" => "cartao_credito",
        "Cartão débito" => "cartao_debito",
        "A prazo" => "prazo",
        "Cheque" => "cheque",
        "Vale-troca" => "vale_troca",
        _ => "dinheiro"
    };

    public static async Task<Resultado> EnviarAsync(PedidoEnvioVenda pedido, CancellationToken ct = default)
    {
        if (!NuvemDaLoja.Entrou || NuvemDaLoja.Pareamento is not { } cfg)
            return new(false, "Conecte ao Firebase do ERP primeiro (Ajustes).");
        if (pedido.Itens.Count == 0)
            return new(false, "Adicione pelo menos um produto.");
        if (!string.IsNullOrEmpty(pedido.Calculo.ErroValidacao))
            return new(false, pedido.Calculo.ErroValidacao);

        foreach (var it in pedido.Itens)
        {
            if (string.IsNullOrWhiteSpace(it.Produto.Id))
                return new(false, $"O produto \"{it.Produto.Nome}\" ainda não veio do Firebase. Atualize os dados e tente de novo.");
            if (it.Quantidade <= 0)
                return new(false, "Quantidade inválida.");
        }

        var docId = pedido.VendaGuid.ToString("D");
        var utc = pedido.Agora.ToUniversalTime();
        var numero = "MB-" + pedido.Agora.ToString("yyMMddHHmmss", CultureInfo.InvariantCulture);
        var empresa = cfg.LojaId;
        var @base = $"projects/{cfg.ProjectId}/databases/(default)/documents";
        var nomeCliente = !string.IsNullOrWhiteSpace(pedido.Cliente?.Nome)
            ? pedido.Cliente.Nome.Trim()
            : (string.IsNullOrWhiteSpace(pedido.ClienteNome) ? "Consumidor Final" : pedido.ClienteNome.Trim());
        var operador = AjustesApp.Operador;
        var calc = pedido.Calculo;

        var itensJson = new List<JsonObject>();
        foreach (var it in pedido.Itens)
        {
            var temTam = !string.IsNullOrWhiteSpace(it.Tamanho) && it.Tamanho != "U";
            itensJson.Add(Mapa(new()
            {
                ["id"] = Texto(it.Produto.Id),
                ["nome"] = Texto(it.Produto.Nome),
                ["referencia"] = Texto(it.Produto.Referencia),
                ["tamanho"] = Texto(temTam ? it.Tamanho : ""),
                ["quantidade"] = Inteiro(it.Quantidade),
                ["precoUnitario"] = Numero((double)it.PrecoUnitario),
                ["subtotal"] = Numero((double)it.Subtotal)
            }));
        }

        var infoPagMap = new Dictionary<string, JsonObject>
        {
            ["valorEntregue"] = Numero((double)calc.ValorEntregue),
            ["troco"] = Numero((double)calc.Troco),
            ["parcelas"] = Inteiro(calc.Parcelas),
            ["taxaPercentual"] = Numero((double)calc.TaxaPercentual)
        };

        if (calc.EhDividida && calc.Partes.Count >= 2)
        {
            var partesJson = calc.Partes.Select(p => Mapa(new()
            {
                ["forma"] = Texto(CodigoForma(p.Forma)),
                ["valor"] = Numero((double)p.ValorBase),
                ["parcelas"] = Inteiro(p.Forma == "Cartão crédito" ? p.Parcelas : 1)
            })).ToArray();
            infoPagMap["partes"] = Lista(partesJson);
        }

        var clienteMap = new Dictionary<string, JsonObject> { ["nome"] = Texto(nomeCliente) };
        if (pedido.Cliente is { } cl)
        {
            if (!string.IsNullOrWhiteSpace(cl.Id)) clienteMap["id"] = Texto(cl.Id);
            if (!string.IsNullOrWhiteSpace(cl.Documento)) clienteMap["documento"] = Texto(cl.Documento);
            if (!string.IsNullOrWhiteSpace(cl.Telefone)) clienteMap["telefone"] = Texto(cl.Telefone);
        }

        var venda = new JsonObject
        {
            ["numeroVenda"] = Texto(numero),
            ["dataHoraVenda"] = Texto(Iso(utc)),
            ["itens"] = Lista(itensJson.ToArray()),
            ["subtotal"] = Numero((double)calc.Subtotal),
            ["desconto"] = Numero((double)calc.Desconto),
            ["tipoDesconto"] = Texto("reais"),
            ["total"] = Numero((double)calc.Total),
            ["formaPagamento"] = Texto(CodigoForma(calc.FormaPrincipal)),
            ["infoPagamento"] = Mapa(infoPagMap),
            ["tipoVenda"] = Texto(pedido.Atacado ? "atacado" : "varejo"),
            ["origemVenda"] = Texto("pdv"),
            ["cliente"] = Mapa(clienteMap),
            ["operador"] = Texto(operador),
            ["operadorId"] = new JsonObject { ["nullValue"] = null },
            ["unidadeId"] = Texto("matriz"),
            ["empresaId"] = Texto(empresa),
            ["criadoEm"] = new JsonObject { ["timestampValue"] = Iso(utc) },
            ["origem"] = Texto("nexus-mobile"),
            ["nexusGuid"] = Texto(docId)
        };

        var escritas = new JsonArray
        {
            Criar($"{@base}/empresas/{empresa}/vendas/{docId}", venda)
        };

        // Agrupa baixas de estoque e Kardex por produto (pula produtos com VenderSemBaixa)
        var porProduto = pedido.Itens
            .Where(i => !i.Produto.VenderSemBaixa)
            .GroupBy(i => i.Produto.Id);

        int idxKardex = 0;
        foreach (var grupo in porProduto)
        {
            var prod = grupo.First().Produto;
            var totalQtd = grupo.Sum(x => x.Quantidade);
            var baixas = new JsonArray { Transformacao("estoqueTotal", -totalQtd) };
            var movimentada = new JsonObject();

            foreach (var tamGrupo in grupo.Where(x => !string.IsNullOrWhiteSpace(x.Tamanho) && x.Tamanho != "U").GroupBy(x => x.Tamanho))
            {
                var qTam = tamGrupo.Sum(x => x.Quantidade);
                baixas.Add(Transformacao($"gradeTamanhos.{tamGrupo.Key}", -qTam));
                movimentada[tamGrupo.Key] = Inteiro(qTam);
            }

            escritas.Add(new JsonObject
            {
                ["update"] = new JsonObject
                {
                    ["name"] = $"{@base}/empresas/{empresa}/produtos/{prod.Id}",
                    ["fields"] = new JsonObject { ["atualizadoEm"] = new JsonObject { ["timestampValue"] = Iso(utc) } }
                },
                ["updateMask"] = new JsonObject { ["fieldPaths"] = new JsonArray((JsonNode?)JsonValue.Create("atualizadoEm")) },
                ["updateTransforms"] = baixas,
                // Venda nova: só passa se o produto está igual ao que o celular leu (senão o estoque pode ter acabado em outro aparelho).
                // Venda da fila offline já aconteceu no balcão: registra mesmo assim.
                ["currentDocument"] = pedido.ConferirEstoque && !string.IsNullOrWhiteSpace(prod.VersaoServidor)
                    ? new JsonObject { ["updateTime"] = prod.VersaoServidor }
                    : new JsonObject { ["exists"] = true }
            });

            var kardex = new JsonObject
            {
                ["tipo"] = Texto("SAIDA_VENDA"),
                ["produtoId"] = Texto(prod.Id),
                ["produtoNome"] = Texto(prod.Nome),
                ["referencia"] = Texto(prod.Referencia),
                ["quantidade"] = Inteiro(-totalQtd),
                ["gradeMovimentada"] = new JsonObject { ["mapValue"] = new JsonObject { ["fields"] = movimentada } },
                ["origem"] = Texto("Estoque Loja (Celular)"),
                ["destino"] = Texto($"Venda {numero}"),
                ["motivo"] = Texto($"Venda {numero}"),
                ["justificativa"] = Texto("Movimento gerado pelo Nexus Mobile"),
                ["vendaId"] = Texto(docId),
                ["responsavel"] = Mapa(new() { ["nome"] = Texto(operador) }),
                ["empresaId"] = Texto(empresa),
                ["criadoEm"] = new JsonObject { ["timestampValue"] = Iso(utc) }
            };

            var sufixo = idxKardex == 0 ? "" : $"-{idxKardex}";
            escritas.Add(Criar($"{@base}/empresas/{empresa}/movimentacoes_estoque/mb-{pedido.VendaGuid:N}{sufixo}", kardex));
            idxKardex++;
        }

        // A prazo: gera título em contas_receber + incrementa saldoDevedor/totalGasto/qtdCompras no cliente
        var partePrazo = calc.Partes.FirstOrDefault(p => p.Forma == "A prazo");
        if (partePrazo is not null && partePrazo.ValorBase > 0m)
        {
            var valorPrazo = partePrazo.ValorBase;
            var nParc = Math.Clamp(partePrazo.Parcelas > 0 ? partePrazo.Parcelas : calc.Parcelas, 1, 12);
            var vencimento = pedido.Agora.Date.AddDays(30);
            var titulo = new JsonObject
            {
                ["descricao"] = Texto($"Venda {numero} ({nParc}x)"),
                ["vendaId"] = Texto(docId),
                ["numeroVenda"] = Texto(numero),
                ["clienteId"] = Texto(pedido.Cliente?.Id ?? ""),
                ["clienteNome"] = Texto(nomeCliente),
                ["valorTotal"] = Numero((double)valorPrazo),
                ["valorAberto"] = Numero((double)valorPrazo),
                ["parcelas"] = Inteiro(nParc),
                ["vencimento"] = Texto(vencimento.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                ["status"] = Texto("aberto"),
                ["origem"] = Texto("nexus-mobile"),
                ["empresaId"] = Texto(empresa),
                ["criadoEm"] = new JsonObject { ["timestampValue"] = Iso(utc) }
            };
            escritas.Add(Criar($"{@base}/empresas/{empresa}/contas_receber/nx-tit-{docId}", titulo));

            if (pedido.Cliente is { } cliPrazo && !string.IsNullOrWhiteSpace(cliPrazo.Id))
            {
                escritas.Add(new JsonObject
                {
                    ["update"] = new JsonObject
                    {
                        ["name"] = $"{@base}/empresas/{empresa}/clientes/{cliPrazo.Id}",
                        ["fields"] = new JsonObject { ["atualizadoEm"] = new JsonObject { ["timestampValue"] = Iso(utc) } }
                    },
                    ["updateMask"] = new JsonObject { ["fieldPaths"] = new JsonArray((JsonNode?)JsonValue.Create("atualizadoEm")) },
                    ["updateTransforms"] = new JsonArray
                    {
                        TransformacaoDecimal("saldoDevedor", valorPrazo),
                        TransformacaoDecimal("totalGasto", calc.Total),
                        Transformacao("qtdCompras", 1)
                    },
                    ["currentDocument"] = new JsonObject { ["exists"] = true }
                });
            }
        }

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
                // Idempotência: se já entrou na tentativa anterior (queda de rede), não duplica!
                if (texto.Contains("ALREADY_EXISTS", StringComparison.Ordinal))
                    return new(true, "Esta venda já tinha sido registrada na loja.", docId, JaExistia: true);
                if (resp.StatusCode == HttpStatusCode.Forbidden || texto.Contains("PERMISSION_DENIED", StringComparison.Ordinal))
                    return new(false, "O Firebase não deixou gravar com este usuário (regras de permissão). A venda NÃO foi feita.");
                if (texto.Contains("FAILED_PRECONDITION", StringComparison.Ordinal) && pedido.ConferirEstoque)
                    return new(false, "O estoque de um dos produtos mudou desde a última atualização (outra venda ou ajuste). Toque em atualizar, confira o estoque e finalize de novo. A venda NÃO foi feita.", EstoqueMudou: true);
                if (texto.Contains("NOT_FOUND", StringComparison.Ordinal))
                    return new(false, "Um dos produtos não existe mais no Firebase. Atualize os dados. A venda NÃO foi feita.");
                return new(false, $"O Firebase recusou a venda ({(int)resp.StatusCode}). A venda NÃO foi feita.");
            }
        }
        catch (HttpRequestException) { return new(false, "Sem internet. Você pode tocar em Finalizar de novo quando a conexão voltar (não duplica a venda).", Incerto: true); }
        catch (TaskCanceledException) { return new(false, "O Firebase demorou para responder. Toque em Finalizar de novo — se já entrou, o sistema avisa sem duplicar.", Incerto: true); }
    }

    public static async Task<(bool Ok, string Mensagem, ClienteMobile? Cliente)> CadastrarClienteRapidoAsync(
        string nome, string telefone, CancellationToken ct = default)
    {
        nome = (nome ?? "").Trim();
        telefone = (telefone ?? "").Trim();
        if (nome.Length < 2) return (false, "Digite pelo menos 2 letras para o nome do cliente.", null);

        var id = "mb-cli-" + Guid.NewGuid().ToString("N")[..12];
        var cliente = new ClienteMobile(id, nome, telefone, "", false, 0m, 0m);

        if (!NuvemDaLoja.Entrou || NuvemDaLoja.Pareamento is not { } cfg)
        {
            DadosLocais.Clientes.Insert(0, cliente);
            return (true, "Cliente salvo localmente para esta venda.", cliente);
        }

        var utc = DateTime.UtcNow;
        var @base = $"projects/{cfg.ProjectId}/databases/(default)/documents";
        var doc = new JsonObject
        {
            ["nome"] = Texto(nome),
            ["telefone"] = Texto(telefone),
            ["whatsapp"] = Texto(telefone),
            ["documento"] = Texto(""),
            ["atacadoPadrao"] = new JsonObject { ["booleanValue"] = false },
            ["limiteCredito"] = Numero(0),
            ["saldoDevedor"] = Numero(0),
            ["totalGasto"] = Numero(0),
            ["qtdCompras"] = Inteiro(0),
            ["ativo"] = new JsonObject { ["booleanValue"] = true },
            ["origem"] = Texto("nexus-mobile"),
            ["empresaId"] = Texto(cfg.LojaId),
            ["criadoEm"] = new JsonObject { ["timestampValue"] = Iso(utc) }
        };

        var escritas = new JsonArray { Criar($"{@base}/empresas/{cfg.LojaId}/clientes/{id}", doc) };
        var res = await ExecutarCommitAsync(@base, escritas, ct);
        if (!res.Sucesso)
            return (false, res.Mensagem, null);

        DadosLocais.Clientes.Insert(0, cliente);
        return (true, $"Cliente \"{nome}\" cadastrado!", cliente);
    }

    public static async Task<Resultado> CancelarVendaAsync(
        VendaMobile venda, string motivo, bool devolverEstoque, CancellationToken ct = default)
    {
        motivo = (motivo ?? "").Trim();
        if (motivo.Length < 3) return new(false, "Informe um motivo com pelo menos 3 letras.");
        if (!NuvemDaLoja.Entrou || NuvemDaLoja.Pareamento is not { } cfg)
            return new(false, "Conecte ao Firebase primeiro.");
        if (string.IsNullOrWhiteSpace(venda.DocId))
            return new(false, "Esta venda não tem identificador na nuvem para cancelar.");

        var utc = DateTime.UtcNow;
        var empresa = cfg.LojaId;
        var @base = $"projects/{cfg.ProjectId}/databases/(default)/documents";
        var operador = AjustesApp.Operador;

        var escritas = new JsonArray
        {
            new JsonObject
            {
                ["update"] = new JsonObject
                {
                    ["name"] = $"{@base}/empresas/{empresa}/vendas/{venda.DocId}",
                    ["fields"] = new JsonObject
                    {
                        ["status"] = Texto("cancelada"),
                        ["motivoCancelamento"] = Texto(motivo),
                        ["canceladaPor"] = Texto(operador),
                        ["canceladaEm"] = new JsonObject { ["timestampValue"] = Iso(utc) }
                    }
                },
                ["updateMask"] = new JsonObject
                {
                    ["fieldPaths"] = new JsonArray(
                        (JsonNode?)JsonValue.Create("status"),
                        (JsonNode?)JsonValue.Create("motivoCancelamento"),
                        (JsonNode?)JsonValue.Create("canceladaPor"),
                        (JsonNode?)JsonValue.Create("canceladaEm"))
                },
                ["currentDocument"] = new JsonObject { ["exists"] = true }
            }
        };

        if (devolverEstoque)
        {
            int idx = 0;
            foreach (var it in venda.Itens)
            {
                // O produto certo vem pelo id gravado na venda; só sem id procura pelo nome EXATO
                // (antes "começa com" fazia "Camisa" pegar "Camisa Polo").
                var partes = it.Nome.Split(" · ", StringSplitOptions.TrimEntries);
                var nomeProduto = partes.Length > 1 ? string.Join(" · ", partes[..^1]) : it.Nome;
                var prod = !string.IsNullOrWhiteSpace(it.ProdutoId)
                    ? DadosLocais.Produtos.FirstOrDefault(p => p.Id == it.ProdutoId)
                    : DadosLocais.Produtos.FirstOrDefault(p => p.Nome.Equals(nomeProduto, StringComparison.OrdinalIgnoreCase));
                if (prod is null || string.IsNullOrWhiteSpace(prod.Id) || prod.VenderSemBaixa) continue;

                var estornos = new JsonArray { Transformacao("estoqueTotal", it.Quantidade) };
                var tam = !string.IsNullOrWhiteSpace(it.Tamanho) ? it.Tamanho! : partes.Length > 1 ? partes[^1] : "";
                if (!string.IsNullOrWhiteSpace(tam) && prod.Grade.ContainsKey(tam))
                    estornos.Add(Transformacao($"gradeTamanhos.{tam}", it.Quantidade));

                escritas.Add(new JsonObject
                {
                    ["update"] = new JsonObject
                    {
                        ["name"] = $"{@base}/empresas/{empresa}/produtos/{prod.Id}",
                        ["fields"] = new JsonObject { ["atualizadoEm"] = new JsonObject { ["timestampValue"] = Iso(utc) } }
                    },
                    ["updateMask"] = new JsonObject { ["fieldPaths"] = new JsonArray((JsonNode?)JsonValue.Create("atualizadoEm")) },
                    ["updateTransforms"] = estornos,
                    ["currentDocument"] = new JsonObject { ["exists"] = true }
                });

                var kardex = new JsonObject
                {
                    ["tipo"] = Texto("ENTRADA_CANCELAMENTO"),
                    ["produtoId"] = Texto(prod.Id),
                    ["produtoNome"] = Texto(prod.Nome),
                    ["referencia"] = Texto(prod.Referencia),
                    ["quantidade"] = Inteiro(it.Quantidade),
                    ["origem"] = Texto($"Cancelamento Venda #{venda.Id}"),
                    ["destino"] = Texto("Estoque Loja (Celular)"),
                    ["motivo"] = Texto(motivo),
                    ["vendaId"] = Texto(venda.DocId),
                    ["responsavel"] = Mapa(new() { ["nome"] = Texto(operador) }),
                    ["empresaId"] = Texto(empresa),
                    ["criadoEm"] = new JsonObject { ["timestampValue"] = Iso(utc) }
                };
                escritas.Add(Criar($"{@base}/empresas/{empresa}/movimentacoes_estoque/mb-canc-{venda.DocId}-{idx++}", kardex));
            }
        }

        // Venda a prazo feita pelo celular: fecha o título em aberto e tira a dívida do cliente (antes ficavam como se a venda existisse).
        var titulo = await LerTituloPrazoAsync(@base, empresa, venda.DocId, ct);
        if (titulo is { } t && t.ValorAberto > 0m)
        {
            escritas.Add(new JsonObject
            {
                ["update"] = new JsonObject
                {
                    ["name"] = $"{@base}/empresas/{empresa}/contas_receber/{t.Id}",
                    ["fields"] = new JsonObject
                    {
                        ["status"] = Texto("cancelado"),
                        ["valorAberto"] = Numero(0),
                        ["atualizadoEm"] = new JsonObject { ["timestampValue"] = Iso(utc) }
                    }
                },
                ["updateMask"] = new JsonObject { ["fieldPaths"] = new JsonArray((JsonNode?)JsonValue.Create("status"), (JsonNode?)JsonValue.Create("valorAberto"), (JsonNode?)JsonValue.Create("atualizadoEm")) },
                ["currentDocument"] = new JsonObject { ["exists"] = true }
            });
            if (!string.IsNullOrWhiteSpace(t.ClienteId))
            {
                escritas.Add(new JsonObject
                {
                    ["update"] = new JsonObject
                    {
                        ["name"] = $"{@base}/empresas/{empresa}/clientes/{t.ClienteId}",
                        ["fields"] = new JsonObject { ["atualizadoEm"] = new JsonObject { ["timestampValue"] = Iso(utc) } }
                    },
                    ["updateMask"] = new JsonObject { ["fieldPaths"] = new JsonArray((JsonNode?)JsonValue.Create("atualizadoEm")) },
                    ["updateTransforms"] = new JsonArray { TransformacaoDecimal("saldoDevedor", -t.ValorAberto) },
                    ["currentDocument"] = new JsonObject { ["exists"] = true }
                });
            }
        }

        return await ExecutarCommitAsync(@base, escritas, ct);
    }

    private sealed record TituloPrazo(string Id, decimal ValorAberto, string ClienteId);

    /// <summary>Título a prazo que a venda do celular criou (<c>nx-tit-{venda}</c>), se ainda estiver em aberto.</summary>
    private static async Task<TituloPrazo?> LerTituloPrazoAsync(string @base, string empresa, string docIdVenda, CancellationToken ct)
    {
        var id = $"nx-tit-{docIdVenda}";
        try
        {
            var token = await NuvemDaLoja.ObterIdTokenAsync(false, ct);
            if (string.IsNullOrEmpty(token)) return null;
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://firestore.googleapis.com/v1/{@base}/empresas/{empresa}/contas_receber/{id}");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await Http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return null; // 404 = venda sem parte a prazo (ou feita no PC)
            var doc = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct))?["fields"] as JsonObject;
            if (doc is null) return null;
            if (!string.Equals(doc["status"]?["stringValue"]?.GetValue<string>(), "aberto", StringComparison.OrdinalIgnoreCase)) return null;
            var aberto = doc["valorAberto"] is JsonObject v
                ? v["doubleValue"] is JsonValue dv ? (decimal)dv.GetValue<double>()
                : v["integerValue"] is JsonValue iv && decimal.TryParse(iv.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var n) ? n : 0m
                : 0m;
            var cliente = doc["clienteId"]?["stringValue"]?.GetValue<string>() ?? "";
            return new TituloPrazo(id, Math.Round(aberto, 2), cliente);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static async Task<Resultado> ExecutarCommitAsync(string @base, JsonArray escritas, CancellationToken ct)
    {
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
                if (resp.IsSuccessStatusCode) return new(true, "Operação registrada na nuvem.");
                if (resp.StatusCode == HttpStatusCode.Forbidden || texto.Contains("PERMISSION_DENIED", StringComparison.Ordinal))
                    return new(false, "O Firebase não deixou gravar com este usuário (regras de permissão).");
                return new(false, $"O Firebase recusou ({(int)resp.StatusCode}).");
            }
        }
        catch (HttpRequestException) { return new(false, "Sem internet no momento."); }
        catch (TaskCanceledException) { return new(false, "Tempo esgotado ao falar com o Firebase."); }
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

    private static JsonObject TransformacaoDecimal(string campo, decimal delta) => new()
    {
        ["fieldPath"] = Caminho(campo),
        ["increment"] = Numero((double)delta)
    };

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
