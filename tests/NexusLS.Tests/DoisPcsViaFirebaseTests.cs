using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Importacao.Erp;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>
/// Dois "PCs" (dois bancos separados) ligados por um Firestore simulado em memória: vende num, o outro tem que receber.
/// Nenhuma rede, nenhum Firebase real.
/// </summary>
public class DoisPcsViaFirebaseTests
{
    private const string Empresa = "empresa-teste";

    /// <summary>Um Firestore de mentira: grava (criar/atualizar com máscara/incrementos) e lê (filtro por data), como o real.</summary>
    private sealed class FirestoreSimulado : IDestinoErp, IFonteErp
    {
        public Dictionary<string, JsonObject> Docs { get; } = new();

        public Task GravarAsync(IReadOnlyList<DocumentoGravacaoErp> documentos, CancellationToken ct = default)
        {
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
            var prefixo = $"empresas/{Empresa}/{colecao}/";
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

    private static ConfiguracaoErp Config() => new() { ProjectId = "projeto-teste", ApiKey = "x", EmpresaId = Empresa, GravacaoAtivada = true };

    private static Task VenderAsync(BancoDeTeste banco, int produtoId, int qtd)
        => new VendaService(banco.Fabrica).FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(produtoId, qtd, "Sem tamanho") }, 0, FormaPagamento.Pix));

    [Fact]
    public async Task Vende_no_pc_da_loja_e_o_outro_pc_recebe_sem_repetir()
    {
        var nuvem = new FirestoreSimulado();
        using var loja = new BancoDeTeste();
        using var casa = new BancoDeTeste();

        var p = await new ProdutoService(loja.Fabrica).CadastrarAsync(new DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "REF1"), 10);
        await VenderAsync(loja, p.Id, 2);

        var envio = await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(1, envio.Vendas);

        var r1 = await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();
        Assert.True(r1.Novos > 0);
        await using (var db = casa.CriarContexto())
        {
            Assert.Equal(1, await db.Vendas.CountAsync());
            Assert.Equal(8, (await db.Produtos.SingleAsync(x => x.Nome == "Camisa")).EstoqueAtual);
        }

        await VenderAsync(loja, p.Id, 1);
        await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();
        await using (var db = casa.CriarContexto())
        {
            Assert.Equal(2, await db.Vendas.CountAsync());
            Assert.Equal(7, (await db.Produtos.SingleAsync(x => x.Nome == "Camisa")).EstoqueAtual);
        }

        // A casa também envia: o que veio da loja não pode voltar à nuvem como novo.
        var docsAntes = nuvem.Docs.Count;
        await new EnviadorErp(casa.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(docsAntes, nuvem.Docs.Count);

        // E a loja, ao receber de volta, não duplica nada.
        await new ImportadorErp(loja.Fabrica, nuvem).ImportarAsync();
        await using (var db = loja.CriarContexto())
        {
            Assert.Equal(2, await db.Vendas.CountAsync());
            Assert.Equal(1, await db.Produtos.CountAsync(x => x.Nome == "Camisa"));
            Assert.Equal(7, (await db.Produtos.SingleAsync(x => x.Nome == "Camisa")).EstoqueAtual);
        }
    }
}
