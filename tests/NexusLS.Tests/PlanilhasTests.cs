using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.Tests;

public sealed class PlanilhasTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly ProdutoService _produtos;
    private readonly PlanilhasService _planilhas;

    public PlanilhasTests()
    {
        _produtos = new ProdutoService(_banco.Fabrica);
        _planilhas = new PlanilhasService(_banco.Fabrica, _produtos, new EstoqueService(_banco.Fabrica));
    }

    public void Dispose() => _banco.Dispose();

    private async Task<Produto> ProdutoAsync(string nome = "Boné", int estoque = 10, long custo = 0)
    {
        var p = await _produtos.CadastrarAsync(new DadosProduto(nome, null, 3000, custo, 0), estoque);
        return (await _produtos.ListarComTamanhosAsync()).Single(x => x.Id == p.Id);
    }

    /// <summary>Preenche as colunas Contado, custo e varejo da primeira linha de produto.</summary>
    private static string Preencher(string csv, string contado, string custo = "", string varejo = "30,00")
    {
        var linhas = csv.Split("\r\n");
        var c = linhas[1].Split(';');
        c[5] = contado;
        c[6] = custo;
        c[7] = varejo;
        linhas[1] = string.Join(';', c);
        return string.Join("\r\n", linhas);
    }

    [Fact]
    public async Task Contagem_grava_quantidade_custo_e_preco_uma_vez_so()
    {
        await ProdutoAsync();
        var csv = Preencher(await _planilhas.ContagemAsync(), "7", "12,50", "35,00");

        var plano = await _planilhas.PlanejarContagemAsync(PlanilhaDeContagem.Analisar(csv)!);
        Assert.Equal(7, Assert.Single(plano.Quantidades).Para);
        Assert.Empty(await _planilhas.AplicarContagemAsync(plano));

        var p = (await _produtos.ListarComTamanhosAsync()).Single();
        Assert.Equal((7, 1250L, 3500L), (p.EstoqueAtual, p.PrecoCustoCentavos, p.PrecoVendaCentavos));
        Assert.True((await _planilhas.PlanejarContagemAsync(PlanilhaDeContagem.Analisar(csv)!)).Vazio);
    }

    [Fact]
    public async Task Planilha_sem_preenchimento_nao_muda_nada()
    {
        await ProdutoAsync(custo: 900);
        var plano = await _planilhas.PlanejarContagemAsync(PlanilhaDeContagem.Analisar(await _planilhas.ContagemAsync())!);
        Assert.True(plano.Vazio);
        Assert.Empty(plano.Problemas);
    }

    [Fact]
    public async Task Estoque_que_mudou_depois_de_gerar_nao_e_gravado()
    {
        var p = await ProdutoAsync();
        var csv = Preencher(await _planilhas.ContagemAsync(), "7");
        await new EstoqueService(_banco.Fabrica).AjustarAsync(p.Id, TipoMovimentacao.Entrada, 2, null);

        var plano = await _planilhas.PlanejarContagemAsync(PlanilhaDeContagem.Analisar(csv)!);

        Assert.Empty(plano.Quantidades);
        Assert.Single(plano.Problemas);
    }

    [Fact]
    public async Task Produto_que_nao_confere_e_quantidade_invalida_ficam_de_fora()
    {
        await ProdutoAsync();
        var csv = await _planilhas.ContagemAsync();

        var trocado = PlanilhaDeContagem.Analisar(Preencher(csv, "7").Replace("Boné", "Meia"))!;
        Assert.True((await _planilhas.PlanejarContagemAsync(trocado)).Vazio);

        var invalido = PlanilhaDeContagem.Analisar(Preencher(csv, "-3"))!;
        Assert.Single(invalido.Problemas);
        Assert.True((await _planilhas.PlanejarContagemAsync(invalido)).Vazio);
    }

    [Fact]
    public void Outras_planilhas_nao_sao_contagem() =>
        Assert.Null(PlanilhaDeContagem.Analisar(ExportadorCsv.Custos(Array.Empty<Produto>())));

    [Fact]
    public async Task Vendas_clientes_e_fluxo_somam_o_fiado()
    {
        var p = await ProdutoAsync(custo: 1000);
        var cliente = await new ClienteService(_banco.Fabrica).CadastrarAsync(new DadosCliente("Maria"));
        await using (var db = _banco.Fabrica.CreateDbContext())
        {
            db.Vendas.Add(new Venda
            {
                DataHora = new DateTime(2026, 9, 1, 10, 0, 0), ClienteId = cliente.Id, FormaPagamento = FormaPagamento.APrazo,
                SubtotalCentavos = 6000, DescontoCentavos = 600, TotalCentavos = 5400,
                Itens = { new ItemVenda { ProdutoId = p.Id, NomeProduto = p.Nome, Quantidade = 2, PrecoUnitarioCentavos = 3000,
                    TotalCentavos = 6000, CustoUnitarioCentavos = 1000 } }
            });
            db.Lancamentos.Add(new Lancamento
            {
                Tipo = TipoLancamento.Despesa, Descricao = "Aluguel", ValorCentavos = 100000,
                Vencimento = new DateTime(2026, 11, 10), CriadoEm = new DateTime(2026, 11, 1)
            });
            await db.SaveChangesAsync();
        }
        var hoje = new DateTime(2026, 11, 1);

        var vendas = await _planilhas.VendasELucroAsync(new DateTime(2026, 9, 1), hoje);
        Assert.Contains("09/2026;1;2;54,00;20,00;34,00;0,00", vendas);

        var clientes = await _planilhas.ClientesEFiadoAsync(hoje);
        Assert.Contains("Maria;;54,00;54,00;01/10/2026;31;01/09/2026;61;1;54,00;0,00", clientes);

        var fluxo = await _planilhas.FluxoDeCaixaAsync(hoje);
        Assert.Contains("Atrasado;54,00;0,00;54,00;54,00", fluxo);
        Assert.Contains("11/2026;0,00;1000,00;-1000,00;-946,00", fluxo);
        Assert.Contains("10/11/2026;Aluguel;;1000,00;Em aberto", fluxo);
    }
}
