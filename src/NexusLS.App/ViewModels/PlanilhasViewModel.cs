using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>A tela Planilhas: gera as planilhas da loja e recebe de volta a de contagem. Cada quadro segue a sua permissão.</summary>
public partial class PlanilhasViewModel : ViewModelBase
{
    private readonly PlanilhasService _planilhas;
    private readonly Func<DateTime> _hoje;

    [ObservableProperty] private DateTime _de;
    [ObservableProperty] private DateTime _ate;

    public bool PodeEstoque { get; }
    public bool PodeVendas { get; }
    public bool PodeFinanceiro { get; }
    public bool PodeClientes { get; }

    public Func<string, string?> EscolherArquivoParaSalvar { get; set; } = _ => null;
    public Func<string?> EscolherArquivoParaAbrir { get; set; } = () => null;
    public Func<string, bool> Confirmar { get; set; } = _ => false;
    public Action<string> Informar { get; set; } = _ => { };

    /// <summary>Cópia de segurança antes de gravar a contagem.</summary>
    public Func<Task> CopiaAntes { get; set; } = () => NexusLS.Core.Backup.CopiaAntesDeImportar.ExecutarAsync();

    public PlanilhasViewModel(PlanilhasService planilhas, bool podeEstoque, bool podeVendas, bool podeFinanceiro, bool podeClientes,
        Func<DateTime>? hoje = null)
    {
        _planilhas = planilhas;
        _hoje = hoje ?? (() => DateTime.Today);
        PodeEstoque = podeEstoque;
        PodeVendas = podeVendas;
        PodeFinanceiro = podeFinanceiro;
        PodeClientes = podeClientes;
        Ate = _hoje().Date;
        De = new DateTime(Ate.Year, Ate.Month, 1).AddMonths(-11);
    }

    private async Task SalvarAsync(bool pode, string nome, Func<Task<string>> gerar, string depois = "")
    {
        if (!pode) { MostrarErro("Você não tem permissão para esta planilha."); return; }
        var conteudo = await gerar();
        var caminho = EscolherArquivoParaSalvar($"{nome}-{_hoje():yyyy-MM-dd}.csv");
        if (caminho is null) return;
        ExportadorCsv.Salvar(caminho, conteudo);
        MostrarSucesso($"Planilha salva: {caminho}.{depois}");
    }

    [RelayCommand]
    private Task GerarContagemAsync() => ExecutarAsync(() => SalvarAsync(PodeEstoque, "contagem-estoque", _planilhas.ContagemAsync,
        $" Preencha a coluna \"{PlanilhaDeContagem.ColunaContado}\" (e custo ou preço, se quiser), salve como CSV e use \"Importar contagem\"."));

    [RelayCommand]
    private Task GerarVendasAsync() => ExecutarAsync(() => SalvarAsync(PodeVendas, "vendas-e-lucro", () => _planilhas.VendasELucroAsync(De, Ate)));

    [RelayCommand]
    private Task GerarFluxoAsync() => ExecutarAsync(() => SalvarAsync(PodeFinanceiro, "contas-e-fluxo", () => _planilhas.FluxoDeCaixaAsync(_hoje())));

    [RelayCommand]
    private Task GerarClientesAsync() => ExecutarAsync(() => SalvarAsync(PodeClientes, "clientes-e-fiado", () => _planilhas.ClientesEFiadoAsync(_hoje())));

    [RelayCommand]
    private Task ImportarContagemAsync() => ExecutarAsync(async () =>
    {
        if (!PodeEstoque) { MostrarErro("Você não tem permissão para mexer no estoque."); return; }
        var caminho = EscolherArquivoParaAbrir();
        if (caminho is null) return;

        var analise = PlanilhaDeContagem.Analisar(ImportadorProdutos.Decodificar(await File.ReadAllBytesAsync(caminho)));
        if (analise is null) { MostrarErro("Este arquivo não é uma planilha de contagem gerada aqui."); return; }

        var plano = await _planilhas.PlanejarContagemAsync(analise);
        if (plano.Vazio)
        {
            MostrarSucesso("Nada para mudar: o estoque já está igual ao da planilha." +
                           (plano.Problemas.Count > 0 ? $" {plano.Problemas.Count} linha(s) com problema." : ""));
            if (plano.Problemas.Count > 0) Informar("Não entraram:" + Detalhes(plano.Problemas));
            return;
        }

        var saldo = plano.Quantidades.Sum(q => q.Para - q.De);
        var resumo = $"Quantidades corrigidas: {plano.Quantidades.Count} (saldo de {saldo:+0;-0;0} peça(s))" +
                     $"{Environment.NewLine}Preços de custo: {plano.Custos.Count}" +
                     $"{Environment.NewLine}Preços de varejo: {plano.Precos.Count}" +
                     string.Concat(plano.Precos.Take(5).Select(p =>
                         $"{Environment.NewLine}   {p.Nome}: {Dinheiro.FormatarSimples(p.De)} para {Dinheiro.FormatarSimples(p.Para)}")) +
                     (plano.Problemas.Count > 0 ? $"{Environment.NewLine}{Environment.NewLine}NÃO serão gravadas:{Detalhes(plano.Problemas)}" : "") +
                     $"{Environment.NewLine}{Environment.NewLine}Gravar agora?";
        if (!Confirmar(resumo)) { MostrarSucesso("Importação cancelada. Nada foi alterado."); return; }

        await CopiaAntes();
        var falhas = await _planilhas.AplicarContagemAsync(plano);
        var fora = plano.Problemas.Concat(falhas).ToList();
        var final = $"Contagem gravada: {plano.Quantidades.Count} quantidade(s), {plano.Custos.Count} custo(s), {plano.Precos.Count} preço(s)";
        MostrarSucesso(final + (fora.Count > 0 ? $"; {fora.Count} problema(s)." : "."));
        if (fora.Count > 0) Informar($"{final}.{Environment.NewLine}Não entraram:{Detalhes(fora)}");
    });

    private static string Detalhes(IReadOnlyList<ProblemaImportacao> problemas)
    {
        var mostrar = problemas.Take(12).Select(p => Environment.NewLine + "• " + (p.Linha > 0 ? p.ToString() : p.Motivo));
        var resto = problemas.Count > 12 ? $"{Environment.NewLine}• ... e mais {problemas.Count - 12}." : "";
        return string.Concat(mostrar) + resto;
    }
}
