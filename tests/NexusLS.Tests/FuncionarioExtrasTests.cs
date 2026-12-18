using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>Abas Pagamento e Arquivos do funcionário: forma de pagamento, vales/bônus/descontos, cálculo do "a pagar" e arquivos.</summary>
public class FuncionarioExtrasTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly FuncionarioExtrasService _svc;
    public FuncionarioExtrasTests() { _svc = new FuncionarioExtrasService(_banco.Fabrica, () => new DateTime(2026, 12, 18, 10, 0, 0)); }
    public void Dispose() => _banco.Dispose();

    private async Task<int> CriarFuncionarioAsync()
    {
        var f = await new FuncionarioService(_banco.Fabrica).CadastrarAsync(new DadosFuncionario("Carla", PerfilFuncionario.Vendedor), "1234");
        return f.Id;
    }

    [Fact]
    public void Calculo_mensal_soma_salario_comissao_beneficios_e_bonus_e_tira_vales()
    {
        var p = new FuncionarioPagamento { Frequencia = "Mensal", Tipo = "Fixo + comissão", ValeTransporteCentavos = 20000, ValeAlimentacaoCentavos = 30000 };
        var lanc = new[]
        {
            new FuncionarioLancamento { Tipo = TipoLancamentoFuncionario.Bonus, ValorCentavos = 10000 },
            new FuncionarioLancamento { Tipo = TipoLancamentoFuncionario.Vale, ValorCentavos = 15000 },
            new FuncionarioLancamento { Tipo = TipoLancamentoFuncionario.Desconto, ValorCentavos = 5000 },
            new FuncionarioLancamento { Tipo = TipoLancamentoFuncionario.Pagamento, ValorCentavos = 999999 }
        };
        var total = FuncionarioExtrasService.CalcularAPagar(p, 200000, 30000, lanc, out var r);
        Assert.Equal(200000 + 30000 + 50000 + 10000 - 20000, total);
        Assert.Equal(20000, r.DescontosCentavos);
    }

    [Fact]
    public void Quinzenal_paga_metade_e_so_comissao_nao_paga_salario()
    {
        var q = new FuncionarioPagamento { Frequencia = "Quinzenal", Tipo = "Salário fixo" };
        Assert.Equal(100000, FuncionarioExtrasService.CalcularAPagar(q, 200000, 77777, Array.Empty<FuncionarioLancamento>(), out _));
        var c = new FuncionarioPagamento { Frequencia = "Mensal", Tipo = "Só comissão" };
        Assert.Equal(5000, FuncionarioExtrasService.CalcularAPagar(c, 200000, 5000, Array.Empty<FuncionarioLancamento>(), out _));
    }

    [Fact]
    public void A_pagar_nunca_fica_negativo()
    {
        var p = new FuncionarioPagamento { Tipo = "Salário fixo" };
        var lanc = new[] { new FuncionarioLancamento { Tipo = TipoLancamentoFuncionario.Vale, ValorCentavos = 900000 } };
        Assert.Equal(0, FuncionarioExtrasService.CalcularAPagar(p, 100000, 0, lanc, out _));
    }

    [Fact]
    public async Task Pagamento_salva_e_volta_e_sem_cadastro_devolve_padrao()
    {
        var id = await CriarFuncionarioAsync();
        var padrao = await _svc.ObterPagamentoAsync(id);
        Assert.Equal("Mensal", padrao.Frequencia);
        await _svc.SalvarPagamentoAsync(new FuncionarioPagamento { FuncionarioId = id, Frequencia = "Quinzenal", Tipo = "Fixo + comissão", ChavePix = "carla@x.com", MetaMensalCentavos = 500000 });
        await _svc.SalvarPagamentoAsync(new FuncionarioPagamento { FuncionarioId = id, Frequencia = "Semanal", Tipo = "Fixo + comissão", ChavePix = "carla@x.com" });
        var lido = await _svc.ObterPagamentoAsync(id);
        Assert.Equal("Semanal", lido.Frequencia);
        Assert.Equal("carla@x.com", lido.ChavePix);
    }

    [Fact]
    public async Task Lancamentos_entram_listam_e_saem()
    {
        var id = await CriarFuncionarioAsync();
        var l = await _svc.AdicionarLancamentoAsync(id, TipoLancamentoFuncionario.Vale, 15000, "Adiantamento");
        await _svc.AdicionarLancamentoAsync(id, TipoLancamentoFuncionario.Bonus, 5000, null);
        Assert.Equal(2, (await _svc.ListarLancamentosAsync(id)).Count);
        await _svc.RemoverLancamentoAsync(l.Id);
        Assert.Single(await _svc.ListarLancamentosAsync(id));
        await Assert.ThrowsAnyAsync<Exception>(() => _svc.AdicionarLancamentoAsync(id, TipoLancamentoFuncionario.Vale, 0, null));
    }

    [Fact]
    public async Task Arquivo_guarda_o_conteudo_lista_sem_ele_e_remove()
    {
        var id = await CriarFuncionarioAsync();
        var bytes = new byte[] { 1, 2, 3, 4 };
        var a = await _svc.AdicionarArquivoAsync(id, "folha.pdf", "Folha de pagamento", bytes);
        var lista = await _svc.ListarArquivosAsync(id);
        Assert.Single(lista);
        Assert.Equal("PDF", lista[0].Extensao);
        Assert.Equal(bytes, await _svc.LerArquivoAsync(a.Id));
        await _svc.RemoverArquivoAsync(a.Id);
        Assert.Empty(await _svc.ListarArquivosAsync(id));
        Assert.Null(await _svc.LerArquivoAsync(a.Id));
    }
}
