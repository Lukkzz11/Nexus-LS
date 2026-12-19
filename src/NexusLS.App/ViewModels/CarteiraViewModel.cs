using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Um cartãozinho da Carteira (conta ou cartão de crédito) com o texto pronto.</summary>
public sealed record CartaoVisual(string Chave, string Nome, string Tipo, string Cor, string Final, string Titulo, string Valor, string Rodape, bool EhCredito, string Bandeira, bool TemChip, string Sigla);
public sealed record InfoPar(string Rotulo, string Valor);
public sealed record LinhaMovimento(string Quando, string Descricao, string Detalhe, string Valor, bool Entrada);
public sealed record BarraMes(string Rotulo, double AlturaEntrou, double AlturaSaiu, string Entrou, string Saiu);
public sealed record LinhaVendedor(string Nome, string Vendido, string Meta, double Fracao, string Percentual);
public sealed record LinhaFixa(int Id, string Nome, string Valor, string Dia, string Lancar);

/// <summary>Gestão › Carteira: o dinheiro da loja num painel só, em cima do financeiro que já existe.</summary>
public partial class CarteiraViewModel : ViewModelBase
{
    private readonly CarteiraService _servico;
    private readonly FuncionarioService _funcionarios;
    private ResumoCarteira? _resumo;

    public CarteiraViewModel(CarteiraService servico, FuncionarioService funcionarios)
    {
        _servico = servico;
        _funcionarios = funcionarios;
        Carregamento = RecarregarAsync();
    }

    public Task Carregamento { get; }
    public ObservableCollection<CartaoVisual> Cartoes { get; } = new();
    public ObservableCollection<string> Avisos { get; } = new();
    public ObservableCollection<LinhaMovimento> Movimentos { get; } = new();
    public ObservableCollection<LinhaMovimento> Extrato { get; } = new();
    public ObservableCollection<BarraMes> Barras { get; } = new();
    public ObservableCollection<LinhaVendedor> Vendedores { get; } = new();
    public ObservableCollection<LinhaFixa> Fixas { get; } = new();

    public ObservableCollection<LinhaMovimento> MovimentosDoSelecionado { get; } = new();
    public ObservableCollection<InfoPar> InfoDoSelecionado { get; } = new();
    [ObservableProperty] private CartaoVisual? _selecionado;
    [ObservableProperty] private bool _temDadosGuardados;
    public bool TemSelecionado => Selecionado is not null;
    public bool SelecionadoEhConta => Selecionado is { EhCredito: false } s && s.Chave.StartsWith('c');
    public bool SemMovimentosDoSelecionado => MovimentosDoSelecionado.Count == 0;
    /// <summary>Quem está na frente da pilha (a tela guarda a chave para manter depois de recarregar).</summary>
    public string? ChaveSelecionada { get; private set; }

    partial void OnSelecionadoChanged(CartaoVisual? value)
    {
        OnPropertyChanged(nameof(TemSelecionado)); OnPropertyChanged(nameof(SelecionadoEhConta));
        ChaveSelecionada = value?.Chave;
        _ = CarregarDetalheAsync(value);
    }

    private async Task CarregarDetalheAsync(CartaoVisual? c)
    {
        MovimentosDoSelecionado.Clear(); InfoDoSelecionado.Clear(); TemDadosGuardados = false;
        if (c is not null && int.TryParse(c.Chave[1..], out var id))
        {
            if (c.EhCredito && _resumo?.Cartoes.FirstOrDefault(x => x.Id == id) is { } k)
            {
                InfoDoSelecionado.Add(new("Fatura atual", V(k.FaturaCentavos)));
                InfoDoSelecionado.Add(new("Limite total", k.LimiteCentavos > 0 ? V(k.LimiteCentavos) : "Sem limite"));
                InfoDoSelecionado.Add(new("Vence em", $"{k.Vencimento:dd/MM} ({k.DiasParaVencer} dias)"));
                foreach (var m in await _servico.ComprasDoCartaoAsync(id)) MovimentosDoSelecionado.Add(Linha(m));
                TemDadosGuardados = await _servico.TemDadosGuardadosAsync(id);
            }
            else if (_resumo?.Contas.FirstOrDefault(x => x.Id == id) is { } conta)
            {
                InfoDoSelecionado.Add(new("Saldo", V(conta.SaldoCentavos)));
                InfoDoSelecionado.Add(new("Tipo", conta.EhCaixa ? "Dinheiro da loja" : "Conta de banco"));
                foreach (var m in await _servico.MovimentosDaContaAsync(id)) MovimentosDoSelecionado.Add(Linha(m));
            }
        }
        OnPropertyChanged(nameof(SemMovimentosDoSelecionado));
    }

    /// <summary>Traz o cartão para a frente (a pilha anima e o painel ao lado troca).</summary>
    public void Selecionar(string chave) => Selecionado = Cartoes.FirstOrDefault(c => c.Chave == chave);

    public Task<CarteiraService.DadosDoCartao?> RevelarDadosAsync(int cartaoId) => _servico.RevelarDadosAsync(cartaoId);

    [ObservableProperty] private bool _ocultarValores;
    [ObservableProperty] private int _aba;
    [ObservableProperty] private string _saldoTotal = "", _previsto7 = "", _previsto30 = "", _aReceber = "", _aPagar = "", _entrouNoMes = "", _saiuNoMes = "";
    [ObservableProperty] private string _lucroMes = "", _vendidoMes = "", _custoMes = "", _despesasMes = "", _metaLoja = "", _metaLojaFracaoTexto = "";
    [ObservableProperty] private double _metaLojaFracao;
    [ObservableProperty] private bool _lucroNegativo;
    public bool SemAvisos => Avisos.Count == 0;
    public bool SemFixas => Fixas.Count == 0;
    public IReadOnlyList<ContaNaCarteira> Contas => _resumo?.Contas ?? Array.Empty<ContaNaCarteira>();
    public IReadOnlyList<CartaoNaCarteira> CartoesDeCredito => _resumo?.Cartoes ?? Array.Empty<CartaoNaCarteira>();
    public ResumoCarteira? Resumo => _resumo;

    partial void OnOcultarValoresChanged(bool value) => _ = RecarregarAsync();

    private string V(long c) => OcultarValores ? "R$ ••••" : Dinheiro.Formatar(c);

    public async Task RecarregarAsync()
    {
        await _servico.LancarFixasDoMesAsync();
        var r = await _servico.ObterResumoAsync();
        _resumo = r;
        SaldoTotal = V(r.SaldoTotalCentavos); Previsto7 = V(r.Previsto7Centavos); Previsto30 = V(r.Previsto30Centavos);
        AReceber = V(r.AReceber30Centavos); APagar = V(r.APagar30Centavos); EntrouNoMes = V(r.EntrouNoMesCentavos); SaiuNoMes = V(r.SaiuNoMesCentavos);

        Cartoes.Clear();
        foreach (var c in r.Contas)
            Cartoes.Add(new CartaoVisual("c" + c.Id, c.Nome, c.EhCaixa ? "Caixa" : "Conta", c.Cor, c.Final is { Length: > 0 } f ? "•••• " + f : "", c.Nome, V(c.SaldoCentavos), c.EhCaixa ? "Dinheiro da loja" : "Conta de banco", false, "", !c.EhCaixa, Sigla(c.Nome)));
        foreach (var c in r.Cartoes)
            Cartoes.Add(new CartaoVisual("k" + c.Id, c.Nome, "Crédito", c.Cor, c.Final is { Length: > 0 } f ? "•••• •••• •••• " + f : "", c.Nome, V(c.FaturaCentavos),
                $"Fatura · vence {c.Vencimento:dd/MM} · limite livre {V(c.DisponivelCentavos)}", true, c.Bandeira ?? "", true, Sigla(c.Nome)));

        Selecionado = Cartoes.FirstOrDefault(c => c.Chave == ChaveSelecionada) ?? Cartoes.LastOrDefault();

        Avisos.Clear();
        foreach (var a in r.Avisos) Avisos.Add(a.Texto);
        OnPropertyChanged(nameof(SemAvisos)); OnPropertyChanged(nameof(Contas)); OnPropertyChanged(nameof(CartoesDeCredito)); OnPropertyChanged(nameof(Resumo));

        var maior = Math.Max(1, r.Grafico.Max(m => Math.Max(m.EntrouCentavos, m.SaiuCentavos)));
        Barras.Clear();
        foreach (var m in r.Grafico)
            Barras.Add(new BarraMes(m.Rotulo, 110.0 * m.EntrouCentavos / maior, 110.0 * m.SaiuCentavos / maior, V(m.EntrouCentavos), V(m.SaiuCentavos)));

        Movimentos.Clear();
        foreach (var m in await _servico.MovimentosRecentesAsync(8)) Movimentos.Add(Linha(m));
        Extrato.Clear();
        foreach (var m in await _servico.MovimentosRecentesAsync(80)) Extrato.Add(Linha(m));

        var l = await _servico.LucroEMetasAsync();
        VendidoMes = V(l.VendidoCentavos); CustoMes = V(l.CustoCentavos); DespesasMes = V(l.DespesasCentavos); LucroMes = V(l.LucroCentavos); LucroNegativo = l.LucroCentavos < 0;
        MetaLoja = l.MetaLojaCentavos > 0 ? V(l.MetaLojaCentavos) : "Sem meta";
        MetaLojaFracao = l.MetaLojaCentavos > 0 ? Math.Min(1.0, (double)l.VendidoCentavos / l.MetaLojaCentavos) : 0;
        MetaLojaFracaoTexto = l.MetaLojaCentavos > 0 ? $"{(double)l.VendidoCentavos / l.MetaLojaCentavos:P0} da meta" : "Defina uma meta para acompanhar";
        Vendedores.Clear();
        foreach (var v in l.Vendedores)
            Vendedores.Add(new LinhaVendedor(v.Nome, V(v.VendidoCentavos), v.MetaCentavos > 0 ? V(v.MetaCentavos) : "Sem meta", v.Fracao, v.MetaCentavos > 0 ? $"{(double)v.VendidoCentavos / v.MetaCentavos:P0}" : "—"));

        Fixas.Clear();
        foreach (var f in await _servico.ListarFixasAsync())
            Fixas.Add(new LinhaFixa(f.Id, f.Nome, V(f.ValorCentavos), $"dia {f.Dia}", f.LancarSozinho ? "Lança sozinho" : "Manual"));
        OnPropertyChanged(nameof(SemFixas));
    }

    private static string Sigla(string nome) => string.Concat(nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpperInvariant(p[0])));

    private LinhaMovimento Linha(MovimentoDaCarteira m) =>
        new(m.Data.ToString("dd/MM"), m.Descricao, m.Detalhe, (m.Entrada ? "+ " : "− ") + V(m.ValorCentavos), m.Entrada);

    public Task<List<Funcionario>> FuncionariosAtivosAsync() => _funcionarios.ListarAsync();

    // ----- operações (as janelas de formulário chamam estes métodos) -----
    public Task EntradaAsync(string desc, long valor, int? conta) => Fazer(() => _servico.EntradaAsync(desc, valor, conta), "Entrada registrada.");
    public Task SaidaAsync(string desc, long valor, int? conta) => Fazer(() => _servico.SaidaAsync(desc, valor, null, conta), "Saída registrada.");
    public Task RetiradaAsync(long valor, int? conta) => Fazer(() => _servico.RetiradaDoDonoAsync(valor, conta), "Retirada registrada.");
    public Task SalarioAsync(string nome, long valor, int? conta) => Fazer(() => _servico.PagarSalarioAsync(nome, valor, conta), "Salário pago.");
    public Task TransferirAsync(int origem, int destino, long valor) => Fazer(() => _servico.TransferirAsync(origem, destino, valor), "Transferência feita.");
    public Task NovaContaAsync(string nome, long saldo, string cor, string? final) => Fazer(async () => { await _servico.NovaContaAsync(nome, saldo, cor, final); }, "Conta adicionada.");
    public Task NovoCartaoAsync(string nome, string? bandeira, string? final, string cor, long limite, int fecha, int vence, CarteiraService.DadosDoCartao? dados = null) => Fazer(async () => { await _servico.NovoCartaoAsync(nome, bandeira, final, cor, limite, fecha, vence, dados); }, dados is null ? "Cartão adicionado." : "Cartão adicionado. O número ficou guardado criptografado.");
    public Task CompraNoCartaoAsync(int cartao, string desc, long valor) => Fazer(() => _servico.AdicionarCompraNoCartaoAsync(cartao, desc, valor), "Compra lançada na fatura.");
    public Task PagarFaturaAsync(int cartao, int? conta) => Fazer(() => _servico.PagarFaturaAsync(cartao, conta), "Fatura paga.");
    public Task SalvarMetaAsync(string escopo, long valor) => Fazer(() => _servico.SalvarMetaAsync(escopo, valor), "Meta salva.");
    public Task SalvarFixaAsync(int? id, string nome, long valor, int dia, bool lancar) => Fazer(async () => { await _servico.SalvarFixaAsync(id, nome, valor, dia, null, lancar); await _servico.LancarFixasDoMesAsync(); }, "Despesa fixa salva.");
    public Task RemoverFixaAsync(int id) => Fazer(() => _servico.RemoverFixaAsync(id), "Despesa fixa removida.");

    private Task Fazer(Func<Task> acao, string sucesso) => ExecutarAsync(async () =>
    {
        await acao();
        await RecarregarAsync();
        MostrarSucesso(sucesso);
    });

    [RelayCommand] private void AlternarOcultar() => OcultarValores = !OcultarValores;
}
