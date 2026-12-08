using NexusLS.Core.Metas;
using NexusLS.Core.Services;
using Xunit;

namespace NexusLS.Tests;

public sealed class ResumoDoDiaTests
{
    private static readonly DateTime Dia = new(2026, 12, 8);

    [Fact]
    public void Total_pico_comparacao_e_telas()
    {
        var vendas = new List<(DateTime, long)>
        {
            (Dia.AddHours(10.2), 10_000), (Dia.AddHours(17.1), 20_000), (Dia.AddHours(17.8), 15_000),
        };
        var campeao = new ProdutoMaisVendido(1, 7, "Bermuda tactel azul", null, 23, 103_500, 9);
        var r = ResumoDoDia.Montar(Dia, vendas, 30_000, campeao, new SituacaoMeta(45_000, 40_000));
        Assert.Equal(45_000, r.TotalCentavos);
        Assert.Equal(3, r.Vendas);
        Assert.Equal(15_000, r.TicketMedioCentavos);
        Assert.Equal(17, r.HoraDePico);
        Assert.Equal(50, r.VariacaoPercentual);
        Assert.True(r.MetaBatida);
        Assert.Equal(new[] { "total", "campeao", "pico", "comparacao" }, r.Telas());
    }

    [Fact]
    public void Dia_sem_venda_so_mostra_a_primeira_tela()
    {
        var r = ResumoDoDia.Montar(Dia, new List<(DateTime, long)>(), 0, null, null);
        Assert.Equal(0, r.TotalCentavos);
        Assert.Null(r.HoraDePico);
        Assert.Null(r.VariacaoPercentual);
        Assert.Equal(new[] { "total" }, r.Telas());
    }
}

public class ResumoDoDiaPdfTests
{
    [Fact]
    public void Gera_pdf_valido_com_e_sem_vendas()
    {
        var dia = new DateTime(2026, 12, 8);
        var vendas = new List<(DateTime, long)> { (dia.AddHours(10), 10_000), (dia.AddHours(17), 30_000) };
        var com = NexusLS.Core.Metas.ResumoDoDia.Montar(dia, vendas, 20_000, null, null);
        var sem = NexusLS.Core.Metas.ResumoDoDia.Montar(dia, new List<(DateTime, long)>(), 0, null, null);
        var loja = new NexusLS.Core.Models.ConfiguracaoLoja();
        foreach (var r in new[] { com, sem })
        {
            var bytes = NexusLS.Core.Pdf.DocumentosPdf.ResumoDoDiaPdf(r, loja);
            Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        }
        Assert.Equal("resumo-do-dia-2026-12-08.pdf", NexusLS.Core.Pdf.DocumentosPdf.NomeResumoDoDia(dia));
    }
}

public class EstoquePdfTests
{
    private static List<NexusLS.Core.Models.Produto> Produtos() => new()
    {
        new() { Nome = "Camiseta", Categoria = "Roupa", EstoqueAtual = 2, EstoqueMinimo = 5, PrecoCustoCentavos = 1000, PrecoVendaCentavos = 3000 },
        new() { Nome = "Bermuda", Categoria = "Roupa", EstoqueAtual = 9, EstoqueMinimo = 3, PrecoCustoCentavos = 2000, PrecoVendaCentavos = 6000 },
        new() { Nome = "Serviço", EstoqueAtual = NexusLS.Core.Models.Produto.EstoqueVirtual }
    };

    [Fact]
    public void Gera_os_tres_pdfs_e_reposicao_vazia()
    {
        var loja = new NexusLS.Core.Models.ConfiguracaoLoja();
        var f = new Func<byte[], bool>(b => System.Text.Encoding.ASCII.GetString(b, 0, 4) == "%PDF");
        Assert.True(f(NexusLS.Core.Pdf.DocumentosPdf.PosicaoDeEstoque(Produtos(), loja)));
        Assert.True(f(NexusLS.Core.Pdf.DocumentosPdf.ListaDeReposicao(Produtos(), loja)));
        Assert.True(f(NexusLS.Core.Pdf.DocumentosPdf.FolhaDeInventario(Produtos(), loja)));
        Assert.True(f(NexusLS.Core.Pdf.DocumentosPdf.ListaDeReposicao(new List<NexusLS.Core.Models.Produto>(), loja)));
    }
}
