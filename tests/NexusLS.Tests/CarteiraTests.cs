using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>Gestão › Carteira: painel em cima do financeiro, cartões de crédito, metas e despesas fixas.</summary>
public class CarteiraTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private DateTime _agora = new(2026, 12, 18, 10, 0, 0);
    private readonly CarteiraService _svc;
    public CarteiraTests() { _svc = new CarteiraService(_banco.Fabrica, () => _agora, (_, _) => Task.FromResult(new Dictionary<string, long> { ["Carla"] = 300000, ["Rafael"] = 120000 })); }
    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task Entrada_e_saida_mexem_no_saldo_e_aparecem_nos_movimentos()
    {
        var antes = (await _svc.ObterResumoAsync()).SaldoTotalCentavos;
        await _svc.EntradaAsync("Venda de balcão", 50000);
        await _svc.SaidaAsync("Material de limpeza", 12000, "Limpeza");
        var r = await _svc.ObterResumoAsync();
        Assert.Equal(antes + 50000 - 12000, r.SaldoTotalCentavos);
        Assert.Equal(6, r.Grafico.Count);
        var mov = await _svc.MovimentosRecentesAsync();
        Assert.Contains(mov, m => m.Descricao == "Venda de balcão" && m.Entrada);
        Assert.Contains(mov, m => m.Descricao == "Material de limpeza" && !m.Entrada);
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => _svc.EntradaAsync("x", 0));
    }

    [Fact]
    public async Task Transferencia_nao_muda_o_saldo_total_e_conta_nova_vira_cartaozinho()
    {
        var banco = await _svc.NovaContaAsync("Nubank", 100000, "#6D28D9", "12345678");
        Assert.Equal("5678", banco.Final);
        var total = (await _svc.ObterResumoAsync()).SaldoTotalCentavos;
        var caixa = (await _svc.ObterResumoAsync()).Contas.First(c => c.EhCaixa);
        await _svc.EntradaAsync("Reforço", 30000, caixa.Id);
        await _svc.TransferirAsync(caixa.Id, banco.Id, 20000);
        var r = await _svc.ObterResumoAsync();
        Assert.Equal(total + 30000, r.SaldoTotalCentavos);
        Assert.Equal(120000, r.Contas.First(c => c.Id == banco.Id).SaldoCentavos);
        Assert.Equal("#6D28D9", r.Contas.First(c => c.Id == banco.Id).Cor);
    }

    [Fact]
    public async Task Cartao_de_credito_tem_fatura_limite_e_pagar_zera()
    {
        var c = await _svc.NovoCartaoAsync("Itaú Black", "Visa", "9876", "#0B5CAD", 500000, 5, 20);
        await _svc.AdicionarCompraNoCartaoAsync(c.Id, "Tecidos", 150000);
        await _svc.AdicionarCompraNoCartaoAsync(c.Id, "Manutenção", 50000);
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => _svc.AdicionarCompraNoCartaoAsync(c.Id, "Passa do limite", 400000));
        var card = (await _svc.ListarCartoesAsync()).Single();
        Assert.Equal(200000, card.FaturaCentavos);
        Assert.Equal(300000, card.DisponivelCentavos);
        Assert.Equal(new DateTime(2026, 12, 20), card.Vencimento);
        Assert.Equal(2, card.DiasParaVencer);
        var saldoAntes = (await _svc.ObterResumoAsync()).SaldoTotalCentavos;
        await _svc.PagarFaturaAsync(c.Id);
        Assert.Equal(0, (await _svc.ListarCartoesAsync()).Single().FaturaCentavos);
        Assert.Equal(saldoAntes - 200000, (await _svc.ObterResumoAsync()).SaldoTotalCentavos);
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => _svc.PagarFaturaAsync(c.Id));
    }

    [Fact]
    public async Task Vencimento_do_cartao_que_ja_passou_vai_para_o_mes_seguinte()
    {
        await _svc.NovoCartaoAsync("Cartão", null, null, "#000000", 0, 1, 10);
        Assert.Equal(new DateTime(2027, 1, 10), (await _svc.ListarCartoesAsync()).Single().Vencimento);
    }

    [Fact]
    public async Task Metas_da_loja_e_dos_vendedores()
    {
        await _svc.SalvarMetaAsync("Loja", 1000000);
        await _svc.SalvarMetaAsync("Carla", 400000);
        await _svc.SalvarMetaAsync("Carla", 500000);   // atualiza, não duplica
        var l = await _svc.LucroEMetasAsync();
        Assert.Equal(1000000, l.MetaLojaCentavos);
        var carla = l.Vendedores.First(v => v.Nome == "Carla");
        Assert.Equal(500000, carla.MetaCentavos);
        Assert.Equal(0.6, carla.Fracao, 3);
        Assert.Equal(0, l.Vendedores.First(v => v.Nome == "Rafael").MetaCentavos);
    }

    [Fact]
    public async Task Despesa_fixa_vira_conta_a_pagar_uma_vez_por_mes()
    {
        await _svc.SalvarFixaAsync(null, "Aluguel", 250000, 5, null, true);
        await _svc.SalvarFixaAsync(null, "Internet", 12000, 10, null, false);
        Assert.Equal(1, await _svc.LancarFixasDoMesAsync());
        Assert.Equal(0, await _svc.LancarFixasDoMesAsync());
        _agora = new DateTime(2027, 1, 3);
        Assert.Equal(1, await _svc.LancarFixasDoMesAsync());
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => _svc.SalvarFixaAsync(null, "Ruim", 100, 31, null, true));
        var lista = await _svc.ListarFixasAsync();
        await _svc.RemoverFixaAsync(lista[0].Id);
        Assert.Single(await _svc.ListarFixasAsync());
    }

    // ----- dados do cartão: sempre criptografados -----
    private sealed class ProtetorTeste : NexusLS.Core.Sincronizacao.Firebase.IProtetorSegredo
    {
        public string Proteger(string t) => "PROT:" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(t));
        public string? Desproteger(string p) => p.StartsWith("PROT:") ? System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(p[5..])) : null;
    }

    [Fact]
    public async Task Numero_do_cartao_fica_criptografado_no_banco_e_so_aparece_ao_pedir()
    {
        var svc = new CarteiraService(_banco.Fabrica, () => _agora, null, new ProtetorTeste());
        var c = await svc.NovoCartaoAsync("Nubank Roxinho", null, null, "#8A05BE", 300000, 5, 12,
            new CarteiraService.DadosDoCartao("5555 4444 3333 1111", "09/30", "LUCAS"));
        await using (var db = _banco.Fabrica.CreateDbContext())
        {
            var linha = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstAsync(Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsNoTracking(db.CartoesCredito), x => x.Id == c.Id);
            Assert.Equal("1111", linha.Final);                       // só os 4 últimos ficam à vista
            Assert.Equal("Mastercard", linha.Bandeira);              // bandeira descoberta pelo número
            Assert.NotNull(linha.DadosProtegidos);
            Assert.DoesNotContain("5555", linha.DadosProtegidos!);   // nada do número em texto claro
            Assert.DoesNotContain("4444", linha.DadosProtegidos!);
            Assert.DoesNotContain("LUCAS", linha.DadosProtegidos!);
        }
        var d = await svc.RevelarDadosAsync(c.Id);
        Assert.Equal("5555444433331111", d!.Numero);
        Assert.Equal("09/30", d.Validade);
        Assert.True(await svc.TemDadosGuardadosAsync(c.Id));
    }

    [Fact]
    public async Task Sem_criptografia_ou_com_numero_errado_o_cartao_com_numero_nao_e_guardado()
    {
        var semProtetor = new CarteiraService(_banco.Fabrica, () => _agora);
        await Assert.ThrowsAsync<NexusLS.Core.Services.RegraDeNegocioException>(() => semProtetor.NovoCartaoAsync("X", null, null, "#000000", 0, 1, 10, new CarteiraService.DadosDoCartao("4111111111111111", "08/29", "A")));
        var svc = new CarteiraService(_banco.Fabrica, () => _agora, null, new ProtetorTeste());
        await Assert.ThrowsAsync<NexusLS.Core.Services.RegraDeNegocioException>(() => svc.NovoCartaoAsync("X", null, null, "#000000", 0, 1, 10, new CarteiraService.DadosDoCartao("4111111111111112", "08/29", "A")));
        Assert.Equal("Visa", CarteiraService.BandeiraDoNumero("4111111111111111"));
        Assert.Equal("American Express", CarteiraService.BandeiraDoNumero("378282246310005"));
        Assert.True(CarteiraService.NumeroValido("4111 1111 1111 1111"));
        Assert.False(CarteiraService.NumeroValido("1234"));
    }
}
