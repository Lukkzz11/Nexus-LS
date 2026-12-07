using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Uma linha da lista de atividades, já com o texto pronto para a tela.</summary>
public record LinhaAtividade(string Quando, string Operador, string Tipo, string Descricao)
{
    public string Iniciais => ExtrairIniciais(Operador);

    private static string ExtrairIniciais(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome == "—") return "?";
        var partes = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length == 1) return partes[0][..Math.Min(2, partes[0].Length)].ToUpperInvariant();
        return $"{char.ToUpperInvariant(partes[0][0])}{char.ToUpperInvariant(partes[^1][0])}";
    }
}

/// <summary>Trilha de atividades: quem cancelou, ajustou ou mudou o quê. Só leitura.</summary>
public partial class AtividadesViewModel : ViewModelBase
{
    private const string TodosOsTipos = "Todos os tipos";
    private const string TodasAsPessoas = "Todos";
    private readonly AtividadeService _atividades;
    private int _versao;

    public AtividadesViewModel(AtividadeService atividades, DateTime? hoje = null)
    {
        _atividades = atividades;
        var dia = (hoje ?? DateTime.Today).Date;
        _de = dia.AddDays(-6); // campos diretos: não disparam o carregamento duas vezes
        _ate = dia;
        Tipos.Add(TodosOsTipos);
        foreach (var t in Enum.GetValues<TipoAtividade>()) Tipos.Add(AtividadeService.NomeDoTipo(t));
        _tipoEscolhido = TodosOsTipos;
        Pessoas.Add(TodasAsPessoas);
        _pessoaEscolhida = TodasAsPessoas;
        Carregamento = CarregarAsync();
    }

    /// <summary>A primeira carga da lista (os testes esperam por ela).</summary>
    public Task Carregamento { get; }

    public ObservableCollection<LinhaAtividade> Linhas { get; } = new();
    public ObservableCollection<string> Tipos { get; } = new();
    public ObservableCollection<string> Pessoas { get; } = new();

    [ObservableProperty] private DateTime? _de;
    [ObservableProperty] private DateTime? _ate;
    [ObservableProperty] private string _tipoEscolhido;
    [ObservableProperty] private string _pessoaEscolhida;
    [ObservableProperty] private string _busca = "";
    [ObservableProperty] private string _resumo = "";

    public bool ListaVazia => Linhas.Count == 0;

    private bool _definindoPeriodo;
    private bool _atualizandoPessoas;

    partial void OnDeChanged(DateTime? value) { if (!_definindoPeriodo) _ = CarregarAsync(); }
    partial void OnAteChanged(DateTime? value) { if (!_definindoPeriodo) _ = CarregarAsync(); }
    partial void OnTipoEscolhidoChanged(string value) => _ = CarregarAsync();
    partial void OnPessoaEscolhidaChanged(string value) { if (!_atualizandoPessoas) _ = CarregarAsync(); }
    partial void OnBuscaChanged(string value) => _ = CarregarAsync();

    [RelayCommand]
    private Task CarregarAsync() => ExecutarAsync(async () =>
    {
        var versao = ++_versao;
        if (De is not DateTime de || Ate is not DateTime ate)
            throw new RegraDeNegocioException("Escolha as duas datas do período.");
        if (ate.Date < de.Date)
            throw new RegraDeNegocioException("A data final não pode ser antes da inicial.");

        TipoAtividade? tipo = Enum.GetValues<TipoAtividade>()
            .Cast<TipoAtividade?>().FirstOrDefault(t => AtividadeService.NomeDoTipo(t!.Value) == TipoEscolhido);

        var lista = await _atividades.ListarAsync(new FiltroAtividades(de, ate, tipo, Busca));
        if (versao != _versao) return;

        var nomes = lista.Select(a => a.Operador)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n!.Trim())
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        _atualizandoPessoas = true;
        var atual = PessoaEscolhida;
        Pessoas.Clear();
        Pessoas.Add(TodasAsPessoas);
        foreach (var n in nomes) Pessoas.Add(n);
        if (!string.IsNullOrWhiteSpace(atual) && atual != TodasAsPessoas && !Pessoas.Contains(atual))
            Pessoas.Add(atual);
        PessoaEscolhida = string.IsNullOrWhiteSpace(atual) ? TodasAsPessoas : atual;
        _atualizandoPessoas = false;

        var filtrada = PessoaEscolhida == TodasAsPessoas
            ? lista
            : lista.Where(a => string.Equals(a.Operador?.Trim(), PessoaEscolhida, StringComparison.CurrentCultureIgnoreCase)).ToList();

        Linhas.Clear();
        foreach (var a in filtrada)
            Linhas.Add(new LinhaAtividade(a.DataHora.ToString("dd/MM/yyyy HH:mm"), a.Operador ?? "—",
                AtividadeService.NomeDoTipo(a.Tipo), a.Descricao));

        Mensagem = "";
        Resumo = filtrada.Count == 0 ? "Nenhuma atividade neste período." : $"{filtrada.Count} atividade(s)";
        OnPropertyChanged(nameof(ListaVazia));
    });

    [RelayCommand] private void Hoje() => Definir(DateTime.Today, DateTime.Today);
    [RelayCommand] private void UltimosSeteDias() => Definir(DateTime.Today.AddDays(-6), DateTime.Today);
    [RelayCommand] private void MesAtual() => Definir(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1), DateTime.Today);

    private void Definir(DateTime de, DateTime ate)
    {
        _definindoPeriodo = true;
        De = de;
        Ate = ate;
        _definindoPeriodo = false;
        _ = CarregarAsync();
    }
}
