using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace NexusLS.App.ViewModels;

/// <summary>Uma aba dentro de um hub da Gestão (cria o ViewModel sob demanda na primeira abertura).</summary>
public sealed partial class AbaDoHub : ObservableObject
{
    private readonly Func<object> _criar;
    private object? _instancia;

    public AbaDoHub(string id, string titulo, Func<object> criar)
    {
        Id = id;
        Titulo = titulo;
        _criar = criar;
    }

    public string Id { get; }
    public string Titulo { get; }

    [ObservableProperty] private bool _ativa;

    public object ObterConteudo() => _instancia ??= _criar();
}

/// <summary>
/// Tela agrupadora da Gestão com título, subtítulo e abas internas (usada por Financeiro, Relatórios e Clientes)
/// para evitar dezenas de botões parecidos no menu lateral.
/// </summary>
public partial class GestaoHubViewModel : ObservableObject
{
    public GestaoHubViewModel(string titulo, string subtitulo, IEnumerable<AbaDoHub> abas, string? abaInicial = null)
    {
        Titulo = titulo;
        Subtitulo = subtitulo;
        Abas = new ObservableCollection<AbaDoHub>(abas);
        if (Abas.Count > 0)
        {
            var alvo = Abas.FirstOrDefault(a => string.Equals(a.Id, abaInicial, StringComparison.OrdinalIgnoreCase)) ?? Abas[0];
            SelecionarAba(alvo);
        }
    }

    public string Titulo { get; }
    public string Subtitulo { get; }
    public ObservableCollection<AbaDoHub> Abas { get; }

    [ObservableProperty] private object? _conteudoAtual;
    [ObservableProperty] private AbaDoHub? _abaAtual;

    [RelayCommand]
    private void SelecionarAba(AbaDoHub? aba)
    {
        if (aba is null) return;
        foreach (var item in Abas) item.Ativa = ReferenceEquals(item, aba);
        AbaAtual = aba;
        ConteudoAtual = aba.ObterConteudo();
    }
}
