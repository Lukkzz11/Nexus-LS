using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

public sealed record LinhaAgenda(OrdemProducao Ordem, SituacaoPrazo Prazo, int Dias)
{
    public string Codigo => Ordem.Codigo;
    public string Modelo => Ordem.Modelo;
    public string Etapa => FabricaViewModel.NomeEtapa(Ordem.Status);
    public int Total => Ordem.TotalPlanejado;
    public string Responsavel => Ordem.Responsavel ?? "";
    public string Previsao => Ordem.PrevisaoTermino?.ToString("dd/MM/yyyy") ?? "";

    public string Situacao => Prazo switch
    {
        SituacaoPrazo.Atrasada => Dias == -1 ? "Atrasada 1 dia" : $"Atrasada {-Dias} dias",
        SituacaoPrazo.Hoje => "Vence hoje",
        SituacaoPrazo.SemData => "Sem data",
        _ => Dias == 1 ? "Falta 1 dia" : $"Faltam {Dias} dias"
    };
}

/// <summary>Agenda de produção: as ordens abertas pela data de término, com o que está atrasado primeiro.</summary>
public partial class FabricaViewModel
{
    public ObservableCollection<LinhaAgenda> Agenda { get; } = new();

    [ObservableProperty] private string _resumoAgenda = "";
    [ObservableProperty] private LinhaAgenda? _agendaSelecionada;
    [ObservableProperty] private DateTime? _agPrevisao;
    [ObservableProperty] private string _agResponsavel = "";

    partial void OnAgendaSelecionadaChanged(LinhaAgenda? value)
    {
        AgPrevisao = value?.Ordem.PrevisaoTermino;
        AgResponsavel = value?.Responsavel ?? "";
    }

    private void PreencherAgenda(IEnumerable<OrdemProducao> ordens)
    {
        var selecionada = AgendaSelecionada?.Ordem.Id;
        var hoje = _servico.Hoje;
        var linhas = ordens
            .Where(o => o.Status is not (StatusOrdemProducao.Concluida or StatusOrdemProducao.Cancelada))
            .Select(o => new LinhaAgenda(o, ProducaoService.SituacaoDoPrazo(o.PrevisaoTermino, hoje),
                o.PrevisaoTermino is DateTime d ? (d.Date - hoje).Days : 0))
            .OrderBy(l => l.Ordem.PrevisaoTermino ?? DateTime.MaxValue)
            .ThenBy(l => l.Ordem.Id)
            .ToList();

        Agenda.Clear();
        foreach (var l in linhas) Agenda.Add(l);
        AgendaSelecionada = Agenda.FirstOrDefault(l => l.Ordem.Id == selecionada);

        string Grupo(string nome, params SituacaoPrazo[] prazos)
        {
            var grupo = linhas.Where(l => prazos.Contains(l.Prazo)).ToList();
            return $"{nome}: {grupo.Count} ({grupo.Sum(l => l.Total)} peças)";
        }

        ResumoAgenda = linhas.Count == 0
            ? "Nenhuma ordem de produção em aberto."
            : string.Join("   ·   ",
                Grupo("Atrasadas", SituacaoPrazo.Atrasada),
                Grupo("Hoje e próximos 7 dias", SituacaoPrazo.Hoje, SituacaoPrazo.ProximosSeteDias),
                Grupo("Mais adiante", SituacaoPrazo.MaisAdiante),
                Grupo("Sem data", SituacaoPrazo.SemData));
    }

    private OrdemProducao DaAgenda() =>
        AgendaSelecionada?.Ordem ?? throw new RegraDeNegocioException("Escolha uma ordem na agenda.");

    [RelayCommand]
    private Task SalvarPrazoAsync() => ExecutarAsync(async () =>
    {
        var ordem = await _servico.ReprogramarAsync(DaAgenda().Id, AgPrevisao, AgResponsavel);
        await CarregarAsync();
        MostrarSucesso($"Prazo de {ordem.Codigo} salvo.");
    });

    [RelayCommand]
    private Task AvancarEtapaDaAgendaAsync() => ExecutarAsync(async () =>
    {
        var nova = await _servico.AvancarEtapaAsync(DaAgenda().Id);
        await CarregarAsync();
        MostrarSucesso($"{nova.Codigo} agora está em: {NomeEtapa(nova.Status)}.");
    });
}
