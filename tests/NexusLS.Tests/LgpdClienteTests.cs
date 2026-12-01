using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.Tests;

public sealed class LgpdClienteTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly ClienteService _clientes;

    public LgpdClienteTests() => _clientes = new ClienteService(_banco.Fabrica);

    public void Dispose() => _banco.Dispose();

    private Task<Cliente> Maria() => _clientes.CadastrarAsync(new DadosCliente("Maria Souza", "123.456.789-09", "11 91234-5678",
        "prefere azul", 10000, Email: "maria@exemplo.com", Cidade: "Franca", Endereco: "Rua A", DataNascimento: new DateTime(1990, 5, 1)));

    [Fact]
    public async Task Exporta_os_dados_e_anonimiza_sem_deixar_o_nome()
    {
        var c = await Maria();
        var csv = ExportadorCsv.DadosDoTitular(await _clientes.DadosDoTitularAsync(c.Id));
        Assert.Contains("maria@exemplo.com", csv);
        Assert.Contains("01/05/1990", csv);

        await _clientes.AnonimizarAsync(c.Id);

        var depois = await _clientes.DadosDoTitularAsync(c.Id);
        foreach (var dado in new[] { "Maria", "123.456", "91234", "maria@", "Franca", "Rua A", "01/05/1990", "azul" })
            Assert.DoesNotContain(depois, d => d.Valor.Contains(dado));
        var salvo = (await _clientes.ListarParaExportacaoAsync()).Single();
        Assert.False(salvo.Ativo);
        Assert.Equal($"Cliente anonimizado nº {c.Id}", salvo.Nome);
    }

    [Fact]
    public async Task Entrega_e_anonimizacao_ficam_na_trilha_sem_o_nome()
    {
        var c = await Maria();
        await _clientes.RegistrarEntregaDeDadosAsync(c.Id);
        await _clientes.AnonimizarAsync(c.Id);

        var lista = await new AtividadeService(_banco.Fabrica).ListarAsync();
        Assert.Contains(lista, a => a.Tipo == TipoAtividade.DadosEntreguesAoTitular && a.Referencia == $"Cliente nº {c.Id}");
        Assert.Contains(lista, a => a.Tipo == TipoAtividade.ClienteAnonimizado);
        Assert.DoesNotContain(lista, a => a.Descricao.Contains("Maria"));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => _clientes.RegistrarEntregaDeDadosAsync(9999));
    }

    [Fact]
    public async Task Cliente_com_credito_a_favor_nao_e_anonimizado()
    {
        var c = await Maria();
        await _clientes.AjustarCreditoAsync(c.Id, 5000, "devolução");

        await Assert.ThrowsAsync<RegraDeNegocioException>(() => _clientes.AnonimizarAsync(c.Id));

        Assert.Equal("Maria Souza", (await _clientes.ListarParaExportacaoAsync()).Single().Nome);
    }
}
