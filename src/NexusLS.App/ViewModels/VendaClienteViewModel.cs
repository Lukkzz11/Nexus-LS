using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Venda Cliente, passo 1: escolher o cliente. Depois o PDV abre em modo cliente (atacado, a prazo).</summary>
public partial class VendaClienteViewModel : ViewModelBase
{
    private const int MaximoNaLista = 30;

    private readonly ClienteService _clientes;
    private readonly Func<Cliente, Task> _escolher;
    private CancellationTokenSource? _cts;

    public VendaClienteViewModel(ClienteService clientes, Func<Cliente, Task> escolher)
    {
        _clientes = clientes;
        _escolher = escolher;
        _ = CarregarAsync();
    }

    public ObservableCollection<LinhaCliente> Clientes { get; } = new();

    [ObservableProperty] private string _busca = "";
    [ObservableProperty] private LinhaCliente? _selecionado;

    /// <summary>As últimas compras do cliente escolhido (até 6, as canceladas não entram), como na web.</summary>
    public ObservableCollection<CompraDoCliente> UltimasCompras { get; } = new();
    /// <summary>O crediário em aberto do cliente escolhido: venda, vencimento e quanto falta.</summary>
    public ObservableCollection<TituloDoCliente> CrediarioAberto { get; } = new();
    public string TituloUltimasCompras => Selecionado is null ? "" : "Últimas compras de " + Selecionado.Cliente.Nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
    public bool TemSelecionado => Selecionado is not null;
    public bool SemCompras => UltimasCompras.Count == 0;
    public bool SemCrediario => CrediarioAberto.Count == 0;
    private int _versaoDetalhe;

    partial void OnSelecionadoChanged(LinhaCliente? value)
    {
        OnPropertyChanged(nameof(TituloUltimasCompras));
        OnPropertyChanged(nameof(TemSelecionado));
        _ = CarregarDetalheAsync(value);
    }

    private async Task CarregarDetalheAsync(LinhaCliente? linha)
    {
        var versao = ++_versaoDetalhe;
        if (linha is null)
        {
            UltimasCompras.Clear(); CrediarioAberto.Clear();
            OnPropertyChanged(nameof(SemCompras)); OnPropertyChanged(nameof(SemCrediario));
            return;
        }
        try
        {
            var historico = await _clientes.HistoricoAsync(linha.Cliente.Id);
            var conta = await _clientes.ContaAsync(linha.Cliente.Id);
            if (versao != _versaoDetalhe) return;
            UltimasCompras.Clear();
            foreach (var v in historico.Vendas.Where(v => !v.Cancelada).Take(6))
                UltimasCompras.Add(new CompraDoCliente(v.Id, v.DataHora.ToString("dd/MM/yyyy"), v.Itens.Sum(i => i.Quantidade),
                    SelecaoPagamento.Resumo(v), Dinheiro.Formatar(v.TotalCentavos)));
            CrediarioAberto.Clear();
            foreach (var t in conta.Titulos.Where(t => !t.Quitado).OrderBy(t => t.Vencimento))
            {
                var vencido = t.VencidoEm(DateTime.Now);
                CrediarioAberto.Add(new TituloDoCliente(t.VendaId, t.Vencimento.ToString("dd/MM/yyyy") + (vencido ? " · vencido" : ""),
                    vencido, Dinheiro.Formatar(t.SaldoCentavos)));
            }
            OnPropertyChanged(nameof(SemCompras)); OnPropertyChanged(nameof(SemCrediario));
        }
        catch (Exception ex)
        {
            MostrarErro("Erro ao carregar as compras do cliente: " + ex.Message);
        }
    }
    [ObservableProperty] private string _resumo = "";

    /// <summary>
    /// Um cartão da Venda Cliente (layout da web): iniciais, contato, quanto deve, limite, última compra e a barrinha
    /// de quanto do limite já foi usado ("Pode comprar a prazo até ..." ou "Passou do limite em ...").
    /// </summary>
    public record LinhaCliente(Cliente Cliente, string Contato, string Divida, bool Deve, long DividaCentavos = 0, DateTime? UltimaCompra = null, bool Vencido = false)
    {
        /// <summary>Cor da barrinha do limite: "ok" (verde), "aviso" (passou de 80%) ou "perigo" (passou do limite).</summary>
        public string NivelLimite => PassouLimite ? "perigo" : UsoLimite > 0.8 ? "aviso" : "ok";
        /// <summary>Selo "Atacado" (âmbar): só quando o cliente compra no atacado e não está atrasado (o "Atrasado" tem prioridade, como na web).</summary>
        public bool MostrarAtacado => Cliente.CompraNoAtacado && !Vencido;
        public string Iniciais => IniciaisDe(Cliente.Nome);
        public string Local => string.Join(" · ", new[] { Cliente.Telefone, Cliente.Cidade }.Where(t => !string.IsNullOrWhiteSpace(t)));
        public string DeveTexto => DividaCentavos > 0 ? Dinheiro.Formatar(DividaCentavos) : "—";
        public bool TemLimite => Cliente.LimiteCreditoCentavos > 0;
        public string LimiteTexto => TemLimite
            ? "R$ " + Math.Round(Cliente.LimiteCreditoCentavos / 100m, MidpointRounding.AwayFromZero).ToString("N0", new System.Globalization.CultureInfo("pt-BR"))
            : "Sem limite";
        public string UltimaCompraTexto => UltimaCompra is { } d ? d.ToString("dd/MM/yyyy") : "—";
        public bool PassouLimite => TemLimite && DividaCentavos > Cliente.LimiteCreditoCentavos;
        /// <summary>Quanto do limite já foi usado, de 0 a 1.</summary>
        public double UsoLimite => TemLimite ? Math.Clamp((double)DividaCentavos / Cliente.LimiteCreditoCentavos, 0, 1) : 0;
        public System.Windows.GridLength ColunaUsada => new(UsoLimite, System.Windows.GridUnitType.Star);
        public System.Windows.GridLength ColunaLivre => new(1 - UsoLimite, System.Windows.GridUnitType.Star);
        public string TextoLimite => !TemLimite ? ""
            : PassouLimite ? $"Passou do limite em {Dinheiro.Formatar(DividaCentavos - Cliente.LimiteCreditoCentavos)}"
            : $"Pode comprar a prazo até {Dinheiro.Formatar(Cliente.LimiteCreditoCentavos - DividaCentavos)}";
    }

    /// <summary>"Maria Souza" vira "MS"; nome de uma palavra só vira as duas primeiras letras.</summary>
    public static string IniciaisDe(string nome)
    {
        var partes = (nome ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length == 0) return "?";
        if (partes.Length == 1) return partes[0][..Math.Min(2, partes[0].Length)].ToUpperInvariant();
        return (partes[0][..1] + partes[^1][..1]).ToUpperInvariant();
    }

    partial void OnBuscaChanged(string value) => _ = CarregarAsync();

    /// <summary>Busca por nome, documento ou telefone; mostra quanto cada um já deve.</summary>
    public async Task CarregarAsync()
    {
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        try
        {
            await Task.Delay(120, cts.Token);
            var achados = await _clientes.BuscarAsync(Busca);
            var linhas = new List<LinhaCliente>();
            var mostrados = achados.Take(MaximoNaLista).ToList();
            var ultimas = await _clientes.UltimasComprasAsync(mostrados.Select(c => c.Id).ToList());
            foreach (var c in mostrados)
            {
                var conta = await _clientes.ContaAsync(c.Id);
                var deve = conta.SaldoDevedorCentavos > 0;
                var contato = string.Join(" · ", new[] { c.Telefone, c.Documento }.Where(t => !string.IsNullOrWhiteSpace(t)));
                linhas.Add(new LinhaCliente(c, contato, deve ? $"Deve {Dinheiro.Formatar(conta.SaldoDevedorCentavos)}" : "Sem dívida", deve,
                    conta.SaldoDevedorCentavos, ultimas.TryGetValue(c.Id, out var ultima) ? ultima : null,
                    conta.Titulos.Any(t => t.VencidoEm(DateTime.Now))));
            }
            if (cts.IsCancellationRequested) return;

            Clientes.Clear();
            foreach (var l in linhas) Clientes.Add(l);
            Selecionado = Clientes.FirstOrDefault();
            Resumo = achados.Count > MaximoNaLista
                ? $"Mostrando {MaximoNaLista} de {achados.Count}. Digite mais para filtrar."
                : achados.Count == 0 ? "Nenhum cliente encontrado. Cadastre em Clientes." : $"{achados.Count} cliente(s)";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            MostrarErro("Erro ao buscar clientes: " + ex.Message);
        }
    }

    // ----- Cadastro rápido: só nome e telefone; já entra na venda -----
    [ObservableProperty] private bool _rapidoAberto;
    [ObservableProperty] private string _rapidoNome = "";
    [ObservableProperty] private string _rapidoTelefone = "";

    [RelayCommand]
    private void AbrirRapido()
    {
        RapidoNome = Busca.Any(char.IsLetter) ? Busca.Trim() : "";   // o que foi digitado na busca já vira o nome
        RapidoTelefone = "";
        RapidoAberto = true;
    }

    [RelayCommand] private void FecharRapido() => RapidoAberto = false;

    [RelayCommand]
    private Task CadastrarRapidoAsync() => ExecutarAsync(async () =>
    {
        var cliente = await _clientes.CadastrarAsync(new DadosCliente(RapidoNome, Telefone: string.IsNullOrWhiteSpace(RapidoTelefone) ? null : RapidoTelefone.Trim()));
        RapidoAberto = false;
        await _escolher(cliente);
    });

    [RelayCommand]
    private Task VenderAsync() => ExecutarAsync(async () =>
    {
        if (Selecionado is null)
        {
            MostrarErro("Escolha um cliente na lista.");
            return;
        }
        await _escolher(Selecionado.Cliente);
    });
}

/// <summary>Uma linha de "Últimas compras de ..." na Venda Cliente.</summary>
public record CompraDoCliente(int Venda, string Data, int Pecas, string Forma, string Total);

/// <summary>Uma linha do "Crediário em aberto" na Venda Cliente.</summary>
public record TituloDoCliente(int Venda, string Vence, bool Vencido, string Falta);
