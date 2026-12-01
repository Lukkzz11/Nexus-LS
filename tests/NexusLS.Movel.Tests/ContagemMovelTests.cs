using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Movel.Tests;

/// <summary>Conferência de estoque pelo celular: guarda a contagem num arquivo próprio e gera a planilha que o Nexus importa.</summary>
public sealed class ContagemMovelTests : IDisposable
{
    private const string Pin = "123456";
    private readonly string _pasta = Directory.CreateTempSubdirectory("nexus-contagem-movel").FullName;

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_pasta, recursive: true); } catch (IOException) { }
    }

    private Task<ServidorEmExecucao> Iniciar(BancoDeTeste banco) =>
        ServidorMovel.IniciarAsync(banco.Fabrica, Pin, porta: 0, url: "http://127.0.0.1:0", pastaDosDados: _pasta);

    private static HttpClient Cliente(ServidorEmExecucao servidor, string? pin = Pin)
    {
        var c = new HttpClient { BaseAddress = new Uri(servidor.Endereco), Timeout = TimeSpan.FromSeconds(15) };
        if (pin is not null) c.DefaultRequestHeaders.Add("X-Pin", pin);
        return c;
    }

    private static object Pedido(int produtoId, params (string Tamanho, int Contado)[] t) =>
        new { produtoId, tamanhos = t.Select(x => new { tamanho = x.Tamanho, contado = x.Contado }).ToArray() };

    [Fact]
    public async Task Sem_pin_nao_conta_nem_lista()
    {
        using var banco = new BancoDeTeste();
        await using var servidor = await Iniciar(banco);
        using var sem = Cliente(servidor, pin: null);

        Assert.Equal(HttpStatusCode.Unauthorized, (await sem.GetAsync("/api/contagem")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await sem.PostAsJsonAsync("/api/contagem", Pedido(1, ("M", 1)))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await sem.PostAsync("/api/contagem/finalizar", null)).StatusCode);
    }

    [Fact]
    public async Task Contar_guarda_no_arquivo_e_nao_muda_o_estoque_do_banco()
    {
        using var banco = new BancoDeTeste();
        var id = DadosDeTeste.SemearProduto(banco, "CAMISA GOLA CARECA", "1019", 5000, 0, null, ("P", 1, 5), ("M", 2, 7));
        await using var servidor = await Iniciar(banco);
        using var c = Cliente(servidor);

        var resposta = await c.PostAsJsonAsync("/api/contagem", Pedido(id, ("P", 3), ("M", 7)));
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);

        var itens = (await c.GetFromJsonAsync<JsonElement>("/api/contagem")).GetProperty("itens");
        Assert.Equal(2, itens.GetArrayLength());
        var p = itens.EnumerateArray().Single(i => i.GetProperty("tamanho").GetString() == "P");
        Assert.Equal(5, p.GetProperty("noSistema").GetInt32());
        Assert.Equal(3, p.GetProperty("contado").GetInt32());

        using var db = banco.CriarContexto();
        Assert.Equal(new[] { 5, 7 }, db.Produtos.Include(x => x.Tamanhos).Single().Tamanhos.OrderBy(t => t.Ordem).Select(t => t.Estoque).ToArray());
        Assert.True(File.Exists(Path.Combine(_pasta, "contagem-movel.json")));
    }

    [Fact]
    public async Task Contar_de_novo_troca_o_contado_e_mantem_o_no_sistema_da_primeira_vez()
    {
        using var banco = new BancoDeTeste();
        var id = DadosDeTeste.SemearProduto(banco, "BERMUDA CARGO", "1402", 7000, 0, null, ("M", 1, 5));
        await using var servidor = await Iniciar(banco);
        using var c = Cliente(servidor);

        await c.PostAsJsonAsync("/api/contagem", Pedido(id, ("M", 4)));
        // Uma venda muda o estoque do computador no meio da contagem.
        using (var db = banco.CriarContexto()) { db.Produtos.Include(x => x.Tamanhos).Single().Tamanhos.Single().Estoque = 2; db.SaveChanges(); }
        await c.PostAsJsonAsync("/api/contagem", Pedido(id, ("M", 6)));

        var item = (await c.GetFromJsonAsync<JsonElement>("/api/contagem")).GetProperty("itens").EnumerateArray().Single();
        Assert.Equal(6, item.GetProperty("contado").GetInt32());
        Assert.Equal(5, item.GetProperty("noSistema").GetInt32());
    }

    [Fact]
    public async Task Pedido_invalido_e_recusado_com_mensagem()
    {
        using var banco = new BancoDeTeste();
        var id = DadosDeTeste.SemearProduto(banco, "CAMISA", "1019", 5000, 0, null, ("M", 1, 5));
        await using var servidor = await Iniciar(banco);
        using var c = Cliente(servidor);

        foreach (var ruim in new object[]
                 {
                     Pedido(id, ("M", -1)),
                     Pedido(id, ("M", ContagemMovel.MaximoPorPeca + 1)),
                     Pedido(id, ("GG", 1)),
                     Pedido(99999, ("M", 1)),
                     new { produtoId = id, tamanhos = Array.Empty<object>() }
                 })
        {
            var r = await c.PostAsJsonAsync("/api/contagem", ruim);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.False(string.IsNullOrWhiteSpace((await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("erro").GetString()));
        }
        Assert.Empty((await c.GetFromJsonAsync<JsonElement>("/api/contagem")).GetProperty("itens").EnumerateArray());
    }

    [Fact]
    public async Task Finalizar_gera_a_planilha_que_o_nexus_importa_e_zera_a_contagem()
    {
        using var banco = new BancoDeTeste();
        var id = DadosDeTeste.SemearProduto(banco, "CAMISA GOLA CARECA", "1019", 5000, 0, null, ("P", 1, 5), ("M", 2, 7));
        await using var servidor = await Iniciar(banco);
        using var c = Cliente(servidor);
        await c.PostAsJsonAsync("/api/contagem", Pedido(id, ("P", 3)));

        var resposta = await c.PostAsync("/api/contagem/finalizar", null);
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var arquivo = (await resposta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("arquivo").GetString()!;
        Assert.StartsWith(ContagemMovel.PastaDasPlanilhas(_pasta), arquivo);

        var analise = PlanilhaDeContagem.Analisar(ImportadorProdutos.Decodificar(File.ReadAllBytes(arquivo)));
        Assert.NotNull(analise);
        Assert.Empty(analise!.Problemas);
        var linha = Assert.Single(analise.Linhas);
        Assert.Equal((id, "P", 5, 3), (linha.ProdutoId, linha.Tamanho, linha.NoSistema, linha.Contado));

        Assert.Empty((await c.GetFromJsonAsync<JsonElement>("/api/contagem")).GetProperty("itens").EnumerateArray());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync("/api/contagem/finalizar", null)).StatusCode);
    }

    [Fact]
    public async Task Limpar_apaga_a_contagem()
    {
        using var banco = new BancoDeTeste();
        var id = DadosDeTeste.SemearProduto(banco, "CAMISA", "1019", 5000, 0, null, ("M", 1, 5));
        await using var servidor = await Iniciar(banco);
        using var c = Cliente(servidor);
        await c.PostAsJsonAsync("/api/contagem", Pedido(id, ("M", 2)));

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/contagem/limpar", null)).StatusCode);
        Assert.Empty((await c.GetFromJsonAsync<JsonElement>("/api/contagem")).GetProperty("itens").EnumerateArray());
    }
}
