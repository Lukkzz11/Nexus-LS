using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Documentos;

namespace NexusLS.App.ViewModels;

/// <summary>Uma linha da lista: o texto já vem pronto para a tela.</summary>
public sealed record LinhaDocumentoCelular(DocumentoDoCelular Documento)
{
    public string Titulo => Documento.Titulo;
    public string Detalhe => $"{Documento.RecebidoEm:dd/MM/yyyy HH:mm} · {Documento.Tipo} · {Documento.Paginas} pág.";
}

/// <summary>
/// "Documentos do celular": tudo o que foi escaneado pelo Nexus Mobile e chegou pelo Nexus Móvel.
/// Cada documento é um PDF com o texto lido guardado junto, então dá para buscar por qualquer palavra.
/// </summary>
public partial class DocumentosCelularViewModel : ViewModelBase
{
    private readonly ArmazemDocumentosCelular _armazem;
    private readonly Func<string, bool> _confirmar;
    private List<DocumentoDoCelular> _todos = [];

    public DocumentosCelularViewModel(ArmazemDocumentosCelular armazem, Func<string, bool>? confirmar = null)
    {
        _armazem = armazem;
        _confirmar = confirmar ?? (texto => CaixaDeMensagem.Mostrar(texto, "Documentos do celular", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
        Atualizar();
    }

    public ObservableCollection<LinhaDocumentoCelular> Linhas { get; } = new();
    public ObservableCollection<string> Tipos { get; } = new(["Documento", "Nota fiscal", "Comprovante", "Contrato", "Outro"]);

    [ObservableProperty] private string _busca = "";
    [NotifyPropertyChangedFor(nameof(TemSelecao))]
    [ObservableProperty] private LinhaDocumentoCelular? _selecionada;
    [ObservableProperty] private string _tituloEdit = "";
    [ObservableProperty] private string _tipoEdit = "Documento";
    [ObservableProperty] private string _observacaoEdit = "";
    [ObservableProperty] private string _textoLido = "";
    [ObservableProperty] private string _resumo = "";

    public bool TemSelecao => Selecionada is not null;
    public bool ListaVazia => Linhas.Count == 0;
    public string PastaDosDocumentos => _armazem.Pasta;

    partial void OnBuscaChanged(string value) => Filtrar();

    partial void OnSelecionadaChanged(LinhaDocumentoCelular? value)
    {
        TituloEdit = value?.Documento.Titulo ?? "";
        TipoEdit = value?.Documento.Tipo ?? "Documento";
        ObservacaoEdit = value?.Documento.Observacao ?? "";
        TextoLido = value is null ? "" : string.IsNullOrWhiteSpace(value.Documento.Texto)
            ? "(O celular não conseguiu ler texto nesta folha. O PDF tem só a imagem.)"
            : value.Documento.Texto;
    }

    /// <summary>Relê a pasta (a tela chama de tempos em tempos para mostrar o que acabou de chegar).</summary>
    [RelayCommand]
    public void Atualizar()
    {
        try
        {
            var novos = _armazem.Listar().ToList();
            if (_todos.Count == novos.Count && _todos.Select(d => d.Id).SequenceEqual(novos.Select(d => d.Id)))
            {
                return;
            }

            _todos = novos;
            Filtrar();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Mensagem = "Não consegui ler a pasta dos documentos do celular.";
            MensagemEhErro = true;
        }
    }

    private void Filtrar()
    {
        var idSelecionado = Selecionada?.Documento.Id;
        Linhas.Clear();
        foreach (var d in _todos.Where(d => ArmazemDocumentosCelular.Combina(d, Busca)))
        {
            Linhas.Add(new LinhaDocumentoCelular(d));
        }

        Selecionada = Linhas.FirstOrDefault(l => l.Documento.Id == idSelecionado);
        Resumo = _todos.Count == 0 ? "" : $"{_todos.Count} documento(s)";
        OnPropertyChanged(nameof(ListaVazia));
    }

    [RelayCommand]
    private void AbrirPdf()
    {
        if (Selecionada is not { } s || _armazem.CaminhoPdf(s.Documento.Id) is not { } caminho) return;
        Iniciar(caminho, "Não consegui abrir o PDF.");
    }

    [RelayCommand]
    private void MostrarNaPasta()
    {
        if (Selecionada is not { } s || _armazem.CaminhoPdf(s.Documento.Id) is not { } caminho) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{caminho}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Mensagem = "Não consegui abrir a pasta.";
            MensagemEhErro = true;
        }
    }

    [RelayCommand]
    private void CopiarTexto()
    {
        if (Selecionada is not { } s || string.IsNullOrWhiteSpace(s.Documento.Texto)) return;
        try
        {
            Clipboard.SetText(s.Documento.Texto);
            Mensagem = "Texto copiado.";
            MensagemEhErro = false;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            Mensagem = "Outro programa está usando a área de transferência. Tente de novo.";
            MensagemEhErro = true;
        }
    }

    [RelayCommand]
    private void Salvar()
    {
        if (Selecionada is not { } s) return;
        var id = s.Documento.Id;
        if (_armazem.Atualizar(id, TituloEdit, TipoEdit, ObservacaoEdit))
        {
            _todos = _armazem.Listar().ToList();
            Filtrar();
            Selecionada = Linhas.FirstOrDefault(l => l.Documento.Id == id);
            Mensagem = "Alterações salvas.";
            MensagemEhErro = false;
        }
    }

    [RelayCommand]
    private void Excluir()
    {
        if (Selecionada is not { } s) return;
        if (!_confirmar($"Apagar \"{s.Documento.Titulo}\" deste computador?\n\nO PDF e o texto lido serão apagados e não dá para desfazer.")) return;

        if (_armazem.Excluir(s.Documento.Id))
        {
            _todos = _armazem.Listar().ToList();
            Filtrar();
            Mensagem = "Documento apagado.";
            MensagemEhErro = false;
        }
    }

    /// <summary>Abre o Nexus Móvel (que recebe os documentos), se ele estiver instalado ao lado do Nexus.</summary>
    [RelayCommand]
    private void AbrirNexusMovel()
    {
        var exe = LocalizarNexusMovel();
        if (exe is null)
        {
            Mensagem = "Não encontrei o Nexus Móvel neste computador. Abra o NexusMovel.exe e deixe a janela aberta.";
            MensagemEhErro = true;
            return;
        }

        Iniciar(exe, "Não consegui abrir o Nexus Móvel.");
    }

    private static string? LocalizarNexusMovel()
    {
        var candidatos = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "NexusMovel.exe"),
            Path.Combine(AppContext.BaseDirectory, "movel", "NexusMovel.exe"),
            Path.Combine(AppContext.BaseDirectory, "..", "NexusMovel.exe")
        };
        return candidatos.Select(Path.GetFullPath).FirstOrDefault(File.Exists);
    }

    private void Iniciar(string caminho, string erro)
    {
        try
        {
            Process.Start(new ProcessStartInfo(caminho) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Mensagem = erro;
            MensagemEhErro = true;
        }
    }
}
