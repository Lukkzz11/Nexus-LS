using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.App.Seguranca;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Um motivo de troca para o operador marcar.</summary>
public partial class MotivoTrocaViewModel : ObservableObject
{
    public MotivoTrocaViewModel(string texto) => Texto = texto;
    public string Texto { get; }
    public bool EhDefeito => Texto == "Defeito";
    [ObservableProperty] private bool _marcado;
}

/// <summary>
/// Troca pelo PDV: o leitor lê o código de barras do cupom, a janela mostra o que foi comprado, o operador marca o que
/// voltou e por quê. O valor vira um vale-troca que já fica aplicado na próxima venda (ou só é impresso).
/// </summary>
public partial class PdvViewModel
{
    public ObservableCollection<LinhaTrocaViewModel> LinhasTroca { get; } = new();

    public IReadOnlyList<MotivoTrocaViewModel> MotivosTroca { get; } =
        new[] { "Tamanho", "Defeito", "Não gostou / outra cor", "Outro" }.Select(m => new MotivoTrocaViewModel(m)).ToList();

    [ObservableProperty] private string _trocaResumo = "";
    [ObservableProperty] private string _trocaDetalhe = "";
    [ObservableProperty] private string _trocaTotalTexto = "";

    public bool TrocaComDefeito => MotivosTroca.Any(m => m.EhDefeito && m.Marcado);
    public string TrocaDetalheRotulo => TrocaComDefeito
        ? "Qual é o defeito? (obrigatório; a peça NÃO volta para o estoque)"
        : "Observação (opcional)";

    private void MotivoMudou(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(TrocaComDefeito));
        OnPropertyChanged(nameof(TrocaDetalheRotulo));
    }

    /// <summary>Marcado: o cliente leva outro produto agora (o vale abate na venda). Desmarcado: só imprime o vale.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TrocaSoVale))]
    private bool _trocaLevaOutro = true;

    /// <summary>O cliente sai com o mesmo modelo: só o comprovante, sem vale nem abatimento.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TrocaSoVale))]
    private bool _trocaMesmoModelo;

    public bool TrocaSoVale
    {
        get => !TrocaLevaOutro && !TrocaMesmoModelo;
        // Os botões do grupo desmarcam uns aos outros: só a marcação importa.
        set { if (value) { TrocaLevaOutro = false; TrocaMesmoModelo = false; } }
    }

    partial void OnTrocaLevaOutroChanged(bool value) { if (value) TrocaMesmoModelo = false; }

    partial void OnTrocaMesmoModeloChanged(bool value)
    {
        if (value) TrocaLevaOutro = false;
        AtualizarTotalDaTroca();
    }

    /// <summary>Sai o papel que registra a troca (desmarque para economizar bobina).</summary>
    [ObservableProperty] private bool _trocaImprimeComprovante = true;

    private int _vendaDaTroca;

    /// <summary>O vale da troca feita agora, esperando a venda do produto novo.</summary>
    private SaldoVale? _valeDaTroca;
    private int _vendaDoVale;

    public bool TemValeDaTroca => _valeDaTroca is not null;
    public string ValeDaTrocaTexto => _valeDaTroca is null
        ? ""
        : $"Venda #{_vendaDoVale}: vale {_valeDaTroca.Codigo} de {Dinheiro.Formatar(_valeDaTroca.SaldoCentavos)}. " +
          "Passe o produto novo; o vale abate no pagamento.";

    private void DefinirValeDaTroca(SaldoVale? vale)
    {
        _valeDaTroca = vale;
        OnPropertyChanged(nameof(TemValeDaTroca));
        OnPropertyChanged(nameof(ValeDaTrocaTexto));
    }

    private async Task AbrirTrocaAsync(int vendaId)
    {
        Busca = "";
        Resultados.Clear();
        if (!Sessao.Pode(Permissao.Caixa))
        {
            MostrarErro("Seu perfil não pode fazer trocas.");
            return;
        }

        var venda = await Trocas!.VendaParaTrocaAsync(vendaId);
        if (venda.Itens.All(i => i.Disponiveis <= 0))
        {
            MostrarErro($"Todas as peças da venda #{vendaId} já voltaram em trocas anteriores.");
            return;
        }

        foreach (var l in LinhasTroca) l.PropertyChanged -= LinhaDaTrocaMudou;
        LinhasTroca.Clear();
        foreach (var item in venda.Itens)
        {
            var linha = new LinhaTrocaViewModel(item);
            linha.PropertyChanged += LinhaDaTrocaMudou;
            LinhasTroca.Add(linha);
        }
        // Uma peça só para trocar: já vem marcada.
        var disponiveis = LinhasTroca.Where(l => l.PodeVoltar).ToList();
        if (disponiveis.Count == 1 && disponiveis[0].Item.Disponiveis == 1) disponiveis[0].QuantidadeTexto = "1";

        _vendaDaTroca = venda.VendaId;
        TrocaResumo = $"Venda #{venda.VendaId} · {venda.DataHora:dd/MM/yyyy HH:mm} · {Dinheiro.Formatar(venda.TotalCentavos)} · " +
                      $"{SelecaoPagamento.Nome(venda.Forma)}" + (venda.Cliente is null ? "" : $" · {venda.Cliente}");
        foreach (var m in MotivosTroca) { m.PropertyChanged -= MotivoMudou; m.Marcado = false; m.PropertyChanged += MotivoMudou; }
        MotivoMudou(null, new System.ComponentModel.PropertyChangedEventArgs(null));
        TrocaDetalhe = "";
        TrocaLevaOutro = true;
        TrocaMesmoModelo = false;
        TrocaImprimeComprovante = true;
        AtualizarTotalDaTroca();
        Mensagem = "";
        IrPara(EtapaPdv.Troca);
    }

    private void LinhaDaTrocaMudou(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LinhaTrocaViewModel.QuantidadeTexto)) AtualizarTotalDaTroca();
    }

    private void AtualizarTotalDaTroca()
    {
        var pecas = LinhasTroca.Sum(l => l.QuantidadeInvalida ? 0 : l.Quantidade);
        TrocaTotalTexto = pecas == 0
            ? "Marque quantas peças voltaram"
            : TrocaMesmoModelo ? $"{pecas} peça(s) pelo mesmo modelo · sem crédito"
            : $"{pecas} peça(s) voltando · {Dinheiro.Formatar(LinhasTroca.Sum(l => l.ValorCentavos))}";
    }

    /// <summary>Cada toque soma uma peça; passando do máximo, volta a zero.</summary>
    [RelayCommand]
    private void DevolverUma(LinhaTrocaViewModel? linha)
    {
        if (linha is null || !linha.PodeVoltar) return;
        var proxima = linha.Quantidade + 1;
        linha.QuantidadeTexto = proxima > linha.Item.Disponiveis ? "" : proxima.ToString();
    }

    [RelayCommand]
    private Task ConfirmarDaTrocaAsync() => ExecutarOcupadoAsync(ConfirmarTrocaAsync);

    [RelayCommand]
    private void CancelarDaTroca()
    {
        if (!_ocupado) VoltarParaBusca();
    }

    private async Task ConfirmarTrocaAsync()
    {
        if (Etapa != EtapaPdv.Troca || Trocas is null) return;

        var invalida = LinhasTroca.FirstOrDefault(l => l.QuantidadeInvalida);
        if (invalida is not null)
        {
            MostrarErro($"\"{invalida.Produto}\": dá para devolver de 0 a {invalida.Item.Disponiveis}.");
            return;
        }
        var itens = LinhasTroca.Where(l => l.Quantidade > 0).Select(l => new ItemADevolver(l.Item.ItemVendaId, l.Quantidade)).ToList();
        if (itens.Count == 0) { MostrarErro("Marque quantas peças voltaram."); return; }
        var motivo = MotivosTroca.FirstOrDefault(m => m.Marcado)?.Texto;
        if (motivo is null) { MostrarErro("Escolha como foi a troca (tamanho, defeito...)."); return; }
        if (TrocaComDefeito)
        {
            var defeito = TrocaDetalhe.Trim();
            if (defeito.Length < 3) { MostrarErro("Escreva qual é o defeito."); return; }
            itens = itens.Select(i => i with { Defeito = defeito }).ToList();
        }
        if (TrocaDetalhe.Trim().Length > 0) motivo += ": " + TrocaDetalhe.Trim();

        var leva = TrocaLevaOutro;
        var mesmo = TrocaMesmoModelo;
        if (mesmo)
            itens = itens.Select(i => i with { TamanhoNovo = LinhasTroca.First(l => l.Item.ItemVendaId == i.ItemVendaId).TamanhoNovo }).ToList();
        var comprovante = TrocaImprimeComprovante;
        var r = await Trocas.DevolverAsync(_vendaDaTroca, itens, motivo, mesmo);
        VoltarParaBusca();

        if (mesmo)
        {
            MostrarSucesso("Troca registrada: o cliente levou o mesmo modelo, sem crédito.");
        }
        else if (r.Vale is null)
        {
            MostrarSucesso("Troca registrada: as peças voltaram ao estoque (valor zero, sem vale).");
        }
        else if (leva)
        {
            // Um vale de troca anterior que não foi usado sai impresso, para não se perder.
            if (_valeDaTroca is { } anterior) await ImprimirValeAsync(anterior.Codigo);
            _vendaDoVale = _vendaDaTroca;
            DefinirValeDaTroca(await Trocas.ConsultarValeAsync(r.Vale.Codigo));
            MostrarSucesso("Troca registrada. Agora passe o produto que o cliente vai levar.");
        }
        else
        {
            MostrarSucesso($"Troca registrada. Vale {r.Vale.Codigo} de {Dinheiro.Formatar(r.Vale.ValorCentavos)}.");
            await ImprimirValeAsync(r.Vale.Codigo);
        }

        if (comprovante) await ImprimirComprovanteAsync(r.Devolucao.Id);
        await ImprimirDefeitosAsync(r.Defeitos);
    }

    private async Task ImprimirComprovanteAsync(int devolucaoId)
    {
        try { await _cupons.ImprimirComprovanteTrocaAsync(devolucaoId); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            MostrarErro($"A troca está gravada, mas o comprovante não saiu: {ex.Message} Reimprima na tela Trocas.");
        }
    }

    /// <summary>A etiqueta que vai presa na peça com defeito.</summary>
    private async Task ImprimirDefeitosAsync(IReadOnlyList<PecaDefeito>? defeitos)
    {
        foreach (var peca in defeitos ?? Array.Empty<PecaDefeito>())
        {
            try { await _cupons.ImprimirDefeitoAsync(peca.Id); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                MostrarErro($"A peça {TrocaService.CodigoDeDefeito(peca.Id)} está na lista de defeitos, mas a etiqueta não saiu: {ex.Message} Reimprima na tela Trocas.");
            }
        }
    }

    /// <summary>O leitor leu a etiqueta de uma peça com defeito: mostra o que ela tem.</summary>
    private async Task MostrarDefeitoAsync(int pecaId)
    {
        Busca = "";
        Resultados.Clear();
        var peca = await Trocas!.ObterDefeitoAsync(pecaId);
        if (peca is null) { MostrarErro("Peça com defeito não encontrada."); return; }
        MostrarErro($"{TrocaService.CodigoDeDefeito(peca.Id)}: {peca.NomeProduto} {(peca.Tamanho == Tamanhos.SemTamanho ? "" : peca.Tamanho)} " +
                    $"com defeito: {peca.Defeito}. Situação: {TrocaService.Nome(peca.Situacao)}. Não vender.");
    }

    /// <summary>Tira o vale da próxima venda e imprime, para o cliente usar depois.</summary>
    [RelayCommand]
    private Task GuardarValeDaTrocaAsync() => ExecutarOcupadoAsync(async () =>
    {
        if (_valeDaTroca is not { } vale || Etapa != EtapaPdv.Busca) return;
        DefinirValeDaTroca(null);
        MostrarSucesso($"Vale {vale.Codigo} separado para o cliente.");
        await ImprimirValeAsync(vale.Codigo);
        FocoSolicitado?.Invoke(AlvoFoco.Busca);
    });

    private void AplicarValeDaTroca()
    {
        if (_valeDaTroca is { SaldoCentavos: > 0 } vale && _pagamento is not null)
            _pagamento.AplicarVale(vale.Codigo, vale.SaldoCentavos);
    }

    /// <summary>Depois da venda que usou o vale: se sobrou saldo, imprime o vale para o cliente.</summary>
    private async Task EncerrarValeDaTrocaAsync()
    {
        var codigo = _valeDaTroca!.Codigo;
        DefinirValeDaTroca(null);
        if (Trocas is null) return;
        var agora = await Trocas.ConsultarValeAsync(codigo);
        if (agora is { SaldoCentavos: > 0 })
        {
            SucessoDetalhe += $"  ·  Sobraram {Dinheiro.Formatar(agora.SaldoCentavos)} no vale {codigo}";
            await ImprimirValeAsync(codigo);
        }
    }

    private async Task ImprimirValeAsync(string codigo)
    {
        try
        {
            await _cupons.ImprimirValeTrocaAsync(codigo);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            MostrarErro($"O vale {codigo} está gravado, mas não foi impresso: {ex.Message} Reimprima na tela Trocas.");
        }
    }
}
