using System.Globalization;
using System.Text.Json.Nodes;
using NexusLS.Core.Importacao.Erp;
using NexusLS.Core.Sincronizacao;

namespace NexusLS.Tests.Infra;

/// <summary>Um Firestore de mentira: grava (criar/atualizar com máscara/incrementos) e lê (filtro por data), como o real.</summary>
internal sealed class FirestoreSimulado : IDestinoErp, IFonteErp
{
    public const string EmpresaSim = "empresa-teste";

    public Dictionary<string, JsonObject> Docs { get; } = new();

    /// <summary>Faz o "Firebase" falhar numa gravação (regra de segurança, internet caindo...). Nulo = tudo certo.</summary>
    public Func<IReadOnlyList<DocumentoGravacaoErp>, Exception?>? FalhaNaGravacao { get; set; }
    /// <summary>Faz uma leitura falhar (internet caindo na busca).</summary>
    public Func<string, Exception?>? FalhaNaLeitura { get; set; }
    /// <summary>Cada consulta feita (nome da coleção): no Firebase real cada uma custa pelo menos uma leitura.</summary>
    public List<string> Consultas { get; } = new();

    public Task GravarAsync(IReadOnlyList<DocumentoGravacaoErp> documentos, CancellationToken ct = default)
    {
        if (FalhaNaGravacao?.Invoke(documentos) is { } erro) throw erro;
        foreach (var d in documentos)
        {
            var existe = Docs.TryGetValue(d.Caminho, out var atual);
            if (d.Criar && existe) throw new InvalidOperationException("ALREADY_EXISTS: " + d.Caminho);
            var doc = atual ?? new JsonObject();
            foreach (var (nome, valor) in d.Campos)
                if (d.Criar || !existe || d.Mascara.Contains(nome)) doc[nome] = ParaJson(valor);
            if (d.Incrementos is not null)
                foreach (var (caminho, delta) in d.Incrementos) Somar(doc, caminho, delta);
            Docs[d.Caminho] = doc;
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<DocumentoErp>> LerAsync(string colecao, string campoData, DateTime? aPartirDe, int limite, CancellationToken ct = default)
    {
        Consultas.Add(colecao);
        if (FalhaNaLeitura?.Invoke(colecao) is { } erro) throw erro;
        var prefixo = $"empresas/{EmpresaSim}/{colecao}/";
        var achados = Docs.Where(k => k.Key.StartsWith(prefixo) && !k.Key[prefixo.Length..].Contains('/'))
            .Select(k => (Id: k.Key[prefixo.Length..], Campos: k.Value)).ToList();
        if (aPartirDe is { } desde)
        {
            achados = achados.Where(a => a.Campos[campoData] is JsonNode n && Data(n) >= FirestoreErpFonte.ComoUtc(desde))
                .OrderBy(a => Data(a.Campos[campoData]!)).Take(limite).ToList();
        }
        return Task.FromResult<IReadOnlyList<DocumentoErp>>(achados.Select(a => new DocumentoErp(a.Id, (JsonObject)a.Campos.DeepClone())).ToList());
    }

    private static DateTime Data(JsonNode n) => DateTime.Parse(n.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);

    private static void Somar(JsonObject doc, string caminho, double delta)
    {
        var partes = caminho.Split('.');
        var o = doc;
        for (var i = 0; i < partes.Length - 1; i++)
        {
            if (o[partes[i]] is not JsonObject filho) { filho = new JsonObject(); o[partes[i]] = filho; }
            o = filho;
        }
        var ultimo = partes[^1];
        o[ultimo] = (o[ultimo]?.GetValue<double>() ?? 0) + delta;
    }

    private static JsonNode? ParaJson(object? v) => v switch
    {
        null => null,
        string s => JsonValue.Create(s),
        bool b => JsonValue.Create(b),
        int i => JsonValue.Create((double)i),
        long l => JsonValue.Create((double)l),
        double d => JsonValue.Create(d),
        decimal m => JsonValue.Create((double)m),
        DateTime t => JsonValue.Create(t.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture)),
        IEnumerable<KeyValuePair<string, object?>> mapa => new JsonObject(mapa.Select(p => KeyValuePair.Create(p.Key, ParaJson(p.Value)))),
        System.Collections.IEnumerable lista => new JsonArray(lista.Cast<object?>().Select(ParaJson).ToArray()),
        _ => JsonValue.Create(Convert.ToString(v, CultureInfo.InvariantCulture))
    };
}


