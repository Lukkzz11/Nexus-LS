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

public class ClientePdfTests
{
    [Fact]
    public void Gera_ficha_extrato_e_lembrete_com_e_sem_divida()
    {
        var hoje = new DateTime(2026, 12, 8);
        var c = new NexusLS.Core.Models.Cliente { Id = 3, Nome = "Maria", Documento = "12345678909", Telefone = "11912345678" };
        var h = new NexusLS.Core.Services.HistoricoCliente(new List<NexusLS.Core.Models.Venda>(), 0, 0, 0, null);
        var devendo = new NexusLS.Core.Services.ContaCliente(new[]
        {
            new NexusLS.Core.Services.TituloAReceber(7, hoje.AddDays(-40), hoje.AddDays(-10), 10_000, 2_000)
        }, 2_000);
        var quite = new NexusLS.Core.Services.ContaCliente(new List<NexusLS.Core.Services.TituloAReceber>(), 0);
        var loja = new NexusLS.Core.Models.ConfiguracaoLoja();
        var pag = new List<NexusLS.Core.Models.PagamentoCliente> { new() { DataHora = hoje, ValorCentavos = 2_000 } };
        var ok = new Func<byte[], bool>(b => System.Text.Encoding.ASCII.GetString(b, 0, 4) == "%PDF");
        foreach (var conta in new[] { devendo, quite })
        {
            Assert.True(ok(NexusLS.Core.Pdf.DocumentosPdf.FichaDoCliente(c, h, conta, loja, hoje)));
            Assert.True(ok(NexusLS.Core.Pdf.DocumentosPdf.ExtratoDaConta(c, conta, pag, loja, hoje)));
            Assert.True(ok(NexusLS.Core.Pdf.DocumentosPdf.LembreteDePagamento(c, conta, loja, hoje)));
        }
    }
}

public class FuncionarioPdfTests
{
    [Fact]
    public void Gera_os_tres_pdfs_e_a_ficha_nunca_leva_o_pin()
    {
        var hoje = new DateTime(2026, 12, 8);
        var f = new NexusLS.Core.Models.Funcionario { Id = 2, Nome = "Ana", Cargo = "Vendedora", PinHash = "SEGREDO-HASH", RecuperacaoHash = "OUTRO-HASH", SalarioCentavos = 200_000 };
        var loja = new NexusLS.Core.Models.ConfiguracaoLoja();
        var linha = new NexusLS.Core.Services.LinhaComissao("Ana", 10, 500_000, 20_000, 2m);
        var ok = new Func<byte[], bool>(b => System.Text.Encoding.ASCII.GetString(b, 0, 4) == "%PDF");
        var ficha = NexusLS.Core.Pdf.DocumentosPdf.FichaDoFuncionario(f, loja, hoje, comSalario: false);
        Assert.True(ok(ficha));
        var texto = System.Text.Encoding.Latin1.GetString(ficha);
        Assert.DoesNotContain("SEGREDO-HASH", texto);
        Assert.DoesNotContain("OUTRO-HASH", texto);
        Assert.True(ok(NexusLS.Core.Pdf.DocumentosPdf.FichaDoFuncionario(f, loja, hoje, comSalario: true)));
        Assert.True(ok(NexusLS.Core.Pdf.DocumentosPdf.DesempenhoEComissao(f, linha, hoje.AddDays(-7), hoje, loja, hoje)));
        Assert.True(ok(NexusLS.Core.Pdf.DocumentosPdf.DesempenhoEComissao(f, null, hoje.AddDays(-7), hoje, loja, hoje)));
        Assert.True(ok(NexusLS.Core.Pdf.DocumentosPdf.ReciboDePagamento(f, linha.ComissaoCentavos, hoje.AddDays(-7), hoje, loja, hoje)));
    }
}

public class ComprovanteEstreitoTests
{
    private static NexusLS.Core.Models.Venda Venda(bool cancelada = false) => new()
    {
        Id = 41, DataHora = new DateTime(2026, 12, 8, 15, 30, 0), TotalCentavos = 15_000, SubtotalCentavos = 16_000, DescontoCentavos = 1_000,
        FormaPagamento = NexusLS.Core.Models.FormaPagamento.Pix, Operador = "Ana", Cancelada = cancelada, MotivoCancelamento = cancelada ? "Cliente desistiu" : null,
        Itens = { new() { NomeProduto = "Bermuda jeans com nome bem comprido para quebrar linha", Tamanho = "42", Quantidade = 2, PrecoUnitarioCentavos = 8_000, TotalCentavos = 16_000 } }
    };

    [Fact]
    public void Pagina_de_100mm_com_altura_livre_e_codigo_estavel()
    {
        var loja = new NexusLS.Core.Models.ConfiguracaoLoja { NomeLoja = "Loja" };
        var bytes = NexusLS.Core.Pdf.ComprovanteEstreito.Gerar(Venda(), loja);
        var txt = System.Text.Encoding.Latin1.GetString(bytes);
        Assert.StartsWith("%PDF", txt);
        Assert.Contains("/MediaBox [0 0 283.46 ", txt);
        if (Environment.GetEnvironmentVariable("NEXUSLS_PRINTS") is { Length: > 0 } pasta)
        {
            File.WriteAllBytes(Path.Combine(pasta, "estreito.pdf"), bytes);
            File.WriteAllBytes(Path.Combine(pasta, "estreito-cancelado.pdf"), NexusLS.Core.Pdf.ComprovanteEstreito.Gerar(Venda(true), loja));
        }
        var codigo = NexusLS.Core.Pdf.ComprovanteEstreito.CodigoDeConferencia(Venda());
        Assert.Matches("^41-[0-9A-F]{4}$", codigo);
        Assert.Equal(codigo, NexusLS.Core.Pdf.ComprovanteEstreito.CodigoDeConferencia(Venda()));
        Assert.NotEqual(codigo, NexusLS.Core.Pdf.ComprovanteEstreito.CodigoDeConferencia(Venda(cancelada: true)));
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(NexusLS.Core.Pdf.ComprovanteEstreito.Gerar(Venda(true), loja), 0, 4));
    }
}

public class VendasDoPeriodoPdfTests
{
    [Fact]
    public void Gera_pdf_com_e_sem_vendas()
    {
        var de = new DateTime(2026, 12, 1); var ate = new DateTime(2026, 12, 7);
        var v = new NexusLS.Core.Models.Venda { Id = 1, DataHora = de.AddHours(10), TotalCentavos = 5_000, Operador = "Ana", FormaPagamento = NexusLS.Core.Models.FormaPagamento.Pix };
        var cheio = new NexusLS.Core.Services.RelatorioVendas(de, ate, new[] { v }, 1, 0, 5_000, 0, 5_000,
            new[] { new NexusLS.Core.Services.ResumoForma(NexusLS.Core.Models.FormaPagamento.Pix, 1, 5_000) },
            new[] { new NexusLS.Core.Services.ResumoDia(de, 1, 5_000) });
        var vazio = new NexusLS.Core.Services.RelatorioVendas(de, ate, new List<NexusLS.Core.Models.Venda>(), 0, 0, 0, 0, 0,
            new List<NexusLS.Core.Services.ResumoForma>(), new List<NexusLS.Core.Services.ResumoDia>());
        var loja = new NexusLS.Core.Models.ConfiguracaoLoja();
        foreach (var r in new[] { cheio, vazio })
            Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(NexusLS.Core.Pdf.DocumentosPdf.VendasDoPeriodo(r, loja), 0, 4));
    }
}
