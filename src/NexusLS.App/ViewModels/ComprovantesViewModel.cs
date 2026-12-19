using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Uma pasta na lista da esquerda (com quantos documentos tem).</summary>
public sealed record PastaComprovante(string Nome, string Filtro, int Quantidade)
{
    public string Rotulo => Quantidade > 0 ? $"{Nome} · {Quantidade}" : Nome;
}

/// <summary>Um cartão de comprovante: o texto já vem pronto para a tela.</summary>
public sealed record LinhaComprovante(int Id, string Nome, string Pasta, string Extensao, string Detalhe, string Ligacao)
{
    public bool TemLigacao => Ligacao.Length > 0;
}

/// <summary>Gestão › Comprovantes: a pasta de documentos da loja (notas, boletos, contratos, pagamentos…).</summary>
public partial class ComprovantesViewModel : ViewModelBase
{
    private readonly ComprovanteService _servico;
    private readonly Func<string, bool> _confirmar;

    public ComprovantesViewModel(ComprovanteService servico, Func<string, bool>? confirmar = null)
    {
        _servico = servico;
        _confirmar = confirmar ?? (t => CaixaDeMensagem.Mostrar(t, "Comprovantes", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
        Carregamento = RecarregarAsync();
    }

    public Task Carregamento { get; }
    public ObservableCollection<PastaComprovante> Pastas { get; } = new();
    public ObservableCollection<LinhaComprovante> Itens { get; } = new();

    [ObservableProperty] private PastaComprovante? _pastaAtual;
    [ObservableProperty] private string _busca = "";
    [ObservableProperty] private string _resumo = "";
    public bool Vazio => Itens.Count == 0;

    /// <summary>A tela abre o seletor de arquivos (vazio/nulo = cancelou).</summary>
    public Func<string[]?> EscolherArquivos { get; set; } = () => null;
    /// <summary>A tela pergunta o nome da nova pasta (nulo = cancelou).</summary>
    public Func<string?> PedirNomeDaPasta { get; set; } = () => null;
    public Action<string> AbrirArquivoExterno { get; set; } = _ => { };
    /// <summary>A tela abre a ficha (nome, data, valor, ligação…) de um comprovante.</summary>
    public event Action<int>? PedirFicha;
    /// <summary>A tela abre a janela do QR; recebe a pasta onde o PDF vai ficar.</summary>
    public event Action<string>? PedirEscanear;

    partial void OnPastaAtualChanged(PastaComprovante? value) { if (!_carregando) _ = ExecutarAsync(FiltrarAsync); }
    partial void OnBuscaChanged(string value) { if (!_carregando) _ = ExecutarAsync(FiltrarAsync); }

    private bool _carregando;

    public async Task RecarregarAsync()
    {
        _carregando = true;
        try
        {
            var nomeAtual = PastaAtual?.Filtro ?? "";
            var contagem = await _servico.ContarPorPastaAsync();
            var todas = await _servico.ListarPastasAsync();
            Pastas.Clear();
            Pastas.Add(new PastaComprovante("Todos", "", contagem.Values.Sum()));
            foreach (var p in todas) Pastas.Add(new PastaComprovante(p, p, contagem.TryGetValue(p, out var n) ? n : 0));
            PastaAtual = Pastas.FirstOrDefault(p => p.Filtro == nomeAtual) ?? Pastas[0];
        }
        finally { _carregando = false; }
        await FiltrarAsync();
    }

    private async Task FiltrarAsync()
    {
        var lista = await _servico.ListarAsync(PastaAtual?.Filtro, Busca);
        Itens.Clear();
        foreach (var c in lista)
            Itens.Add(new LinhaComprovante(c.Id, c.Nome, c.Categoria, c.Extensao,
                $"{c.Data:dd/MM/yyyy}" + (c.ValorCentavos is { } v ? " · " + Dinheiro.Formatar(v) : ""),
                string.IsNullOrWhiteSpace(c.LigadoTipo) ? "" : c.LigadoTipo + (string.IsNullOrWhiteSpace(c.LigadoTexto) ? "" : ": " + c.LigadoTexto)));
        Resumo = Itens.Count == 1 ? "1 documento" : $"{Itens.Count} documentos";
        OnPropertyChanged(nameof(Vazio));
    }

    private string PastaParaNovos => string.IsNullOrEmpty(PastaAtual?.Filtro) ? "Outros" : PastaAtual!.Filtro;

    [RelayCommand]
    private Task AdicionarArquivoAsync() => ExecutarAsync(async () =>
    {
        var caminhos = EscolherArquivos();
        if (caminhos is not { Length: > 0 }) return;
        int ultimo = 0;
        foreach (var c in caminhos)
            ultimo = (await _servico.AdicionarAsync(Path.GetFileNameWithoutExtension(c), PastaParaNovos, File.GetLastWriteTime(c), null, Path.GetFileName(c), await File.ReadAllBytesAsync(c))).Id;
        await RecarregarAsync();
        MostrarSucesso(caminhos.Length == 1 ? "Documento guardado." : $"{caminhos.Length} documentos guardados.");
        if (caminhos.Length == 1) PedirFicha?.Invoke(ultimo);
    });

    [RelayCommand] private void EscanearComCelular() => PedirEscanear?.Invoke(PastaParaNovos);

    /// <summary>Chamado pela janela do QR quando o celular terminou: guarda o PDF montado das fotos.</summary>
    public async Task GuardarEscaneadoAsync(byte[] pdf, string pasta)
    {
        var c = await _servico.AdicionarAsync($"Escaneado {DateTime.Now:dd-MM HH:mm}", pasta, DateTime.Today, null, $"escaneado-{DateTime.Now:yyyyMMdd-HHmmss}.pdf", pdf);
        await RecarregarAsync();
        MostrarSucesso("Documento recebido do celular.");
        PedirFicha?.Invoke(c.Id);
    }

    [RelayCommand]
    private Task NovaPastaAsync() => ExecutarAsync(async () =>
    {
        var nome = PedirNomeDaPasta();
        if (string.IsNullOrWhiteSpace(nome)) return;
        await _servico.CriarPastaAsync(nome);
        await RecarregarAsync();
        PastaAtual = Pastas.FirstOrDefault(p => p.Filtro.Equals(nome.Trim(), StringComparison.OrdinalIgnoreCase)) ?? PastaAtual;
    });

    [RelayCommand] private void Editar(LinhaComprovante? linha) { if (linha is not null) PedirFicha?.Invoke(linha.Id); }

    [RelayCommand]
    private Task AbrirAsync(LinhaComprovante? linha) => ExecutarAsync(async () =>
    {
        if (linha is null) return;
        await AbrirPorIdAsync(linha.Id);
    });

    public async Task AbrirPorIdAsync(int id)
    {
        var c = await _servico.LerAsync(id) ?? throw new RegraDeNegocioException("Não achei este comprovante.");
        var pasta = Path.Combine(Path.GetTempPath(), "NexusLS-comprovantes");
        Directory.CreateDirectory(pasta);
        var destino = Path.Combine(pasta, $"{c.Id}-{c.ArquivoNome}");
        await File.WriteAllBytesAsync(destino, c.Conteudo);
        AbrirArquivoExterno(destino);
    }

    [RelayCommand]
    private Task ExcluirAsync(LinhaComprovante? linha) => ExecutarAsync(async () =>
    {
        if (linha is null || !_confirmar($"Excluir \"{linha.Nome}\"? Isso não pode ser desfeito.")) return;
        await _servico.RemoverAsync(linha.Id);
        await RecarregarAsync();
    });
}
