using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Importacao.Erp;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Core.Sincronizacao;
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

        /// <summary>Faz o "Firebase" falhar numa gravação (regra de segurança, internet caindo...). Nulo = tudo certo.</summary>
        public Func<IReadOnlyList<DocumentoGravacaoErp>, Exception?>? FalhaNaGravacao { get; set; }
        /// <summary>Faz uma leitura falhar (internet caindo na busca).</summary>
        public Func<string, Exception?>? FalhaNaLeitura { get; set; }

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
            if (FalhaNaLeitura?.Invoke(colecao) is { } erro) throw erro;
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

    [Fact]
    public async Task Firebase_recusa_a_gravacao_nada_se_perde_e_depois_que_libera_sobe_uma_vez_so()
    {
        var nuvem = new FirestoreSimulado();
        using var loja = new BancoDeTeste();
        var p = await new ProdutoService(loja.Fabrica).CadastrarAsync(new DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "REF1"), 10);
        await VenderAsync(loja, p.Id, 1);
        await VenderAsync(loja, p.Id, 2);

        nuvem.FalhaNaGravacao = _ => new FalhaDestinoException("permission-denied: regras de seguranca do Firebase", GravidadeFalha.Interrompe);
        await Assert.ThrowsAsync<FalhaDestinoException>(() => new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync());
        Assert.Empty(nuvem.Docs); // nada gravado

        nuvem.FalhaNaGravacao = null; // alguém liberou as regras
        var r = await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(2, r.Vendas);
        Assert.Equal(2, nuvem.Docs.Keys.Count(k => k.Contains("/vendas/")));
        Assert.Equal(7, nuvem.Docs.Single(k => k.Key.Contains("/produtos/")).Value["estoqueTotal"]!.GetValue<double>());

        var depois = nuvem.Docs.Count;
        var r2 = await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync(); // de novo: nada novo
        Assert.Equal(0, r2.Vendas);
        Assert.Equal(depois, nuvem.Docs.Count);
        Assert.Equal(7, nuvem.Docs.Single(k => k.Key.Contains("/produtos/")).Value["estoqueTotal"]!.GetValue<double>());
    }

    [Fact]
    public async Task Internet_cai_no_meio_do_envio_e_ao_voltar_continua_sem_duplicar()
    {
        var nuvem = new FirestoreSimulado();
        using var loja = new BancoDeTeste();
        using var casa = new BancoDeTeste();
        var p = await new ProdutoService(loja.Fabrica).CadastrarAsync(new DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "REF1"), 10);
        for (var i = 0; i < 3; i++) await VenderAsync(loja, p.Id, 1);

        var vendasGravadas = 0;
        nuvem.FalhaNaGravacao = docs =>
        {
            if (!docs.Any(d => d.Caminho.Contains("/vendas/"))) return null;
            return ++vendasGravadas == 2 ? new FalhaDestinoException("sem internet", GravidadeFalha.Interrompe) : null; // cai na 2a venda
        };
        var r1 = await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(1, r1.Vendas); // so a primeira subiu

        nuvem.FalhaNaGravacao = null; // internet voltou
        var r2 = await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(2, r2.Vendas); // as outras duas, sem repetir a primeira
        Assert.Equal(3, nuvem.Docs.Keys.Count(k => k.Contains("/vendas/")));
        Assert.Equal(7, nuvem.Docs.Single(k => k.Key.Contains("/produtos/")).Value["estoqueTotal"]!.GetValue<double>());

        // A casa tambem perde a internet no meio da busca e depois conclui, sem faltar nem repetir nada.
        nuvem.FalhaNaLeitura = col => col == "vendas" ? new FalhaDestinoException("sem internet", GravidadeFalha.Interrompe) : null;
        await Assert.ThrowsAsync<FalhaDestinoException>(() => new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync());
        nuvem.FalhaNaLeitura = null;
        await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();
        await using var db = casa.CriarContexto();
        Assert.Equal(3, await db.Vendas.CountAsync());
        Assert.Equal(1, await db.Produtos.CountAsync(x => x.Nome == "Camisa"));
        Assert.Equal(7, (await db.Produtos.SingleAsync(x => x.Nome == "Camisa")).EstoqueAtual);
    }

    [Fact]
    public async Task Dois_pcs_vendem_o_mesmo_produto_ao_mesmo_tempo_e_o_estoque_fecha()
    {
        var nuvem = new FirestoreSimulado();
        using var loja = new BancoDeTeste();
        using var casa = new BancoDeTeste();
        var p = await new ProdutoService(loja.Fabrica).CadastrarAsync(new DadosProduto("Camisa", "111", 5000, 2000, 1, Referencia: "REF1"), 10);
        await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync(); // produto sobe
        await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();       // casa recebe o produto
        int idCasa;
        await using (var db = casa.CriarContexto()) idCasa = (await db.Produtos.SingleAsync(x => x.Nome == "Camisa")).Id;

        // Sem se falarem (os dois "offline"): cada um vende uma peca.
        await VenderAsync(loja, p.Id, 1);
        await VenderAsync(casa, idCasa, 1);

        // Voltam a conversar: os dois enviam, depois os dois recebem.
        await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        await new EnviadorErp(casa.Fabrica, Config(), nuvem).EnviarAsync();
        await new ImportadorErp(loja.Fabrica, nuvem).ImportarAsync();
        await new ImportadorErp(casa.Fabrica, nuvem).ImportarAsync();

        Assert.Equal(8, nuvem.Docs.Single(k => k.Key.Contains("/produtos/")).Value["estoqueTotal"]!.GetValue<double>());
        foreach (var banco in new[] { loja, casa })
        {
            await using var db = banco.CriarContexto();
            Assert.Equal(2, await db.Vendas.CountAsync());
            Assert.Equal(8, (await db.Produtos.SingleAsync(x => x.Nome == "Camisa")).EstoqueAtual);
        }

        // E mais uma rodada completa nao muda nada.
        await new EnviadorErp(loja.Fabrica, Config(), nuvem).EnviarAsync();
        await new EnviadorErp(casa.Fabrica, Config(), nuvem).EnviarAsync();
        Assert.Equal(8, nuvem.Docs.Single(k => k.Key.Contains("/produtos/")).Value["estoqueTotal"]!.GetValue<double>());
    }
}
