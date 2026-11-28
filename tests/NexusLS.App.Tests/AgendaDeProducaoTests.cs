using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

[Collection("OperadorAtual")]
public sealed class AgendaDeProducaoTests : IDisposable
{
    private static readonly DateTime Hoje = new(2026, 11, 10, 9, 0, 0);
    private readonly BancoDeTeste _banco = new();

    public void Dispose() => _banco.Dispose();

    private ProducaoService Servico() => new(_banco.Fabrica, new ProdutoService(_banco.Fabrica), () => Hoje);

    private static async Task Esperar(Func<bool> condicao)
    {
        for (var i = 0; i < 300 && !condicao(); i++) await Task.Delay(10);
        Assert.True(condicao(), "a tela não terminou de carregar");
    }

    private static DadosOrdemProducao Dados(string modelo, DateTime? prazo, int pecas) =>
        new(modelo, new Dictionary<string, int> { ["M"] = pecas }, PrevisaoTermino: prazo);

    [Theory]
    [InlineData(-1, SituacaoPrazo.Atrasada)]
    [InlineData(0, SituacaoPrazo.Hoje)]
    [InlineData(7, SituacaoPrazo.ProximosSeteDias)]
    [InlineData(8, SituacaoPrazo.MaisAdiante)]
    public void Situacao_do_prazo_conta_dias_corridos(int dias, SituacaoPrazo esperada) =>
        Assert.Equal(esperada, ProducaoService.SituacaoDoPrazo(Hoje.Date.AddDays(dias), Hoje));

    [Fact]
    public async Task Agenda_ordena_pelo_prazo_resume_e_deixa_remarcar()
    {
        var servico = Servico();
        await servico.CriarOrdemAsync(Dados("Sem data", null, 5));
        await servico.CriarOrdemAsync(Dados("Bermuda", Hoje.AddDays(3), 20));
        await servico.CriarOrdemAsync(Dados("Camiseta", Hoje.AddDays(-2), 30));
        var cancelada = await servico.CriarOrdemAsync(Dados("Cancelada", Hoje, 1));
        await servico.CancelarOrdemAsync(cancelada.Id);

        var vm = new FabricaViewModel(servico);
        await Esperar(() => vm.Agenda.Count == 3);

        Assert.Equal(new[] { "Camiseta", "Bermuda", "Sem data" }, vm.Agenda.Select(l => l.Modelo).ToArray());
        Assert.Equal("Atrasada 2 dias", vm.Agenda[0].Situacao);
        Assert.Contains("Atrasadas: 1 (30 peças)", vm.ResumoAgenda);
        Assert.Contains("Hoje e próximos 7 dias: 1 (20 peças)", vm.ResumoAgenda);

        vm.AgendaSelecionada = vm.Agenda[0];
        vm.AgPrevisao = Hoje.AddDays(10);
        vm.AgResponsavel = "Costura 2";
        await vm.SalvarPrazoCommand.ExecuteAsync(null);

        Assert.False(vm.MensagemEhErro, vm.Mensagem);
        Assert.Equal("Camiseta", vm.AgendaSelecionada!.Modelo);   // continua escolhida depois de reordenar
        Assert.Equal("Faltam 10 dias", vm.AgendaSelecionada.Situacao);
        Assert.Equal("Costura 2", vm.AgendaSelecionada.Responsavel);
        Assert.Contains("Atrasadas: 0", vm.ResumoAgenda);

        await vm.AvancarEtapaDaAgendaCommand.ExecuteAsync(null);
        Assert.Equal("2. Corte", vm.AgendaSelecionada!.Etapa);

        var pasta = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (pasta is not null) Capturador.SalvarAgendaDeProducao(vm, Path.Combine(pasta, "agenda-producao.png"));
    }

    [Fact]
    public async Task Sem_escolher_ordem_ou_com_ordem_cancelada_o_prazo_nao_muda()
    {
        var servico = Servico();
        var ordem = await servico.CriarOrdemAsync(Dados("Boné", null, 2));
        await servico.CancelarOrdemAsync(ordem.Id);
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => servico.ReprogramarAsync(ordem.Id, Hoje, null));

        var vm = new FabricaViewModel(servico);
        await Esperar(() => vm.Ordens.Count == 1);
        await vm.SalvarPrazoCommand.ExecuteAsync(null);
        Assert.True(vm.MensagemEhErro);
        Assert.Contains("Escolha uma ordem", vm.Mensagem);
    }
}
