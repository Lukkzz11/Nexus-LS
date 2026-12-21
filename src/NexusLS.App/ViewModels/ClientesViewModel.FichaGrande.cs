using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Uma anotação do caderno do cliente, com os textos prontos.</summary>
public sealed record LinhaAnotacao(string Texto, string Meta, string Venda = "")
{
    public bool TemVenda => Venda.Length > 0;
}

/// <summary>Uma compra na aba Compras da ficha grande, com as peças escritas (aparecem ao selecionar a linha).</summary>
public sealed record LinhaCompraGrande(string Data, string Numero, int Pecas, string Forma, string Total, string Itens, bool Cancelada, int VendaId = 0);

/// <summary>Uma barrinha da aba Resumo: nome, valor escrito e quanto da largura (0 a 1) ela ocupa.</summary>
public sealed record BarraResumo(string Nome, string Valor, double Parte)
{
    public System.Windows.GridLength Cheia => new(Parte, System.Windows.GridUnitType.Star);
    public System.Windows.GridLength Vazia => new(1 - Parte, System.Windows.GridUnitType.Star);
}

/// <summary>Uma linha simples de "nome … valor" (o que mais leva, como paga).</summary>
public sealed record LinhaValor(string Nome, string Valor);

/// <summary>
/// A ficha grande do cliente (modal por cima da lista de Clientes): quem é e os números à esquerda; Resumo, Compras,
/// Financeiro e o caderno de Anotações à direita. Usa os mesmos dados da ficha lateral e acrescenta o que só ela mostra.
/// </summary>
public partial class ClientesViewModel
{
    private static readonly string[] AtalhosPadrao =
        { "Pegou as peças", "Ficou de buscar", "Combinou pagar dia 10", "Pediu desconto", "Peça com defeito" };

    public IReadOnlyList<string> AtalhosAnotacao => AtalhosPadrao;
    public ObservableCollection<LinhaAnotacao> Anotacoes { get; } = new();
    public ObservableCollection<LinhaCompraGrande> ComprasGrande { get; } = new();
    public ObservableCollection<BarraResumo> ComprasPorMes { get; } = new();
    public ObservableCollection<LinhaValor> MaisLeva { get; } = new();
    public ObservableCollection<LinhaValor> ComoPaga { get; } = new();

    [ObservableProperty] private bool _fichaGrandeAberta;
    /// <summary>0 Resumo, 1 Compras, 2 Financeiro, 3 Anotações.</summary>
    [ObservableProperty] private int _abaGrande = 3;
    [ObservableProperty] private string _novaAnotacao = "";
    [ObservableProperty] private string _fichaContato = "";
    [ObservableProperty] private string _fichaDesde = "";
    [ObservableProperty] private string _fichaTicket = "—";
    [ObservableProperty] private string _fichaUltimaCompra = "—";
    [ObservableProperty] private string _fichaTotalComprado = "R$ 0,00";
    [ObservableProperty] private int _fichaAnotacoesQtd;
    [ObservableProperty] private string _fichaMostrandoCompras = "";
    public bool SemAnotacoes => Anotacoes.Count == 0;
    public bool SemComprasGrande => ComprasGrande.Count == 0;

    [RelayCommand]
    private void AbrirFichaGrande()
    {
        if (!EstaEditando) return;
        AbaGrande = 3;
        NovaAnotacao = "";
        FichaGrandeAberta = true;
    }

    [RelayCommand] private void FecharFichaGrande() => FichaGrandeAberta = false;

    /// <summary>Compra escolhida na aba Compras da ficha grande.</summary>
    [ObservableProperty] private LinhaCompraGrande? _compraGrandeSelecionada;
    /// <summary>Abre a edição das peças da compra (a janela liga); devolve verdadeiro se mudou.</summary>
    public Func<int, bool>? EditarCompra { get; set; }
    [ObservableProperty] private string _avisoCompra = "";

    [RelayCommand]
    private async Task EditarCompraSelecionadaAsync()
    {
        if (CompraGrandeSelecionada is not { VendaId: > 0 } c) { AvisoCompra = "Clique numa compra para editar."; return; }
        if (c.Cancelada) { AvisoCompra = "Compra cancelada não pode ser editada."; return; }
        AvisoCompra = "";
        if (EditarCompra?.Invoke(c.VendaId) == true && IdEditando is int id)
        {
            await CarregarHistoricoAsync(id);
            AvisoCompra = $"Compra #{c.VendaId} atualizada.";
        }
    }

    [RelayCommand] private void EscolherAbaGrande(string? n) { if (int.TryParse(n, out var i)) AbaGrande = i; }

    [RelayCommand] private void UsarAtalhoAnotacao(string? texto) { if (!string.IsNullOrEmpty(texto)) NovaAnotacao = texto; }

    /// <summary>"Editar dados": fecha a ficha grande e deixa a lateral na aba Dados.</summary>
    [RelayCommand]
    private void EditarDadosDaFicha()
    {
        FichaGrandeAberta = false;
        AbaFicha = "dados";
    }

    /// <summary>"Nova venda para este cliente": fecha a ficha grande e leva o cliente ao PDV.</summary>
    [RelayCommand]
    private void VenderDaFichaGrande()
    {
        FichaGrandeAberta = false;
        Vender();
    }

    [RelayCommand]
    private Task AnotarAsync() => ExecutarAsync(async () =>
    {
        if (IdEditando is not int id) return;
        await _clientes.AnotarAsync(id, NovaAnotacao);
        NovaAnotacao = "";
        await CarregarAnotacoesAsync(id);
    });

    private async Task CarregarAnotacoesAsync(int clienteId)
    {
        var lista = await _clientes.AnotacoesAsync(clienteId);
        Anotacoes.Clear();
        foreach (var n in lista)
            Anotacoes.Add(new LinhaAnotacao(n.Texto,
                $"{n.CriadoEm:dd/MM/yyyy HH:mm}" + (string.IsNullOrWhiteSpace(n.Operador) ? "" : " · " + n.Operador),
                n.VendaId is int v ? $"compra #{v}" : ""));
        FichaAnotacoesQtd = lista.Count;
        OnPropertyChanged(nameof(SemAnotacoes));
    }

    /// <summary>Monta o que só a ficha grande mostra. Chamado ao abrir o histórico do cliente.</summary>
    private async Task MontarFichaGrandeAsync(int clienteId, HistoricoCliente h)
    {
        var validas = h.Vendas.Where(v => !v.Cancelada).ToList();
        FichaTotalComprado = Dinheiro.Formatar(h.TotalCompradoCentavos);
        FichaTicket = validas.Count == 0 ? "—" : Dinheiro.Formatar(h.TotalCompradoCentavos / validas.Count);
        FichaUltimaCompra = h.UltimaCompra is { } u ? u.ToString("dd/MM/yyyy") : "—";

        var cliente = (await _clientes.BuscarAsync("", incluirInativos: true)).FirstOrDefault(c => c.Id == clienteId);
        FichaDesde = cliente is null || cliente.DataCadastro == default ? "" : "cliente desde " + cliente.DataCadastro.ToString("MM/yyyy");
        FichaContato = cliente is null ? "" : string.Join("\n", new[]
        {
            cliente.CompraNoAtacado ? "Atacado" + (FichaDesde.Length > 0 ? " · " + FichaDesde : "") : FichaDesde,
            cliente.Telefone, cliente.Email,
            string.Join(" · ", new[] { cliente.Cidade, cliente.Estado }.Where(x => !string.IsNullOrWhiteSpace(x)))
        }.Where(x => !string.IsNullOrWhiteSpace(x)));

        ComprasGrande.Clear();
        foreach (var v in h.Vendas.Take(50))
            ComprasGrande.Add(new LinhaCompraGrande(v.DataHora.ToString("dd/MM/yyyy"), "#" + v.Id, v.Itens.Sum(i => i.Quantidade),
                v.Cancelada ? "Cancelada" : SelecaoPagamento.Resumo(v), Dinheiro.Formatar(v.TotalCentavos),
                string.Join(" · ", v.Itens.Select(i => $"{i.Quantidade}× {i.NomeProduto}" + (i.Tamanho == Tamanhos.SemTamanho ? "" : " " + i.Tamanho))), v.Cancelada, v.Id));
        FichaMostrandoCompras = h.Vendas.Count > 50 ? $"Mostrando 50 de {h.Vendas.Count} compras." : "";
        OnPropertyChanged(nameof(SemComprasGrande));

        // Compras por mês (os últimos 4 meses com compra)
        ComprasPorMes.Clear();
        var meses = validas.GroupBy(v => new DateTime(v.DataHora.Year, v.DataHora.Month, 1)).OrderByDescending(g => g.Key).Take(4).OrderBy(g => g.Key).ToList();
        var maior = meses.Count == 0 ? 1 : Math.Max(1, meses.Max(g => g.Sum(v => v.TotalCentavos)));
        foreach (var g in meses)
        {
            var total = g.Sum(v => v.TotalCentavos);
            ComprasPorMes.Add(new BarraResumo(g.Key.ToString("MMM/yyyy", TextoBr.Cultura), Dinheiro.Formatar(total), Math.Clamp((double)total / maior, 0.04, 1)));
        }

        MaisLeva.Clear();
        foreach (var x in validas.SelectMany(v => v.Itens).GroupBy(i => i.NomeProduto).Select(g => (Nome: g.Key, Pecas: g.Sum(i => i.Quantidade)))
                     .OrderByDescending(x => x.Pecas).Take(3))
            MaisLeva.Add(new LinhaValor(x.Nome, x.Pecas + " pç"));

        ComoPaga.Clear();
        var formas = validas.SelectMany(v => v.Partes().Select(p => p.Forma)).GroupBy(f => f).Select(g => (Nome: SelecaoPagamento.Nome(g.Key), N: g.Count())).ToList();
        var soma = Math.Max(1, formas.Sum(f => f.N));
        foreach (var f in formas.OrderByDescending(f => f.N).Take(4))
            ComoPaga.Add(new LinhaValor(f.Nome, Math.Round(100.0 * f.N / soma) + "%"));

        await CarregarAnotacoesAsync(clienteId);
    }

    private void LimparFichaGrande()
    {
        FichaGrandeAberta = false;
        Anotacoes.Clear(); ComprasGrande.Clear(); ComprasPorMes.Clear(); MaisLeva.Clear(); ComoPaga.Clear();
        FichaContato = FichaDesde = ""; FichaTicket = FichaUltimaCompra = "—"; FichaTotalComprado = "R$ 0,00";
        FichaAnotacoesQtd = 0; NovaAnotacao = "";
        OnPropertyChanged(nameof(SemAnotacoes)); OnPropertyChanged(nameof(SemComprasGrande));
    }
}
