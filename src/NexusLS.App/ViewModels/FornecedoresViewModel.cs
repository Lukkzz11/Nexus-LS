using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

public sealed record LinhaFornecedor(
    Fornecedor Fornecedor,
    long TotalComprasCentavos)
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public int Id => Fornecedor.Id;
    public string Nome => Fornecedor.Nome;
    public string DocumentoTexto => string.IsNullOrWhiteSpace(Fornecedor.Documento) ? "—" : Fornecedor.Documento;
    public string TelefoneTexto => string.IsNullOrWhiteSpace(Fornecedor.Telefone) ? "—" : Fornecedor.Telefone;
    public string EmailTexto => string.IsNullOrWhiteSpace(Fornecedor.Email) ? "—" : Fornecedor.Email;
    public string ComprasTexto => (TotalComprasCentavos / 100m).ToString("C2", PtBr);
    public bool Ativo => Fornecedor.Ativo;
    public bool Inativo => !Fornecedor.Ativo;
}

/// <summary>Cadastro de fornecedores: nome, CNPJ/CPF, telefone, e-mail, total de compras e observação. Fornecedor desativado some da busca.</summary>
public partial class FornecedoresViewModel : ViewModelBase
{
    private readonly FornecedorService _fornecedores;
    private readonly CompraService? _compras;
    private int _versaoBusca;
    private bool _silenciar;

    public FornecedoresViewModel(FornecedorService fornecedores, CompraService? compras = null)
    {
        _fornecedores = fornecedores;
        _compras = compras;
        Novo();
        Carregamento = BuscarAsync();
    }

    public Task Carregamento { get; }

    public ObservableCollection<Fornecedor> Fornecedores { get; } = new();
    public ObservableCollection<LinhaFornecedor> Linhas { get; } = new();

    [ObservableProperty] private string _busca = "";
    [ObservableProperty] private bool _mostrarInativos;
    [ObservableProperty] private Fornecedor? _selecionado;
    [ObservableProperty] private LinhaFornecedor? _linhaSelecionada;
    [ObservableProperty] private bool _modalAberto;

    [ObservableProperty] private string _nome = "";
    [ObservableProperty] private string _documento = "";
    [ObservableProperty] private string _telefone = "";
    [ObservableProperty] private string _email = "";
    [ObservableProperty] private string _observacao = "";
    [ObservableProperty] private string _pedidoMinimoTexto = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TituloFormulario))]
    [NotifyPropertyChangedFor(nameof(Editando))]
    [NotifyPropertyChangedFor(nameof(TextoAtivar))]
    private int? _editandoId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoAtivar))]
    private bool _editandoAtivo = true;

    public bool Editando => EditandoId is not null;
    public string TituloFormulario => Editando ? "Editar fornecedor" : "Novo fornecedor";
    public string TextoAtivar => EditandoAtivo ? "Desativar" : "Reativar";
    public bool ListaVazia => Linhas.Count == 0;
    public bool MostrarMensagemLista => !ModalAberto && !string.IsNullOrWhiteSpace(Mensagem);

    partial void OnModalAbertoChanged(bool value) => OnPropertyChanged(nameof(MostrarMensagemLista));

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(Mensagem)) OnPropertyChanged(nameof(MostrarMensagemLista));
    }

    partial void OnBuscaChanged(string value) => _ = BuscarAsync();
    partial void OnMostrarInativosChanged(bool value) => _ = BuscarAsync();

    partial void OnSelecionadoChanged(Fornecedor? value)
    {
        if (_silenciar || value is null) return;
        CarregarParaEdicao(value);
        _silenciar = true;
        LinhaSelecionada = Linhas.FirstOrDefault(l => l.Id == value.Id);
        _silenciar = false;
    }

    partial void OnLinhaSelecionadaChanged(LinhaFornecedor? value)
    {
        if (_silenciar || value is null) return;
        CarregarParaEdicao(value.Fornecedor);
        _silenciar = true;
        Selecionado = value.Fornecedor;
        _silenciar = false;
    }

    private void CarregarParaEdicao(Fornecedor value)
    {
        EditandoId = value.Id;
        EditandoAtivo = value.Ativo;
        Nome = value.Nome;
        Documento = value.Documento ?? "";
        Telefone = value.Telefone ?? "";
        Email = value.Email ?? "";
        Observacao = value.Observacao ?? "";
        PedidoMinimoTexto = value.PedidoMinimoCentavos > 0 ? Dinheiro.FormatarParaEdicao(value.PedidoMinimoCentavos) : "";
        Mensagem = "";
    }

    [RelayCommand]
    private void Novo()
    {
        EditandoId = null;
        EditandoAtivo = true;
        Nome = Documento = Telefone = Email = Observacao = PedidoMinimoTexto = "";
        Mensagem = "";
        _silenciar = true;
        Selecionado = null;
        LinhaSelecionada = null;
        _silenciar = false;
    }

    [RelayCommand]
    private void AbrirNovo()
    {
        Novo();
        ModalAberto = true;
    }

    [RelayCommand]
    private void AbrirEditar(LinhaFornecedor? linha)
    {
        var alvo = linha ?? LinhaSelecionada;
        if (alvo is null) return;
        _silenciar = true;
        LinhaSelecionada = alvo;
        Selecionado = alvo.Fornecedor;
        _silenciar = false;
        CarregarParaEdicao(alvo.Fornecedor);
        ModalAberto = true;
    }

    [RelayCommand]
    private void FecharModal()
    {
        if (!ModalAberto) return;
        ModalAberto = false;
        if (MensagemEhErro) Mensagem = "";
    }

    [RelayCommand]
    private Task BuscarAsync() => ExecutarAsync(async () =>
    {
        var versao = ++_versaoBusca;
        var lista = await _fornecedores.BuscarAsync(Busca, MostrarInativos);
        var totais = new Dictionary<int, long>();
        if (_compras is not null)
        {
            var todasCompras = await _compras.ListarAsync(new DateTime(2000, 1, 1), new DateTime(2100, 1, 1));
            foreach (var c in todasCompras)
            {
                if (c.Cancelada || c.FornecedorId is not int fid) continue;
                totais[fid] = totais.GetValueOrDefault(fid) + c.TotalCentavos;
            }
        }
        if (versao != _versaoBusca) return;
        var id = EditandoId;
        _silenciar = true;
        Fornecedores.Clear();
        Linhas.Clear();
        foreach (var f in lista)
        {
            Fornecedores.Add(f);
            Linhas.Add(new LinhaFornecedor(f, totais.GetValueOrDefault(f.Id)));
        }
        Selecionado = Fornecedores.FirstOrDefault(f => f.Id == id);
        LinhaSelecionada = Linhas.FirstOrDefault(l => l.Id == id);
        _silenciar = false;
        OnPropertyChanged(nameof(ListaVazia));
    });

    [RelayCommand]
    private Task SalvarAsync() => ExecutarAsync(async () =>
    {
        long pedidoMinimo = 0;
        if (!string.IsNullOrWhiteSpace(PedidoMinimoTexto) && !Dinheiro.TentarConverter(PedidoMinimoTexto, out pedidoMinimo))
            throw new RegraDeNegocioException("O pedido mínimo deve ser um valor em reais. Exemplo: 500,00");
        var dados = new DadosFornecedor(Nome, Documento, Telefone, Email, Observacao, pedidoMinimo);
        if (EditandoId is int id)
        {
            await _fornecedores.EditarAsync(id, dados);
            await BuscarAsync();
            ModalAberto = false;
            MostrarSucesso("Fornecedor atualizado.");
        }
        else
        {
            var novo = await _fornecedores.CadastrarAsync(dados);
            await BuscarAsync();
            Novo();
            ModalAberto = false;
            MostrarSucesso($"Fornecedor \"{novo.Nome}\" cadastrado.");
        }
    });

    [RelayCommand]
    private Task AlternarAtivoAsync() => ExecutarAsync(async () =>
    {
        if (EditandoId is not int id) return;
        if (EditandoAtivo) await _fornecedores.DesativarAsync(id);
        else await _fornecedores.ReativarAsync(id);
        EditandoAtivo = !EditandoAtivo;
        await BuscarAsync();
        ModalAberto = false;
        MostrarSucesso(EditandoAtivo ? "Fornecedor reativado." : "Fornecedor desativado.");
    });
}
