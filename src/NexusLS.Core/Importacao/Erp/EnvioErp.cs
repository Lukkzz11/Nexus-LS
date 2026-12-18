using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Core.Sincronizacao;
using NexusLS.Core.Sincronizacao.Firebase;

namespace NexusLS.Core.Importacao.Erp;

/// <summary>O documento já existe no ERP (criação recusada de propósito: nunca sobrescreve uma venda).</summary>
public sealed class DocumentoJaExisteNoErpException : Exception
{
    public DocumentoJaExisteNoErpException(string caminho) : base($"O documento {caminho} já existe no ERP.") { }
}

/// <summary>Atualizar um documento que não existe na nuvem (o Firestore responde 404). Não é projeto errado nem para o envio todo.</summary>
public sealed class DocumentoNaoExisteNoErpException : FalhaDestinoException
{
    public string Caminho { get; }
    public DocumentoNaoExisteNoErpException(string caminho)
        : base($"o documento {caminho} não existe na nuvem", GravidadeFalha.DadosRecusados) => Caminho = caminho;
}

/// <summary>
/// Grava no Firestore do ERP por REST, com o login do usuário (as regras do ERP valem normalmente). Todos os documentos
/// de uma chamada vão em UMA operação <c>commit</c>: ou entram todos, ou nenhum. Criação usa <c>exists=false</c> (nunca
/// sobrescreve); alteração usa <c>exists=true</c> e <c>updateMask</c> (só os campos da máscara). Só é chamada pelo
/// <see cref="GravadorErp"/>, que recusa tudo com a gravação desligada.
/// </summary>
public sealed class FirestoreErpDestino : IDestinoErp
{
    private readonly HttpClient _http;
    private readonly ConfiguracaoErp _config;
    private readonly IProvedorToken _token;

    public FirestoreErpDestino(HttpClient http, ConfiguracaoErp config, IProvedorToken token)
    {
        _http = http;
        _config = config;
        _token = token;
    }

    public async Task GravarAsync(IReadOnlyList<DocumentoGravacaoErp> documentos, CancellationToken ct = default)
    {
        if (documentos.Count == 0) return;
        var baseDoc = $"projects/{_config.ProjectId}/databases/(default)/documents";
        var escritas = new JsonArray();
        foreach (var d in documentos)
        {
            var nome = $"{baseDoc}/{d.Caminho}";
            if (d.Campos.Count > 0)
            {
                var campos = new JsonObject();
                foreach (var (k, v) in d.Campos) campos[k] = Valor(v);
                var mascara = d.Criar ? d.Campos.Keys.ToList() : d.Mascara.ToList();
                var escrita = new JsonObject
                {
                    ["update"] = new JsonObject { ["name"] = nome, ["fields"] = campos },
                    ["updateMask"] = new JsonObject { ["fieldPaths"] = new JsonArray(mascara.Select(m => (JsonNode?)Caminho(m)).ToArray()) },
                    ["currentDocument"] = new JsonObject { ["exists"] = !d.Criar }
                };
                if (d.Incrementos is { Count: > 0 }) // campos e incrementos do mesmo documento vão numa escrita só
                {
                    var juntas = new JsonArray();
                    foreach (var (campo, delta) in d.Incrementos)
                        juntas.Add(new JsonObject { ["fieldPath"] = Caminho(campo), ["increment"] = Numero(delta) });
                    escrita["updateTransforms"] = juntas;
                }
                escritas.Add(escrita);
            }
            else if (d.Incrementos is { Count: > 0 })
            {
                var transformacoes = new JsonArray();
                foreach (var (campo, delta) in d.Incrementos)
                    transformacoes.Add(new JsonObject { ["fieldPath"] = Caminho(campo), ["increment"] = Numero(delta) });
                escritas.Add(new JsonObject
                {
                    ["transform"] = new JsonObject { ["document"] = nome, ["fieldTransforms"] = transformacoes },
                    ["currentDocument"] = new JsonObject { ["exists"] = true }
                });
            }
        }

        var url = $"https://firestore.googleapis.com/v1/{baseDoc}:commit";
        var corpo = new JsonObject { ["writes"] = escritas }.ToJsonString();
        for (var tentativa = 1; ; tentativa++)
        {
            var token = await _token.ObterAsync(ct);
            try
            {
                using var pedido = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") };
                pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var resposta = await _http.SendAsync(pedido, ct);
                var texto = await resposta.Content.ReadAsStringAsync(ct);
                if (resposta.StatusCode == HttpStatusCode.Unauthorized && tentativa == 1) { _token.Invalidar(); continue; }
                if (resposta.IsSuccessStatusCode) return;
                if (resposta.StatusCode == HttpStatusCode.Conflict || texto.Contains("ALREADY_EXISTS", StringComparison.Ordinal))
                    throw new DocumentoJaExisteNoErpException(documentos[0].Caminho);
                // 404 com "No document to update" não é projeto errado: é atualizar um documento que não existe na nuvem.
                // (o projeto está certo: o commit só chega aqui depois do login e da leitura, que funcionam)
                if (resposta.StatusCode == HttpStatusCode.NotFound
                    && !(texto.Contains("database", StringComparison.OrdinalIgnoreCase) && texto.Contains("does not exist", StringComparison.OrdinalIgnoreCase)))
                {
                    var achado = System.Text.RegularExpressions.Regex.Match(texto, @"documents/([^\s""',}\\]+/[^\s""',}\\]+)");
                    var detalhe = "";
                    try { detalhe = System.Text.Json.Nodes.JsonNode.Parse(texto)?["error"]?["message"]?.GetValue<string>() ?? ""; } catch (System.Text.Json.JsonException) { }
                    NexusLS.Core.Diagnostico.RegistroDeLog.Aviso("ERP 404 ao gravar: " + (detalhe.Length > 0 ? detalhe : texto.Length > 300 ? texto[..300] : texto));
                    throw new DocumentoNaoExisteNoErpException(achado.Success ? achado.Groups[1].Value : documentos[0].Caminho);
                }
                throw FirestoreRestDestino.TraduzirErro(resposta.StatusCode, texto);
            }
            catch (HttpRequestException ex)
            {
                throw new FalhaDestinoException("Sem conexão com a internet (não foi possível gravar no ERP).", GravidadeFalha.Interrompe, ex);
            }
        }
    }

    /// <summary>Nomes de campo fora do padrão (ex.: tamanho "36") vão entre crases no caminho do Firestore.</summary>
    internal static string Caminho(string campo) =>
        string.Join(".", campo.Split('.').Select(s => System.Text.RegularExpressions.Regex.IsMatch(s, "^[A-Za-z_][A-Za-z0-9_]*$") ? s : $"`{s.Replace("`", "\\`")}`"));

    private static JsonNode Numero(double v) =>
        v == Math.Floor(v) && Math.Abs(v) < 9e15
            ? new JsonObject { ["integerValue"] = ((long)v).ToString(CultureInfo.InvariantCulture) }
            : new JsonObject { ["doubleValue"] = v };

    internal static JsonNode Valor(object? v) => v switch
    {
        null => new JsonObject { ["nullValue"] = null },
        string s => new JsonObject { ["stringValue"] = s },
        bool b => new JsonObject { ["booleanValue"] = b },
        int i => new JsonObject { ["integerValue"] = i.ToString(CultureInfo.InvariantCulture) },
        long l => new JsonObject { ["integerValue"] = l.ToString(CultureInfo.InvariantCulture) },
        double d => Numero(d),
        decimal m => Numero((double)m),
        DateTime t => new JsonObject { ["timestampValue"] = t.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture) },
        System.Collections.IDictionary dic => new JsonObject
        {
            ["mapValue"] = new JsonObject { ["fields"] = MapaCampos(dic) }
        },
        System.Collections.IEnumerable lista => new JsonObject
        {
            ["arrayValue"] = new JsonObject { ["values"] = new JsonArray(lista.Cast<object?>().Select(Valor).ToArray()) }
        },
        _ => new JsonObject { ["stringValue"] = Convert.ToString(v, CultureInfo.InvariantCulture) ?? "" }
    };

    private static JsonObject MapaCampos(System.Collections.IDictionary dic)
    {
        var o = new JsonObject();
        foreach (System.Collections.DictionaryEntry e in dic) o[Convert.ToString(e.Key, CultureInfo.InvariantCulture)!] = Valor(e.Value);
        return o;
    }
}

/// <summary>O que um envio ao ERP fez.</summary>
public sealed record ResultadoEnvioErp(int Vendas, int Clientes, int Produtos, int JaExistiam, IReadOnlyList<string> Falhas, int Cancelamentos = 0, int Outros = 0)
{
    public string Resumo =>
        $"Enviado: {Vendas} venda(s), {Clientes} cliente(s), {Produtos} produto(s)."
        + (Cancelamentos > 0 ? $" {Cancelamentos} cancelamento(s)." : (Vendas + Clientes + Produtos == 0 && Falhas.Count == 0 ? " Nada de novo para enviar." : ""))
        + (Outros > 0 ? $" {Outros} registro(s) de caixa, pedidos, financeiro e fábrica." : "")
        + (JaExistiam > 0 ? $" {JaExistiam} já estavam lá." : "")
        + (Falhas.Count > 0 ? $" {Falhas.Count} falha(s): {Falhas[0]}" : "");
}

/// <summary>
/// Leva ao ERP, no formato dele, as vendas, os clientes e os produtos do Nexus. Regras:
/// vendas só são CRIADAS (nunca sobrescritas) e levam junto, na mesma operação, a baixa de estoque (incremento atômico,
/// sem ler nem regravar o saldo), o Kardex e, se a prazo, o título e o saldo do cliente; clientes e produtos que o ERP já
/// tem só têm os campos da máscara atualizados (nunca estoque, fotos, descrição nem cores do ERP).
/// O que já foi enviado fica anotado (<c>enviado_*</c> em ImportacaoErp), então repetir o envio não duplica nada.
/// </summary>
public sealed partial class EnviadorErp
{
    private const string EnvVendas = "enviado_vendas", EnvClientes = "enviado_clientes", EnvProdutos = "enviado_produtos", EnvMov = "enviado_movimentos", EnvCancel = "enviado_cancelamentos";

    private static readonly HashSet<string> CamposDeCadastro =
        MontadorErp.CamposProduto.Concat(MontadorErp.CamposCliente).ToHashSet();

    private readonly IDbContextFactory<PdvDbContext> _fabrica;
    private readonly ConfiguracaoErp _config;
    private readonly GravadorErp _gravador;
    private readonly Func<DateTime> _agora;

    public EnviadorErp(IDbContextFactory<PdvDbContext> fabrica, ConfiguracaoErp config, IDestinoErp destino, Func<DateTime>? agora = null)
    {
        _fabrica = fabrica;
        _config = config;
        _gravador = new GravadorErp(config, destino);
        _agora = agora ?? (() => DateTime.UtcNow);
    }

    // O envio automático (a cada 30 s) e o "Sincronizar" do usuário têm travas próprias e podiam rodar juntos: os dois
    // anotavam a mesma venda e o banco recusava (UNIQUE em ImportacaoErp). Agora todo envio, de onde vier, entra numa fila só.
    private static readonly SemaphoreSlim FilaDeEnvio = new(1, 1);

    public async Task<ResultadoEnvioErp> EnviarAsync(CancellationToken ct = default)
    {
        await FilaDeEnvio.WaitAsync(ct);
        try { return await EnviarSemFilaAsync(ct); }
        finally { FilaDeEnvio.Release(); }
    }

    private async Task<ResultadoEnvioErp> EnviarSemFilaAsync(CancellationToken ct)
    {
        if (!_config.GravacaoAtivada)
            throw new RegraDeNegocioException("A gravação no ERP está desligada. Marque \"Manter este PC e o ERP da loja sincronizados\" na Conexão com a nuvem.");

        if (_config.ModoTeste)
            throw new RegraDeNegocioException("O modo teste está ligado: nada é enviado ao ERP. Desligue o modo teste na Conexão com a nuvem para enviar.");

        await using var db = await _fabrica.CreateDbContextAsync(ct);
        var empresa = _config.EmpresaId;
        var agora = _agora().ToUniversalTime();
        var falhas = new List<string>();
        int vendas = 0, clientes = 0, produtos = 0, ja = 0, cancelamentos = 0;

        var ligacoes = await db.ImportacaoErp.AsNoTracking()
            .Where(l => l.Colecao == "produtos" || l.Colecao == "clientes" || l.Colecao == "vendas")
            .ToListAsync(ct);
        // o mesmo registro pode estar ligado duas vezes (importado em momentos diferentes): vale a primeira ligação, sem travar o envio
        var idErp = ligacoes.OrderBy(l => l.Id).GroupBy(l => (l.Colecao, l.EntidadeGuid)).ToDictionary(g => g.Key, g => g.First().ErpId);
        var enviados = await db.ImportacaoErp.Where(l => l.Colecao == EnvVendas || l.Colecao == EnvClientes || l.Colecao == EnvProdutos || l.Colecao == EnvMov || l.Colecao == EnvCancel).ToListAsync(ct);
        var produtosNovosNoErp = new HashSet<Guid>();
        string IdDe(string colecao, Guid guid) => idErp.TryGetValue((colecao, guid), out var id) ? id : guid.ToString("D").ToLowerInvariant();
        bool ExisteNoErp(string colecao, Guid guid) =>
            idErp.ContainsKey((colecao, guid)) || enviados.Any(e => e.Colecao == "enviado_" + colecao && e.EntidadeGuid == guid);

        // ---- 1) Clientes ----
        foreach (var c in await db.Clientes.AsNoTracking().Where(c => c.Ativo).ToListAsync(ct))
        {
            var existe = ExisteNoErp("clientes", c.Guid);
            if (!existe && !_config.DeveEnviar(c.DataCadastro)) continue; // cliente de teste (ou de antes da sincronização): não cria no ERP
            var doc = MontadorErp.Cliente(empresa, c, agora, IdDe("clientes", c.Guid), novo: !existe);
            if (await JaEnviadoIgualAsync(enviados, EnvClientes, c.Guid, doc)) continue;
            var recriarCliente = existe ? MontadorErp.Cliente(empresa, c, agora, IdDe("clientes", c.Guid), novo: true) : null;
            if (await TentarAsync(new[] { doc }, $"cliente {c.Nome}", falhas, ct, recriarCliente is null ? null : new[] { recriarCliente }))
            {
                Anotar(db, enviados, EnvClientes, c.Guid, IdDe("clientes", c.Guid), Hash(doc), agora);
                clientes++;
            }
        }

        // As vendas que vão subir agora (só as do Nexus; as importadas do ERP já estão lá).
        var jaEnviadas = enviados.Where(e => e.Colecao == EnvVendas).Select(e => e.EntidadeGuid).ToHashSet();
        var doErp = idErp.Where(k => k.Key.Colecao == "vendas").Select(k => k.Key.EntidadeGuid).ToHashSet();
        var aSubir = (await db.Vendas.AsNoTracking().Include(v => v.Itens).Include(v => v.Cliente)
            .Where(v => !v.Cancelada).OrderBy(v => v.DataHora).ToListAsync(ct))
            .Where(v => !jaEnviadas.Contains(v.Guid) && !doErp.Contains(v.Guid) && _config.DeveEnviar(v.DataHora)).ToList();
        // Produto novo no ERP leva o saldo de hoje, que já está sem o que essas vendas baixaram; como cada venda baixa de novo ao subir,
        // devolvemos aqui o que elas vão baixar (senão o estoque na nuvem seria descontado duas vezes).
        var aBaixar = aSubir.SelectMany(v => v.Itens).Where(i => i.BaixouEstoque)
            .GroupBy(i => (i.ProdutoId, i.Tamanho)).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantidade));

        // ---- 2) Produtos ----
        foreach (var p in await db.Produtos.AsNoTracking().Include(p => p.Tamanhos).ToListAsync(ct))
        {
            var existe = ExisteNoErp("produtos", p.Guid);
            if (!existe && !p.Ativo) continue; // não cria no ERP um produto já desativado
            var tamanhosParaEnviar = existe ? p.Tamanhos
                : p.Tamanhos.Select(t => new ProdutoTamanho { Tamanho = t.Tamanho, Estoque = t.Estoque + (aBaixar.TryGetValue((p.Id, t.Tamanho), out var q) ? q : 0) }).ToList();
            var doc = MontadorErp.Produto(empresa, p, tamanhosParaEnviar, agora, IdDe("produtos", p.Guid), novo: !existe, incluirEstoque: !existe);
            if (await JaEnviadoIgualAsync(enviados, EnvProdutos, p.Guid, doc)) continue;
            var recriar = existe ? MontadorErp.Produto(empresa, p, p.Tamanhos.Select(t => new ProdutoTamanho { Tamanho = t.Tamanho, Estoque = t.Estoque + (aBaixar.TryGetValue((p.Id, t.Tamanho), out var q2) ? q2 : 0) }).ToList(),
                agora, IdDe("produtos", p.Guid), novo: true, incluirEstoque: true) : null;
            if (await TentarAsync(new[] { doc }, $"produto {p.Nome}", falhas, ct, recriar is null ? null : new[] { recriar }))
            {
                Anotar(db, enviados, EnvProdutos, p.Guid, IdDe("produtos", p.Guid), Hash(doc), agora);
                produtos++;
                idErp[("produtos", p.Guid)] = IdDe("produtos", p.Guid);
                if (!existe) produtosNovosNoErp.Add(p.Guid);
            }
        }
        await db.SaveChangesAsync(ct);

        // ---- 2b) Ajustes manuais de estoque (entrada, perda, correção): vão como diferença, nunca como saldo ----
        await EnviarAjustesDeEstoqueAsync(db, enviados, produtosNovosNoErp, empresa, agora, IdDe, ExisteNoErp, falhas, ct);
        await db.SaveChangesAsync(ct);

        // ---- 3) Vendas (só as do Nexus; as importadas do ERP já estão lá) ----
        var produtosPorId = await db.Produtos.AsNoTracking().ToDictionaryAsync(p => p.Id, ct);
        foreach (var v in aSubir)
        {
            var docs = MontarVendaCompleta(empresa, v, produtosPorId, c => IdDe("clientes", c.Guid), g => IdDe("produtos", g), agora);
            try
            {
                for (var rodada = 0; ; rodada++)
                {
                    try { await _gravador.GravarAsync(docs, ct); break; }
                    catch (DocumentoNaoExisteNoErpException falta) when (rodada < 6)
                    {
                        // um produto (ou cliente) que esta venda usa sumiu da nuvem: cria de novo e repete a venda
                        var partes = falta.Caminho.Split('/');
                        var recriou = false;
                        if (partes.Length == 2 && partes[0] == "produtos")
                        {
                            var p = await db.Produtos.AsNoTracking().Include(x => x.Tamanhos).ToListAsync(ct);
                            var prod = p.FirstOrDefault(x => string.Equals(IdDe("produtos", x.Guid), partes[1], StringComparison.OrdinalIgnoreCase));
                            if (prod is not null)
                            {
                                var tam = prod.Tamanhos.Select(t => new ProdutoTamanho { Tamanho = t.Tamanho, Estoque = t.Estoque + (aBaixar.TryGetValue((prod.Id, t.Tamanho), out var q3) ? q3 : 0) }).ToList();
                                await _gravador.GravarAsync(new[] { MontadorErp.Produto(empresa, prod, tam, agora, partes[1], novo: true, incluirEstoque: true) }, ct);
                                recriou = true;
                            }
                        }
                        else if (partes.Length == 2 && partes[0] == "clientes")
                        {
                            var cli = (await db.Clientes.AsNoTracking().ToListAsync(ct)).FirstOrDefault(x => string.Equals(IdDe("clientes", x.Guid), partes[1], StringComparison.OrdinalIgnoreCase));
                            if (cli is not null) { await _gravador.GravarAsync(new[] { MontadorErp.Cliente(empresa, cli, agora, partes[1], novo: true) }, ct); recriou = true; }
                        }
                        if (!recriou) throw;
                    }
                }
                vendas++;
            }
            catch (DocumentoJaExisteNoErpException)
            {
                ja++; // a venda já está no ERP: nada é baixado de novo (o commit inteiro foi recusado)
            }
            catch (Exception ex) when (ex is FalhaDestinoException or RegraDeNegocioException)
            {
                falhas.Add($"venda {v.Id}: {ex.Message}");
                if (ex is FalhaDestinoException { Gravidade: GravidadeFalha.Interrompe }) break;
                continue;
            }
            Anotar(db, enviados, EnvVendas, v.Guid, v.Guid.ToString("D"), "enviada", agora);
            await db.SaveChangesAsync(ct); // anota venda a venda: se cair no meio, a próxima continua de onde parou
        }
        await db.SaveChangesAsync(ct);

        // ---- 4) Cancelamentos: venda que já está na nuvem e foi cancelada aqui (o cancelamento vindo da nuvem já vem anotado) ----
        cancelamentos = await EnviarCancelamentosAsync(db, enviados, idErp, produtosPorId, empresa, agora, IdDe, falhas, ct);
        await db.SaveChangesAsync(ct);

        // ---- 5) Caixa, financeiro, pedidos e fábrica ----
        var outros = await EnviarGestaoAsync(db, empresa, agora, falhas, ct);
        return new ResultadoEnvioErp(vendas, clientes, produtos, ja, falhas, cancelamentos, outros);
    }

    /// <summary>
    /// Na primeira vez só anota as vendas que já estavam canceladas (o que foi cancelado há muito tempo já está certo na nuvem; reenviar
    /// devolveria o estoque duas vezes). Daí em diante cada cancelamento novo vai uma única vez.
    /// </summary>
    private async Task<int> EnviarCancelamentosAsync(PdvDbContext db, List<ImportacaoErpItem> enviados, Dictionary<(string, Guid), string> idErp,
        IReadOnlyDictionary<int, Produto> produtos, string empresa, DateTime agora, Func<string, Guid, string> idDe, List<string> falhas, CancellationToken ct)
    {
        var feitos = enviados.Where(e => e.Colecao == EnvCancel).Select(e => e.EntidadeGuid).ToHashSet();
        var primeira = !feitos.Contains(Guid.Empty);
        var daNuvem = enviados.Where(e => e.Colecao == EnvVendas).Select(e => e.EntidadeGuid).ToHashSet();
        var canceladas = await db.Vendas.AsNoTracking().Include(v => v.Itens).Include(v => v.Cliente).Where(v => v.Cancelada).ToListAsync(ct);

        if (primeira)
        {
            var limite = agora.AddMinutes(-10);
            foreach (var v in canceladas.Where(v => (v.DataCancelamento ?? DateTime.MinValue).ToUniversalTime() < limite))
            {
                Anotar(db, enviados, EnvCancel, v.Guid, v.Guid.ToString("D"), "base", agora);
                feitos.Add(v.Guid);
            }
            Anotar(db, enviados, EnvCancel, Guid.Empty, "base", "base", agora);
        }

        var enviadas = 0;
        foreach (var v in canceladas.Where(v => !feitos.Contains(v.Guid)))
        {
            var doNexus = daNuvem.Contains(v.Guid);
            string? idVenda = doNexus ? v.Guid.ToString("D") : idErp.TryGetValue(("vendas", v.Guid), out var importada) ? importada : null;
            if (idVenda is null) continue; // essa venda nunca chegou à nuvem: nada a cancelar lá
            var docs = MontadorErp.CancelamentoDaVenda(empresa, v, idVenda, produtos, v.Cliente is null ? null : idDe("clientes", v.Cliente.Guid),
                doNexus, g => idDe("produtos", g), agora);
            if (!await TentarAsync(docs, $"cancelamento da venda {v.Id}", falhas, ct)) continue;
            Anotar(db, enviados, EnvCancel, v.Guid, v.Guid.ToString("D"), "enviado", agora);
            await db.SaveChangesAsync(ct); // anota um a um: se cair no meio, a próxima continua de onde parou
            enviadas++;
        }
        return enviadas;
    }

    /// <summary>
    /// Na primeira vez só anota o que já existe (esses ajustes já estão no saldo que o ERP tem); daí em diante cada ajuste novo
    /// vai uma única vez. Produto que acabou de ser criado no ERP já levou o saldo atual: seus ajustes só são anotados.
    /// </summary>
    private async Task EnviarAjustesDeEstoqueAsync(PdvDbContext db, List<ImportacaoErpItem> enviados, HashSet<Guid> novosNoErp, string empresa,
        DateTime agora, Func<string, Guid, string> idDe, Func<string, Guid, bool> existeNoErp, List<string> falhas, CancellationToken ct)
    {
        var movimentos = await db.Movimentacoes.AsNoTracking()
            .Where(m => m.VendaId == null && (m.Tipo == TipoMovimentacao.Entrada || m.Tipo == TipoMovimentacao.Perda || m.Tipo == TipoMovimentacao.Correcao))
            .OrderBy(m => m.DataHora).ThenBy(m => m.Id).ToListAsync(ct);
        var primeira = !enviados.Any(e => e.Colecao == EnvMov && e.EntidadeGuid == Guid.Empty);
        var feitos = enviados.Where(e => e.Colecao == EnvMov).Select(e => e.EntidadeGuid).ToHashSet();
        var produtos = await db.Produtos.AsNoTracking().ToDictionaryAsync(p => p.Id, ct);

        if (primeira)
        {
            foreach (var m in movimentos) Anotar(db, enviados, EnvMov, m.Guid, m.Guid.ToString("D"), "base", agora);
            Anotar(db, enviados, EnvMov, Guid.Empty, "base", "base", agora);
            return;
        }

        foreach (var m in movimentos.Where(m => !feitos.Contains(m.Guid)))
        {
            // Saldo que veio do ERP (busca automática) já está lá: reenviar somaria em dobro. Ajuste de teste nunca sobe.
            if ((m.Motivo ?? "").StartsWith("Importação do ERP", StringComparison.Ordinal) || !_config.DeveEnviar(m.DataHora))
            {
                Anotar(db, enviados, EnvMov, m.Guid, m.Guid.ToString("D"), "ignorada", agora);
                continue;
            }
            if (!produtos.TryGetValue(m.ProdutoId, out var p)) continue;
            if (novosNoErp.Contains(p.Guid) || p.VenderSemBaixa || m.Quantidade == 0)
            {
                Anotar(db, enviados, EnvMov, m.Guid, m.Guid.ToString("D"), "incluida", agora);
                continue;
            }
            if (!existeNoErp("produtos", p.Guid)) continue; // produto ainda fora do ERP: tenta de novo no próximo envio
            if (await TentarAsync(MontadorErp.AjusteManual(empresa, m, p, idDe("produtos", p.Guid), agora), $"ajuste de estoque de {p.Nome}", falhas, ct))
                Anotar(db, enviados, EnvMov, m.Guid, m.Guid.ToString("D"), "enviado", agora);
        }
    }

    private async Task<bool> TentarAsync(IReadOnlyList<DocumentoGravacaoErp> docs, string quem, List<string> falhas, CancellationToken ct,
        IReadOnlyList<DocumentoGravacaoErp>? seNaoExistirNaNuvem = null)
    {
        try
        {
            try { await _gravador.GravarAsync(docs, ct); }
            catch (DocumentoNaoExisteNoErpException) when (seNaoExistirNaNuvem is not null) { await _gravador.GravarAsync(seNaoExistirNaNuvem, ct); } // some da nuvem: cria de novo
            return true;
        }
        catch (DocumentoJaExisteNoErpException) { return true; }
        catch (Exception ex) when (ex is FalhaDestinoException or RegraDeNegocioException)
        {
            falhas.Add($"{quem}: {ex.Message}");
            if (ex is FalhaDestinoException { Gravidade: GravidadeFalha.Interrompe }) throw;
            return false;
        }
    }

    private static Task<bool> JaEnviadoIgualAsync(List<ImportacaoErpItem> enviados, string colecao, Guid guid, DocumentoGravacaoErp doc)
    {
        var h = Hash(doc);
        return Task.FromResult(enviados.Any(e => e.Colecao == colecao && e.EntidadeGuid == guid && e.Hash == h));
    }

    private static void Anotar(PdvDbContext db, List<ImportacaoErpItem> enviados, string colecao, Guid guid, string erpId, string hash, DateTime agora)
    {
        // O banco só aceita uma anotação por (coleção, id na nuvem). Dois registros daqui ligados ao mesmo documento da nuvem
        // (cadastro duplicado) dividem a mesma anotação em vez de derrubar o envio inteiro.
        var item = enviados.FirstOrDefault(e => e.Colecao == colecao && e.EntidadeGuid == guid)
                   ?? enviados.FirstOrDefault(e => e.Colecao == colecao && e.ErpId == erpId);
        if (item is null)
        {
            item = new ImportacaoErpItem { Colecao = colecao, ErpId = erpId, EntidadeGuid = guid };
            db.ImportacaoErp.Add(item);
            enviados.Add(item);
        }
        item.Hash = hash;
        item.ImportadoEm = agora;
    }

    /// <summary>Retrato do documento sem o carimbo de hora (hora diferente não conta como mudança).</summary>
    private static string Hash(DocumentoGravacaoErp d)
    {
        // Só conta o que o Nexus mantém (cadastro): o estoque inicial de um documento novo e os padrões da criação não entram.
        var campos = d.Campos.Where(k => k.Key != "atualizadoEm" && k.Key != "gradeTamanhos" && k.Key != "estoqueTotal"
                                         && CamposDeCadastro.Contains(k.Key))
            .OrderBy(k => k.Key, StringComparer.Ordinal)
            .ToDictionary(k => k.Key, k => k.Value);
        var json = JsonSerializer.Serialize(campos);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(d.Caminho + "|" + json)));
    }

    /// <summary>A venda e tudo que o ERP faria junto (estoque, Kardex, título a prazo e saldo do cliente), numa lista só.</summary>
    internal static IReadOnlyList<DocumentoGravacaoErp> MontarVendaCompleta(string empresa, Venda v,
        IReadOnlyDictionary<int, Produto> produtos, Func<Cliente, string> idCliente, Func<Guid, string> idProduto, DateTime agoraUtc)
    {
        var docs = new List<DocumentoGravacaoErp>
        {
            MontadorErp.Venda(empresa, v, v.Itens.Select(i => (i, produtos.TryGetValue(i.ProdutoId, out var p) ? p : null)),
                v.Cliente is null ? null : idCliente(v.Cliente), g => idProduto(g), agoraUtc)
        };
        docs.AddRange(MontadorErp.EfeitosDaVenda(empresa, v, produtos, v.Cliente is null ? null : idCliente(v.Cliente), idProduto, agoraUtc));
        return docs;
    }
}
