using NexusLS.Core.Models;
using NexusLS.Core.Vitrine;

namespace NexusLS.Tests;

public class TelaDeDescansoTests
{
    private static Produto P(string nome, long preco, int estoque = 5, bool ativo = true) =>
        new() { Nome = nome, PrecoVendaCentavos = preco, EstoqueAtual = estoque, Ativo = ativo };

    [Fact]
    public void Ofertas_vem_primeiro_pelo_maior_desconto_e_depois_os_destaques()
    {
        var cafe = P("Café 500 g", 1890);
        var biscoito = P("Biscoito", 349);
        var camisa = P("Camisa", 5990);
        var semNada = P("Meia", 1500);
        var ajustes = new Dictionary<string, AjusteProdutoCatalogo>
        {
            [cafe.Guid.ToString()] = new(PromocaoCentavos: 1499),
            [biscoito.Guid.ToString()] = new(PromocaoCentavos: 233),
            [camisa.Guid.ToString()] = new(Destaque: true),
            [semNada.Guid.ToString()] = new(),
        };

        var lista = PromocoesDaVitrine.Montar(new[] { biscoito, camisa, semNada, cafe }, ajustes);

        Assert.Equal(new[] { "Café 500 g", "Biscoito", "Camisa" }, lista.Select(p => p.Nome));
        Assert.Equal("Oferta", lista[0].Selo);
        Assert.Contains("18,90", lista[0].De);
        Assert.Contains("14,99", lista[0].Por);
        Assert.Equal("Destaque", lista[2].Selo);
        Assert.Null(lista[2].De);
    }

    [Fact]
    public void Fica_de_fora_inativo_sem_estoque_escondido_do_catalogo_e_promocao_que_nao_baixa_o_preco()
    {
        var inativo = P("Inativo", 1000, ativo: false);
        var zerado = P("Zerado", 1000, estoque: 0);
        var escondido = P("Escondido", 1000);
        var maisCaro = P("Mais caro", 1000);
        var semBaixa = P("Serviço", 1000, estoque: 0);
        semBaixa.VenderSemBaixa = true;
        var ajustes = new[] { inativo, zerado, escondido, maisCaro, semBaixa }
            .ToDictionary(p => p.Guid.ToString(), p => new AjusteProdutoCatalogo(PromocaoCentavos: 800));
        ajustes[escondido.Guid.ToString()] = new(Visivel: false, PromocaoCentavos: 800);
        ajustes[maisCaro.Guid.ToString()] = new(PromocaoCentavos: 1200);

        var lista = PromocoesDaVitrine.Montar(new[] { inativo, zerado, escondido, maisCaro, semBaixa }, ajustes);

        Assert.Equal(new[] { "Serviço" }, lista.Select(p => p.Nome));
    }

    [Fact]
    public void No_maximo_doze_e_a_foto_vem_do_caminho()
    {
        var produtos = Enumerable.Range(1, 20).Select(i => { var p = P("P" + i, 1000 + i); p.FotoArquivo = $"f{i}.jpg"; return p; }).ToList();
        var ajustes = produtos.ToDictionary(p => p.Guid.ToString(), _ => new AjusteProdutoCatalogo(Destaque: true));

        var lista = PromocoesDaVitrine.Montar(produtos, ajustes, f => "C:/fotos/" + f);

        Assert.Equal(PromocoesDaVitrine.Maximo, lista.Count);
        Assert.Equal("C:/fotos/f1.jpg", lista[0].Foto);
    }

    [Fact]
    public void Configuracao_padrao_e_minutos_fora_do_limite()
    {
        var c = new ConfiguracaoTelaDeDescanso();
        Assert.True(c.Ligada);
        Assert.Equal(3, c.MinutosValidos);
        Assert.Equal(4, c.ListaDeAvisos().Count);
        Assert.Equal(3, (c with { Minutos = 0 }).MinutosValidos);
        Assert.Equal(3, (c with { Minutos = 500 }).MinutosValidos);
        Assert.Equal(10, (c with { Minutos = 10 }).MinutosValidos);
        Assert.Equal("A    •    B", (c with { Avisos = " A \n\n B " }).TextoDaFaixa());
    }

    [Fact]
    public void Guarda_e_le_de_volta()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "nexusls-descanso-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new ConfiguracaoTelaDeDescansoStore(Path.Combine(pasta, "d.json"));
            Assert.True(store.Ler().Ligada); // sem arquivo: o padrão
            store.Salvar(new ConfiguracaoTelaDeDescanso(false, 7, "Só Pix"));
            var lida = store.Ler();
            Assert.False(lida.Ligada);
            Assert.Equal(7, lida.Minutos);
            Assert.Equal(new[] { "Só Pix" }, lida.ListaDeAvisos());
        }
        finally { if (Directory.Exists(pasta)) Directory.Delete(pasta, true); }
    }
}
