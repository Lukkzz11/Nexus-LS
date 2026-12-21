using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Models;
using NexusLS.Movel.Celular;
using NexusLS.Tests.Infra;

namespace NexusLS.Movel.Tests;

/// <summary>Vendas e clientes do "Nexus no celular" (E2, E3 e E4), pelo servidor HTTP de verdade.</summary>
public class CelularApiTests
{
    private sealed class OrigemFixa(PessoaDoCelular? pessoa) : IOrigemDaPessoa
    {
        public PessoaDoCelular? PessoaAtual() => pessoa;
    }

    private static async Task<(ServidorEmExecucao Servidor, HttpClient Cliente)> Entrar(BancoDeTeste banco, PessoaDoCelular pessoa)
    {
        var opcoes = new OpcoesCelular(new OrigemFixa(pessoa));
        var servidor = await ServidorMovel.IniciarAsync(banco.Fabrica, "123456", porta: 0, url: "http://127.0.0.1:0", celular: opcoes);
        var cliente = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer() })
        {
            BaseAddress = new Uri(servidor.Endereco),
            Timeout = TimeSpan.FromSeconds(20)
        };
        var r = await cliente.PostAsJsonAsync("/api/entrar", new { codigo = opcoes.Codigos.Gerar(pessoa) });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (servidor, cliente);
    }

    private static (int ClienteId, int VendaId) SemearVendaAPrazo(BancoDeTeste banco, long total = 10000, string nome = "Joana da Silva")
    {
        using var db = banco.CriarContexto();
        var cliente = new Cliente { Nome = nome, Telefone = "(11) 98888-7777", Ativo = true, DataCadastro = DateTime.Now };
        db.Clientes.Add(cliente);
        db.SaveChanges();
        var venda = new Venda
        {
            DataHora = DateTime.Now,
            FormaPagamento = FormaPagamento.APrazo,
            SubtotalCentavos = total,
            TotalCentavos = total,
            Operador = "Maria",
            ClienteId = cliente.Id
        };
        venda.Itens.Add(new ItemVenda { ProdutoId = 1, NomeProduto = "CAMISA POLO", Tamanho = "M", Quantidade = 2, PrecoUnitarioCentavos = total / 2, TotalCentavos = total });
        db.Vendas.Add(venda);
        db.SaveChanges();
        return (cliente.Id, venda.Id);
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r)
    {
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    // ---- Vendas ----

    [Fact]
    public async Task Vendas_lista_detalhe_busca_e_pdf_do_comprovante()
    {
        using var banco = new BancoDeTeste();
        DadosDeTeste.DefinirLoja(banco, "LOJA TESTE");
        var (_, vendaId) = SemearVendaAPrazo(banco);
        var (servidor, http) = await Entrar(banco, PessoaDoCelular.Dono());
        await using var _s = servidor;

        var lista = await Json(await http.GetAsync("/api/vendas"));
        Assert.Equal(1, lista.GetProperty("quantidade").GetInt32());
        Assert.Equal(10000, lista.GetProperty("totalCentavos").GetInt64());
        Assert.Equal("Joana da Silva", lista.GetProperty("itens")[0].GetProperty("cliente").GetString());

        Assert.Equal(1, (await Json(await http.GetAsync($"/api/vendas?texto={vendaId}"))).GetProperty("itens").GetArrayLength());
        Assert.Equal(1, (await Json(await http.GetAsync("/api/vendas?texto=polo"))).GetProperty("itens").GetArrayLength());
        Assert.Equal(0, (await Json(await http.GetAsync("/api/vendas?texto=naoexiste"))).GetProperty("itens").GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/api/vendas?de=ontem")).StatusCode);

        var detalhe = await Json(await http.GetAsync($"/api/vendas/{vendaId}"));
        Assert.Equal("CAMISA POLO", detalhe.GetProperty("itens")[0].GetProperty("produto").GetString());
        Assert.True(detalhe.GetProperty("temTelefone").GetBoolean());
        Assert.False(detalhe.GetRawText().Contains("custo", StringComparison.OrdinalIgnoreCase));

        var pdf = await http.GetAsync($"/api/vendas/{vendaId}/comprovante.pdf");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync()).AsSpan(0, 4)));

        var zap = await Json(await http.GetAsync($"/api/vendas/{vendaId}/whatsapp"));
        Assert.StartsWith("https://wa.me/5511988887777?text=", zap.GetProperty("link").GetString());

        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/vendas/99999/comprovante.pdf")).StatusCode);
    }

    [Fact]
    public async Task Vendas_sem_permissao_responde_403()
    {
        using var banco = new BancoDeTeste();
        var (servidor, http) = await Entrar(banco, new PessoaDoCelular(5, "Sem nada", Permissao.Estoque));
        await using var _s = servidor;

        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/vendas")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/vendas/1/comprovante.pdf")).StatusCode);
    }

    // ---- Clientes ----

    [Fact]
    public async Task Clientes_busca_e_ficha_mostram_a_divida()
    {
        using var banco = new BancoDeTeste();
        var (clienteId, _) = SemearVendaAPrazo(banco);
        var (servidor, http) = await Entrar(banco, PessoaDoCelular.Dono());
        await using var _s = servidor;

        var busca = await Json(await http.GetAsync("/api/clientes?texto=joana"));
        Assert.Equal(10000, busca.GetProperty("itens")[0].GetProperty("dividaCentavos").GetInt64());

        var ficha = await Json(await http.GetAsync($"/api/clientes/{clienteId}"));
        Assert.Equal(10000, ficha.GetProperty("dividaCentavos").GetInt64());
        Assert.Equal(1, ficha.GetProperty("titulos").GetArrayLength());
        Assert.Equal(1, ficha.GetProperty("compras").GetArrayLength());

        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/clientes/99999")).StatusCode);
    }

    [Fact]
    public async Task Cadastrar_e_editar_cliente_segue_as_regras_do_pc_e_deixa_atividade()
    {
        using var banco = new BancoDeTeste();
        var (servidor, http) = await Entrar(banco, PessoaDoCelular.Dono("Lucas"));
        await using var _s = servidor;

        // Sem CPF/CNPJ conferido o PC recusa; o celular também.
        var ruim = await http.PostAsJsonAsync("/api/clientes", new { nome = "Maria", documento = "111" });
        Assert.Equal(HttpStatusCode.BadRequest, ruim.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace((await Json(ruim)).GetProperty("erro").GetString()));

        var ok = await http.PostAsJsonAsync("/api/clientes", new { nome = "Maria Souza", documento = "529.982.247-25", telefone = "11999990000" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var id = (await Json(ok)).GetProperty("id").GetInt32();

        var repetido = await http.PostAsJsonAsync("/api/clientes", new { nome = "Outra", documento = "52998224725" });
        Assert.Equal(HttpStatusCode.BadRequest, repetido.StatusCode);

        var edit = await http.PutAsJsonAsync($"/api/clientes/{id}", new { nome = "Maria S. Souza", documento = "52998224725", telefone = "11999991111", email = "m@x.com" });
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);

        using var db = banco.CriarContexto();
        Assert.Equal("Maria S. Souza", db.Clientes.Single(c => c.Id == id).Nome);
        var tipos = db.Atividades.Select(a => a.Tipo).ToList();
        Assert.Contains(TipoAtividade.ClienteCadastradoNoCelular, tipos);
        Assert.Contains(TipoAtividade.ClienteEditadoNoCelular, tipos);
        Assert.All(db.Atividades.ToList(), a => Assert.Equal("Lucas", a.Operador));
    }

    [Fact]
    public async Task Baixa_parcial_quita_so_o_valor_e_grava_o_operador_do_celular()
    {
        using var banco = new BancoDeTeste();
        var (clienteId, _) = SemearVendaAPrazo(banco);
        var (servidor, http) = await Entrar(banco, PessoaDoCelular.Dono("Ana Caixa"));
        await using var _s = servidor;

        var r = await http.PostAsJsonAsync($"/api/clientes/{clienteId}/pagamentos", new { valorCentavos = 4000, forma = (int)FormaPagamento.Pix });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var j = await Json(r);
        Assert.Equal(4000, j.GetProperty("quitadoCentavos").GetInt64());
        Assert.Equal(0, j.GetProperty("creditoGeradoCentavos").GetInt64());
        Assert.Equal(6000, j.GetProperty("dividaDepoisCentavos").GetInt64());

        using var db = banco.CriarContexto();
        var pag = db.PagamentosCliente.Single();
        Assert.Equal("Ana Caixa", pag.Operador);
        Assert.Contains(TipoAtividade.PagamentoRecebidoNoCelular, db.Atividades.Select(a => a.Tipo).ToList());
    }

    [Fact]
    public async Task Baixa_maior_que_a_divida_quita_tudo_e_a_sobra_vira_credito()
    {
        using var banco = new BancoDeTeste();
        var (clienteId, _) = SemearVendaAPrazo(banco);
        var (servidor, http) = await Entrar(banco, PessoaDoCelular.Dono());
        await using var _s = servidor;

        var previa = await Json(await http.GetAsync($"/api/clientes/{clienteId}/pagamentos/previa?valorCentavos=13000"));
        Assert.Equal(10000, previa.GetProperty("quitaCentavos").GetInt64());
        Assert.Equal(3000, previa.GetProperty("viraCreditoCentavos").GetInt64());

        var r = await Json(await http.PostAsJsonAsync($"/api/clientes/{clienteId}/pagamentos", new { valorCentavos = 13000, forma = (int)FormaPagamento.Dinheiro }));
        Assert.Equal(10000, r.GetProperty("quitadoCentavos").GetInt64());
        Assert.Equal(3000, r.GetProperty("creditoGeradoCentavos").GetInt64());
        Assert.Equal(3000, r.GetProperty("creditoAtualCentavos").GetInt64());
        Assert.Equal(0, r.GetProperty("dividaDepoisCentavos").GetInt64());

        var ficha = await Json(await http.GetAsync($"/api/clientes/{clienteId}"));
        Assert.Equal(3000, ficha.GetProperty("creditoCentavos").GetInt64());
        Assert.Equal(0, ficha.GetProperty("dividaCentavos").GetInt64());

        using var db = banco.CriarContexto();
        Assert.Equal(10000, db.PagamentosCliente.Single().ValorCentavos);
        Assert.Single(db.AjustesCreditoCliente.ToList());
    }

    [Fact]
    public async Task Baixa_repetida_com_a_mesma_chave_nao_lanca_duas_vezes()
    {
        using var banco = new BancoDeTeste();
        var (clienteId, _) = SemearVendaAPrazo(banco);
        var (servidor, http) = await Entrar(banco, PessoaDoCelular.Dono());
        await using var _s = servidor;

        var corpo = new { valorCentavos = 2500, forma = (int)FormaPagamento.Dinheiro, chaveRepeticao = "abc-123" };
        var a = await Json(await http.PostAsJsonAsync($"/api/clientes/{clienteId}/pagamentos", corpo));
        var b = await Json(await http.PostAsJsonAsync($"/api/clientes/{clienteId}/pagamentos", corpo));

        Assert.False(a.GetProperty("repetido").GetBoolean());
        Assert.True(b.GetProperty("repetido").GetBoolean());
        Assert.Equal(a.GetProperty("pagamentoId").GetInt32(), b.GetProperty("pagamentoId").GetInt32());
        using var db = banco.CriarContexto();
        Assert.Single(db.PagamentosCliente.ToList());
    }

    [Fact]
    public async Task Baixa_com_valor_ruim_ou_forma_a_prazo_responde_400()
    {
        using var banco = new BancoDeTeste();
        var (clienteId, _) = SemearVendaAPrazo(banco);
        var (servidor, http) = await Entrar(banco, PessoaDoCelular.Dono());
        await using var _s = servidor;

        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync($"/api/clientes/{clienteId}/pagamentos", new { valorCentavos = 0, forma = (int)FormaPagamento.Pix })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync($"/api/clientes/{clienteId}/pagamentos", new { valorCentavos = 100, forma = (int)FormaPagamento.APrazo })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync($"/api/clientes/99999/pagamentos", new { valorCentavos = 100, forma = (int)FormaPagamento.Pix })).StatusCode);
    }

    [Fact]
    public async Task Recibo_do_pagamento_sai_em_pdf_e_so_do_cliente_certo()
    {
        using var banco = new BancoDeTeste();
        DadosDeTeste.DefinirLoja(banco, "LOJA TESTE");
        var (clienteId, _) = SemearVendaAPrazo(banco);
        var (outro, _) = SemearVendaAPrazo(banco, nome: "Outro Cliente");
        var (servidor, http) = await Entrar(banco, PessoaDoCelular.Dono());
        await using var _s = servidor;

        var r = await Json(await http.PostAsJsonAsync($"/api/clientes/{clienteId}/pagamentos", new { valorCentavos = 1000, forma = (int)FormaPagamento.Pix }));
        var pid = r.GetProperty("pagamentoId").GetInt32();

        var pdf = await http.GetAsync($"/api/clientes/{clienteId}/pagamentos/{pid}/recibo.pdf");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync()).AsSpan(0, 4)));

        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"/api/clientes/{outro}/pagamentos/{pid}/recibo.pdf")).StatusCode);
    }

    [Fact]
    public async Task Clientes_so_com_permissao_de_clientes()
    {
        using var banco = new BancoDeTeste();
        var (clienteId, _) = SemearVendaAPrazo(banco);
        var (servidor, http) = await Entrar(banco, new PessoaDoCelular(5, "Vendedora", Permissao.Vender));
        await using var _s = servidor;

        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/clientes")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync($"/api/clientes/{clienteId}/pagamentos", new { valorCentavos = 100, forma = (int)FormaPagamento.Pix })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/api/clientes", new { nome = "X" })).StatusCode);
        // Vender dá acesso às vendas.
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/vendas")).StatusCode);
    }
}

public class CelularRotasAntigasTests
{
    private sealed class OrigemFixa(PessoaDoCelular? pessoa) : IOrigemDaPessoa
    {
        public PessoaDoCelular? PessoaAtual() => pessoa;
    }

    [Theory]
    [InlineData("/api/painel", HttpStatusCode.Forbidden)]
    [InlineData("/api/vendas/resumo?periodo=hoje", HttpStatusCode.OK)]
    [InlineData("/api/contagem", HttpStatusCode.Forbidden)]
    [InlineData("/api/saude", HttpStatusCode.OK)]
    public async Task Vendedor_so_ve_o_que_o_perfil_permite_nas_rotas_antigas(string rota, HttpStatusCode esperado)
    {
        using var banco = new BancoDeTeste();
        var pessoa = new PessoaDoCelular(5, "Vendedora", Permissao.Vender | Permissao.Clientes);
        var opcoes = new OpcoesCelular(new OrigemFixa(pessoa));
        await using var servidor = await ServidorMovel.IniciarAsync(banco.Fabrica, "123456", porta: 0, url: "http://127.0.0.1:0", celular: opcoes);
        using var http = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer() }) { BaseAddress = new Uri(servidor.Endereco) };
        await http.PostAsJsonAsync("/api/entrar", new { codigo = opcoes.Codigos.Gerar(pessoa) });

        Assert.Equal(esperado, (await http.GetAsync(rota)).StatusCode);
    }
}
