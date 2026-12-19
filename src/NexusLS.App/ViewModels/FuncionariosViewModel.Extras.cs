using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Uma linha da lista de vales, bônus e pagamentos do funcionário.</summary>
public sealed record LinhaLancFunc(int Id, string Quando, string Tipo, string Motivo, string ValorTexto, bool Credito);

/// <summary>Uma linha da lista de arquivos do funcionário.</summary>
public sealed record LinhaArqFunc(int Id, string Nome, string Extensao, string Detalhe, string Tipo);

/// <summary>Abas Pagamento e Arquivos da janela do funcionário.</summary>
public partial class FuncionariosViewModel
{
    private FuncionarioExtrasService? _extras;

    public static IReadOnlyList<string> Frequencias => FuncionarioExtrasService.Frequencias;
    public static IReadOnlyList<string> TiposDeRemuneracao => FuncionarioExtrasService.TiposDeRemuneracao;
    public static IReadOnlyList<string> FormasDeRecebimento => FuncionarioExtrasService.FormasDeRecebimento;
    public static IReadOnlyList<string> TiposDeArquivo => FuncionarioExtrasService.TiposDeArquivo;
    public static IReadOnlyList<string> TiposDeLancamento { get; } = new[] { "Vale / adiantamento", "Bônus", "Falta / desconto" };

    /// <summary>Liga os serviços das abas Pagamento e Arquivos (a tela de Gestão informa; sem isso as abas ficam desligadas).</summary>
    public void UsarExtras(FuncionarioExtrasService extras) { _extras = extras; OnPropertyChanged(nameof(TemExtras)); }

    public bool TemExtras => _extras is not null;

    partial void OnEditandoIdChanged(int? value) { OnPropertyChanged(nameof(AbasLiberadas)); OnPropertyChanged(nameof(AbasBloqueadas)); }

    /// <summary>As abas Pagamento e Arquivos só funcionam para quem já está salvo.</summary>
    public bool AbasLiberadas => Editando && TemExtras;
    public bool AbasBloqueadas => !AbasLiberadas;

    // ----- Pagamento -----
    [ObservableProperty] private string _frequencia = "Mensal";
    [ObservableProperty] private string _tipoRemuneracao = "Fixo + comissão";
    [ObservableProperty] private string _diaPagamento = "";
    [ObservableProperty] private string _valeTransporteTexto = "";
    [ObservableProperty] private string _valeAlimentacaoTexto = "";
    [ObservableProperty] private string _metaMensalTexto = "";
    [ObservableProperty] private string _bonusMetaTexto = "";
    [ObservableProperty] private string _formaRecebimento = "Pix";
    [ObservableProperty] private string _chavePix = "";

    // Resumo do período atual
    [ObservableProperty] private string _periodoTexto = "";
    [ObservableProperty] private string _resumoSalario = "R$ 0,00";
    [ObservableProperty] private string _resumoVendido = "R$ 0,00";
    [ObservableProperty] private string _resumoComissao = "R$ 0,00";
    [ObservableProperty] private string _resumoBeneficios = "R$ 0,00";
    [ObservableProperty] private string _resumoBonus = "R$ 0,00";
    [ObservableProperty] private string _resumoDescontos = "R$ 0,00";
    [ObservableProperty] private string _resumoAPagar = "R$ 0,00";
    private long _aPagarCentavos;

    public ObservableCollection<LinhaLancFunc> LancamentosDoPeriodo { get; } = new();
    public ObservableCollection<LinhaLancFunc> PagamentosFeitos { get; } = new();
    public bool SemLancamentos => LancamentosDoPeriodo.Count == 0;
    public bool SemPagamentos => PagamentosFeitos.Count == 0;

    // Formulário "Lançar vale, bônus ou falta"
    [ObservableProperty] private string _tipoLancamentoNovo = TiposDeLancamento[0];
    [ObservableProperty] private string _valorLancamentoTexto = "";
    [ObservableProperty] private string _motivoLancamentoNovo = "";

    // ----- Arquivos -----
    public ObservableCollection<LinhaArqFunc> Arquivos { get; } = new();
    public bool SemArquivos => Arquivos.Count == 0;
    [ObservableProperty] private string _tipoArquivoNovo = TiposDeArquivo[0];

    /// <summary>A tela abre a caixa "Escolher arquivos" (nulo ou vazio = cancelou).</summary>
    public Func<string[]?> EscolherArquivosParaAnexar { get; set; } = () => null;

    /// <summary>A tela abre o arquivo no programa padrão do Windows (recebe o caminho de uma cópia temporária).</summary>
    public Action<string> AbrirArquivoExterno { get; set; } = _ => { };

    partial void OnFrequenciaChanged(string value) { if (AbasLiberadas && !_carregandoExtras) _ = AtualizarResumoAsync(); }
    partial void OnTipoRemuneracaoChanged(string value) { if (AbasLiberadas && !_carregandoExtras) _ = AtualizarResumoAsync(); }
    partial void OnValeTransporteTextoChanged(string value) { if (AbasLiberadas && !_carregandoExtras) _ = AtualizarResumoAsync(); }
    partial void OnValeAlimentacaoTextoChanged(string value) { if (AbasLiberadas && !_carregandoExtras) _ = AtualizarResumoAsync(); }

    private bool _carregandoExtras;

    /// <summary>Chamado quando o funcionário aberto muda: limpa e recarrega as abas.</summary>
    private async Task CarregarExtrasAsync()
    {
        OnPropertyChanged(nameof(AbasLiberadas));
        OnPropertyChanged(nameof(AbasBloqueadas));
        LancamentosDoPeriodo.Clear(); PagamentosFeitos.Clear(); Arquivos.Clear();
        OnPropertyChanged(nameof(SemLancamentos)); OnPropertyChanged(nameof(SemPagamentos)); OnPropertyChanged(nameof(SemArquivos));
        if (!AbasLiberadas || _extras is null || EditandoId is not int id) { ZerarResumo(); return; }
        try
        {
            _carregandoExtras = true;
            var p = await _extras.ObterPagamentoAsync(id);
            Frequencia = p.Frequencia; TipoRemuneracao = p.Tipo; DiaPagamento = p.DiaPagamento ?? "";
            ValeTransporteTexto = p.ValeTransporteCentavos > 0 ? Dinheiro.FormatarParaEdicao(p.ValeTransporteCentavos) : "";
            ValeAlimentacaoTexto = p.ValeAlimentacaoCentavos > 0 ? Dinheiro.FormatarParaEdicao(p.ValeAlimentacaoCentavos) : "";
            MetaMensalTexto = p.MetaMensalCentavos > 0 ? Dinheiro.FormatarParaEdicao(p.MetaMensalCentavos) : "";
            BonusMetaTexto = p.BonusMetaCentavos > 0 ? Dinheiro.FormatarParaEdicao(p.BonusMetaCentavos) : "";
            FormaRecebimento = p.FormaRecebimento; ChavePix = p.ChavePix ?? "";
        }
        finally { _carregandoExtras = false; }
        await RecarregarListasAsync(id);
        await AtualizarResumoAsync();
    }

    private void ZerarResumo()
    {
        PeriodoTexto = "";
        ResumoSalario = ResumoVendido = ResumoComissao = ResumoBeneficios = ResumoBonus = ResumoDescontos = ResumoAPagar = Dinheiro.Formatar(0);
        _aPagarCentavos = 0;
    }

    private async Task RecarregarListasAsync(int id)
    {
        if (_extras is null) return;
        var (de, ate, _) = PeriodoAtual();
        var todos = await _extras.ListarLancamentosAsync(id);
        LancamentosDoPeriodo.Clear(); PagamentosFeitos.Clear();
        foreach (var l in todos)
        {
            var linha = new LinhaLancFunc(l.Id, l.Data.ToString("dd/MM"), TextoDoTipo(l.Tipo), l.Motivo ?? l.Periodo ?? "—",
                (l.EhCredito || l.Tipo == TipoLancamentoFuncionario.Pagamento ? "" : "− ") + (l.Tipo == TipoLancamentoFuncionario.Bonus ? "+ " : "") + Dinheiro.Formatar(l.ValorCentavos), l.EhCredito);
            if (l.Tipo == TipoLancamentoFuncionario.Pagamento) PagamentosFeitos.Add(linha);
            else if (l.Data.Date >= de && l.Data.Date <= ate) LancamentosDoPeriodo.Add(linha);
        }
        var arquivos = await _extras.ListarArquivosAsync(id);
        Arquivos.Clear();
        foreach (var a in arquivos) Arquivos.Add(new LinhaArqFunc(a.Id, a.Nome, a.Extensao, $"{a.Tipo} · {a.Data:dd/MM/yyyy} · {a.TamanhoTexto}", a.Tipo));
        OnPropertyChanged(nameof(SemLancamentos)); OnPropertyChanged(nameof(SemPagamentos)); OnPropertyChanged(nameof(SemArquivos));
    }

    private static string TextoDoTipo(TipoLancamentoFuncionario t) => t switch
    {
        TipoLancamentoFuncionario.Vale => "Vale",
        TipoLancamentoFuncionario.Bonus => "Bônus",
        TipoLancamentoFuncionario.Desconto => "Desconto",
        _ => "Pagamento"
    };

    /// <summary>Período do resumo conforme a frequência: o mês, a quinzena ou a semana de hoje.</summary>
    private (DateTime De, DateTime Ate, string Texto) PeriodoAtual()
    {
        var hoje = DateTime.Today;
        switch (Frequencia)
        {
            case "Quinzenal":
                return hoje.Day <= 15
                    ? (new DateTime(hoje.Year, hoje.Month, 1), new DateTime(hoje.Year, hoje.Month, 15), $"1ª quinzena (1 a 15/{hoje:MM})")
                    : (new DateTime(hoje.Year, hoje.Month, 16), new DateTime(hoje.Year, hoje.Month, DateTime.DaysInMonth(hoje.Year, hoje.Month)), $"2ª quinzena (16 a {DateTime.DaysInMonth(hoje.Year, hoje.Month)}/{hoje:MM})");
            case "Semanal":
                var dif = ((int)hoje.DayOfWeek + 6) % 7; // segunda = 0
                var seg = hoje.AddDays(-dif);
                return (seg, seg.AddDays(6), $"Semana de {seg:dd/MM} a {seg.AddDays(6):dd/MM}");
            default:
                var ini = new DateTime(hoje.Year, hoje.Month, 1);
                return (ini, new DateTime(hoje.Year, hoje.Month, DateTime.DaysInMonth(hoje.Year, hoje.Month)), hoje.ToString("MMMM/yyyy", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")));
        }
    }

    private long LerCentavos(string texto, string nomeDoCampo)
    {
        if (string.IsNullOrWhiteSpace(texto)) return 0;
        if (!Dinheiro.TentarConverter(texto, out var c) || c < 0) throw new RegraDeNegocioException($"\"{nomeDoCampo}\" não parece um valor. Exemplo: 220,00");
        return c;
    }

    private long LerCentavosSemErro(string texto) => Dinheiro.TentarConverter(texto ?? "", out var c) && c > 0 ? c : 0;

    private async Task AtualizarResumoAsync()
    {
        if (_extras is null || EditandoId is not int id || Selecionado is not { } f) { ZerarResumo(); return; }
        var (de, ate, texto) = PeriodoAtual();
        var p = new FuncionarioPagamento
        {
            FuncionarioId = id, Frequencia = Frequencia, Tipo = TipoRemuneracao,
            ValeTransporteCentavos = LerCentavosSemErro(ValeTransporteTexto), ValeAlimentacaoCentavos = LerCentavosSemErro(ValeAlimentacaoTexto)
        };
        var linha = await LinhaDeAsync(f, de, ate);
        var lancs = (await _extras.ListarLancamentosAsync(id)).Where(l => l.Data.Date >= de && l.Data.Date <= ate).ToList();
        var salario = LerCentavosSemErro(SalarioTexto);
        _aPagarCentavos = FuncionarioExtrasService.CalcularAPagar(p, salario, linha?.ComissaoCentavos ?? 0, lancs, out var r);
        PeriodoTexto = texto;
        ResumoSalario = Dinheiro.Formatar(r.SalarioCentavos);
        ResumoVendido = Dinheiro.Formatar(linha?.VendidoCentavos ?? 0);
        ResumoComissao = Dinheiro.Formatar(r.ComissaoCentavos);
        ResumoBeneficios = Dinheiro.Formatar(r.BeneficiosCentavos);
        ResumoBonus = Dinheiro.Formatar(r.BonusCentavos);
        ResumoDescontos = "− " + Dinheiro.Formatar(r.DescontosCentavos);
        ResumoAPagar = Dinheiro.Formatar(r.TotalCentavos);
    }

    /// <summary>Guarda a forma de pagamento junto com o resto do cadastro (só de quem já existe).</summary>
    private async Task SalvarPagamentoDoFuncionarioAsync(int id)
    {
        if (_extras is null) return;
        await _extras.SalvarPagamentoAsync(new FuncionarioPagamento
        {
            FuncionarioId = id, Frequencia = Frequencia, Tipo = TipoRemuneracao,
            DiaPagamento = string.IsNullOrWhiteSpace(DiaPagamento) ? null : DiaPagamento.Trim(),
            ValeTransporteCentavos = LerCentavos(ValeTransporteTexto, "Vale-transporte"),
            ValeAlimentacaoCentavos = LerCentavos(ValeAlimentacaoTexto, "Vale-alimentação"),
            MetaMensalCentavos = LerCentavos(MetaMensalTexto, "Meta de vendas"),
            BonusMetaCentavos = LerCentavos(BonusMetaTexto, "Bônus da meta"),
            FormaRecebimento = FormaRecebimento,
            ChavePix = string.IsNullOrWhiteSpace(ChavePix) ? null : ChavePix.Trim()
        });
    }

    [RelayCommand]
    private Task LancarAsync() => ExecutarAsync(async () =>
    {
        if (_extras is null || EditandoId is not int id) return;
        var valor = LerCentavos(ValorLancamentoTexto, "Valor");
        var tipo = TipoLancamentoNovo switch
        {
            "Bônus" => TipoLancamentoFuncionario.Bonus,
            "Falta / desconto" => TipoLancamentoFuncionario.Desconto,
            _ => TipoLancamentoFuncionario.Vale
        };
        await _extras.AdicionarLancamentoAsync(id, tipo, valor, MotivoLancamentoNovo);
        ValorLancamentoTexto = MotivoLancamentoNovo = "";
        await RecarregarListasAsync(id);
        await AtualizarResumoAsync();
        MostrarSucesso("Lançado.");
    });

    [RelayCommand]
    private Task RemoverLancamentoAsync(LinhaLancFunc? linha) => ExecutarAsync(async () =>
    {
        if (_extras is null || linha is null || EditandoId is not int id) return;
        await _extras.RemoverLancamentoAsync(linha.Id);
        await RecarregarListasAsync(id);
        await AtualizarResumoAsync();
    });

    [RelayCommand]
    private Task MarcarComoPagoAsync() => ExecutarAsync(async () =>
    {
        if (_extras is null || EditandoId is not int id) return;
        if (_aPagarCentavos <= 0) throw new RegraDeNegocioException("Não há nada a pagar neste período.");
        await _extras.AdicionarLancamentoAsync(id, TipoLancamentoFuncionario.Pagamento, _aPagarCentavos, FormaRecebimento, PeriodoTexto);
        await RecarregarListasAsync(id);
        MostrarSucesso($"Pagamento de {Dinheiro.Formatar(_aPagarCentavos)} registrado.");
    });

    [RelayCommand]
    private Task AdicionarArquivosAsync() => ExecutarAsync(async () =>
    {
        if (_extras is null || EditandoId is not int id) return;
        var caminhos = EscolherArquivosParaAnexar();
        if (caminhos is not { Length: > 0 }) return;
        foreach (var c in caminhos)
            await _extras.AdicionarArquivoAsync(id, System.IO.Path.GetFileName(c), TipoArquivoNovo, await System.IO.File.ReadAllBytesAsync(c));
        await RecarregarListasAsync(id);
        MostrarSucesso(caminhos.Length == 1 ? "Arquivo guardado." : $"{caminhos.Length} arquivos guardados.");
    });

    [RelayCommand]
    private Task AbrirArquivoAsync(LinhaArqFunc? linha) => ExecutarAsync(async () =>
    {
        if (_extras is null || linha is null) return;
        var bytes = await _extras.LerArquivoAsync(linha.Id);
        if (bytes is null) throw new RegraDeNegocioException("Não achei o conteúdo deste arquivo.");
        var pasta = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "NexusLS-arquivos");
        System.IO.Directory.CreateDirectory(pasta);
        var destino = System.IO.Path.Combine(pasta, $"{linha.Id}-{linha.Nome}");
        await System.IO.File.WriteAllBytesAsync(destino, bytes);
        AbrirArquivoExterno(destino);
    });

    [RelayCommand]
    private Task ExcluirArquivoAsync(LinhaArqFunc? linha) => ExecutarAsync(async () =>
    {
        if (_extras is null || linha is null || EditandoId is not int id) return;
        await _extras.RemoverArquivoAsync(linha.Id);
        await RecarregarListasAsync(id);
    });

    /// <summary>A janela abre o QR do celular; o PDF montado volta por GuardarEscaneadoAsync.</summary>
    public event Action? PedirEscanear;
    [RelayCommand] private void EscanearComCelular() => PedirEscanear?.Invoke();

    public Task GuardarEscaneadoAsync(byte[] pdf) => ExecutarAsync(async () =>
    {
        if (_extras is null || EditandoId is not int id) return;
        await _extras.AdicionarArquivoAsync(id, $"escaneado-{DateTime.Now:yyyyMMdd-HHmmss}.pdf", TipoArquivoNovo, pdf);
        await RecarregarListasAsync(id);
        MostrarSucesso("Documento recebido do celular.");
    });

}
