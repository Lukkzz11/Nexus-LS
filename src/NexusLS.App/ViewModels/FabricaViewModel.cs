using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>
/// Estoque fábrica no layout da web aprovada: quatro abas (ordens, agenda, matéria-prima e perdas). As ordens têm o resumo que filtra,
/// a lista com a trilha das etapas e a ficha ao lado com os passos e a transferência para a loja. Os campos de grade são texto
/// no formato "P:10, M:20, G:5"; a conta e a gravação ficam no <see cref="ProducaoService"/>.
/// </summary>
public partial class FabricaViewModel : ViewModelBase
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private readonly ProducaoService _servico;
    private List<OrdemProducao> _ordens = new();

    public FabricaViewModel(ProducaoService servico)
    {
        _servico = servico;
        _ = CarregarAsync();
    }

    /// <summary>Pergunta antes de cancelar ordem ou desativar matéria-prima (a tela troca por uma caixa de confirmação).</summary>
    public Func<string, bool> Confirmar { get; set; } = _ => true;

    public ObservableCollection<LinhaOrdem> Ordens { get; } = new();
    public ObservableCollection<LinhaOrdem> OrdensLista { get; } = new();
    public ObservableCollection<LinhaMateria> Materias { get; } = new();
    public ObservableCollection<LinhaPerda> Perdas { get; } = new();
    public ObservableCollection<MateriaPrima> MateriasAtivas { get; } = new();
    public ObservableCollection<OrdemProducao> OrdensAbertas { get; } = new();
    public ObservableCollection<OpcaoMateria> OpcoesMateria { get; } = new();
    public ObservableCollection<OpcaoOrdem> OpcoesOrdem { get; } = new();
    public ObservableCollection<BarraWeb> CustoPorMotivo { get; } = new();

    public IReadOnlyList<OpcaoMotivo> Motivos { get; } =
        Enum.GetValues<MotivoPerda>().Select(m => new OpcaoMotivo(m, NomeMotivo(m))).ToList();

    public IReadOnlyList<string> TiposMateria { get; } =
        new[] { "Tecido / Malha", "Aviamento / Botão / Ilhós", "Zíper", "Linha de costura", "Etiqueta", "Elástico / Cós", "Embalagem" };

    /// <summary>0 ordens, 1 agenda, 2 matéria-prima, 3 perdas.</summary>
    [ObservableProperty] private int _aba;
    [ObservableProperty] private string _contagemOrdens = "";
    [ObservableProperty] private string _contagemAtrasadasAba = "";
    [ObservableProperty] private string _contagemBaixasAba = "";
    [ObservableProperty] private string _contagemPerdas = "";

    [ObservableProperty] private string _resumoAlertas = "";
    [ObservableProperty] private bool _temAlertas;

    // ---- resumo e filtro das ordens
    [ObservableProperty] private int _emProducao;
    [ObservableProperty] private int _pecasACaminho;
    [ObservableProperty] private int _prontas;
    [ObservableProperty] private int _atrasadas;
    /// <summary>abertas, todas, prontas ou atrasadas.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(VerAbertas), nameof(VerTodas), nameof(TemFiltroEspecial), nameof(FiltroEspecialTexto), nameof(TextoListaVazia))]
    private string _filtro = "abertas";

    public bool VerAbertas { get => Filtro != "todas"; set { if (value) Filtro = "abertas"; } }
    public bool VerTodas { get => Filtro == "todas"; set { if (value) Filtro = "todas"; } }
    public bool TemFiltroEspecial => Filtro is "prontas" or "atrasadas";
    public string FiltroEspecialTexto => Filtro == "prontas" ? "Prontas p/ a loja" : "Atrasadas";
    public string TextoListaVazia => Filtro == "abertas" ? "Nada na produção. Clique em Nova ordem para começar." : "Nenhuma ordem aqui.";

    // ---- ordem escolhida
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PainelOrdemAberto), nameof(MostrarAvancar), nameof(MostrarIrTransferencia), nameof(MostrarTransferir))]
    private LinhaOrdem? _ordemSelecionada;
    /// <summary>0 = Ordem, 1 = Transferir para a loja.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(NaTransferencia), nameof(MostrarAvancar), nameof(MostrarIrTransferencia), nameof(MostrarTransferir))]
    private int _abaOrdem;
    public bool PainelOrdemAberto => OrdemSelecionada is not null;
    public bool NaTransferencia => AbaOrdem == 1;
    public bool MostrarAvancar => AbaOrdem == 0 && OrdemSelecionada is { PodeAvancar: true };
    public bool MostrarIrTransferencia => AbaOrdem == 0 && OrdemSelecionada is { EmAcabamento: true };
    public bool MostrarTransferir => AbaOrdem == 1 && OrdemSelecionada is { Aberta: true };

    // ---- nova ordem (janela)
    [ObservableProperty] private bool _novaOrdemAberta;
    [ObservableProperty] private string _opModelo = "";
    [ObservableProperty] private string _opReferencia = "";
    [ObservableProperty] private string _opCategoria = "";
    [ObservableProperty] private string _opGrade = "";
    [ObservableProperty] private string _opCustoPeca = "";
    [ObservableProperty] private string _opTecido = "";
    [ObservableProperty] private DateTime? _opPrevisao;
    [ObservableProperty] private string _opObservacoes = "";

    // ---- transferência
    [ObservableProperty] private string _trGrade = "";
    [ObservableProperty] private string _trNome = "";
    [ObservableProperty] private string _trPrecoVarejo = "";
    [ObservableProperty] private string _trPrecoAtacado = "";

    // ---- matéria-prima
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TemMateria))] private LinhaMateria? _materiaSelecionada;
    [ObservableProperty] private string _contagemMaterias = "";
    [ObservableProperty] private string _mpNome = "";
    [ObservableProperty] private string _mpTipo = "";
    [ObservableProperty] private string _mpUnidade = "m";
    [ObservableProperty] private string _mpMinimo = "0";
    [ObservableProperty] private string _mpCusto = "";
    [ObservableProperty] private string _mpFornecedor = "";
    [ObservableProperty] private string _mpLocal = "";
    [ObservableProperty] private string _mpEstoqueInicial = "0";
    [ObservableProperty] private string _mpMovimento = "";
    public bool TemMateria => MateriaSelecionada is not null;

    // ---- perdas
    [ObservableProperty] private bool _perdaAberta;
    [ObservableProperty] private string _totalPerdas = "0";
    [ObservableProperty] private string _custoPerdas = "R$ 0,00";
    [ObservableProperty] private string _motivoMaisCusta = "—";
    [ObservableProperty] private OpcaoMotivo? _pdMotivo;
    [ObservableProperty] private MateriaPrima? _pdMateria;
    [ObservableProperty] private OpcaoMateria? _pdMateriaOpcao;
    [ObservableProperty] private string _pdMaterialLivre = "";
    [ObservableProperty] private OrdemProducao? _pdOrdem;
    [ObservableProperty] private OpcaoOrdem? _pdOrdemOpcao;
    [ObservableProperty] private string _pdQuantidade = "";
    [ObservableProperty] private string _pdCusto = "";
    [ObservableProperty] private string _pdObservacao = "";
    [ObservableProperty] private bool _pdBaixar = true;

    partial void OnPdMateriaOpcaoChanged(OpcaoMateria? value) => PdMateria = value?.Materia;
    partial void OnPdOrdemOpcaoChanged(OpcaoOrdem? value) => PdOrdem = value?.Ordem;
    partial void OnFiltroChanged(string value) => PreencherLista();

    partial void OnOrdemSelecionadaChanged(LinhaOrdem? value)
    {
        TrGrade = value is null ? "" : GradeTexto(value.Ordem.Grade);
        TrNome = value?.Ordem.Modelo ?? "";
        AbaOrdem = value is { EmAcabamento: true } ? 1 : 0;
    }

    partial void OnMateriaSelecionadaChanged(LinhaMateria? value)
    {
        MpMovimento = "";
        if (value is not { Materia: var m }) return;
        MpNome = m.Nome; MpTipo = m.Tipo; MpUnidade = m.Unidade; MpMinimo = m.EstoqueMinimo.ToString("0.###", PtBr);
        MpCusto = Dinheiro.FormatarParaEdicao(m.CustoUnitarioCentavos); MpFornecedor = m.Fornecedor ?? ""; MpLocal = m.Localizacao ?? "";
    }

    // ================= nomes e textos =================

    public static string NomeEtapa(StatusOrdemProducao s) => s switch
    {
        StatusOrdemProducao.Planejamento => "Planejamento",
        StatusOrdemProducao.Corte => "Corte",
        StatusOrdemProducao.Costura => "Costura e montagem",
        StatusOrdemProducao.Estampa => "Estamparia / silk",
        StatusOrdemProducao.Acabamento => "Revisão e acabamento",
        StatusOrdemProducao.Concluida => "Concluída (na loja)",
        _ => "Cancelada"
    };

    public static string NomeMotivo(MotivoPerda m) => m switch
    {
        MotivoPerda.FalhaNoCorte => "Falha no corte",
        MotivoPerda.DefeitoNoTecido => "Defeito no tecido",
        MotivoPerda.ErroNaCostura => "Erro na costura",
        MotivoPerda.FalhaNaEstampa => "Falha na estampa",
        MotivoPerda.SobraDeRolo => "Sobra de rolo",
        _ => "Outro"
    };

    public static string TextoPrazo(SituacaoPrazo prazo, int dias) => prazo switch
    {
        SituacaoPrazo.Atrasada => dias == -1 ? "Atrasada 1 dia" : $"Atrasada {-dias} dias",
        SituacaoPrazo.Hoje => "Vence hoje",
        SituacaoPrazo.SemData => "Sem data",
        _ => dias == 1 ? "Falta 1 dia" : $"Faltam {dias} dias"
    };

    public static string NivelPrazo(SituacaoPrazo prazo, int dias) => prazo switch
    {
        SituacaoPrazo.Atrasada => "perigo",
        SituacaoPrazo.Hoje => "aviso",
        SituacaoPrazo.ProximosSeteDias when dias <= 3 => "aviso",
        _ => ""
    };

    public static string GradeTexto(IEnumerable<OrdemProducaoGrade> grade) =>
        string.Join(", ", grade.Select(g => $"{g.Tamanho}:{g.Quantidade}"));

    /// <summary>"P:10, M:20" (ou "P=10 M=20") vira tamanho → quantidade. Texto fora do formato é recusado com a mensagem certa.</summary>
    public static Dictionary<string, int> LerGrade(string? texto)
    {
        var grade = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(texto)) return grade;
        foreach (var parte in Regex.Split(texto.Trim(), @"[,;\n]+|\s{2,}").Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            var m = Regex.Match(parte.Trim(), @"^(?<tam>.+?)\s*[:=]\s*(?<qtd>\d+)$");
            if (!m.Success) throw new RegraDeNegocioException($"Grade \"{parte.Trim()}\": use tamanho:quantidade, por exemplo P:10, M:20.");
            var tam = m.Groups["tam"].Value.Trim();
            grade[tam] = grade.GetValueOrDefault(tam) + int.Parse(m.Groups["qtd"].Value, CultureInfo.InvariantCulture);
        }
        return grade;
    }

    private static decimal Numero(string? texto, string campo)
    {
        if (string.IsNullOrWhiteSpace(texto)) return 0;
        var s = texto.Replace("R$", "").Replace(" ", "").Replace(" ", "");
        if (!s.Contains(',') && Regex.IsMatch(s, @"^\d+\.\d{1,3}$")) s = s.Replace('.', ',');
        return decimal.TryParse(s, NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands, PtBr, out var v)
            ? v : throw new RegraDeNegocioException($"{campo}: \"{texto}\" não é um número válido.");
    }

    private static long Centavos(string? texto, string campo) =>
        (long)Math.Round(Numero(texto, campo) * 100m, MidpointRounding.AwayFromZero);

    // ================= carregar =================

    [RelayCommand]
    private Task CarregarAsync() => ExecutarAsync(async () =>
    {
        var selOrdem = OrdemSelecionada?.Ordem.Id;
        var selMateria = MateriaSelecionada?.Materia.Id;
        var ordens = await _servico.ListarOrdensAsync();
        var materias = await _servico.ListarMateriasAsync();
        var perdas = await _servico.ListarPerdasAsync();
        var hoje = _servico.Hoje;
        _ordens = ordens;

        Ordens.Clear(); foreach (var o in ordens) Ordens.Add(new LinhaOrdem(o, hoje));
        Materias.Clear(); foreach (var m in materias) Materias.Add(new LinhaMateria(m));
        Perdas.Clear(); foreach (var p in perdas) Perdas.Add(new LinhaPerda(p));
        MateriasAtivas.Clear(); foreach (var m in materias) MateriasAtivas.Add(m);
        OrdensAbertas.Clear();
        foreach (var o in ordens.Where(o => o.Status is not (StatusOrdemProducao.Concluida or StatusOrdemProducao.Cancelada))) OrdensAbertas.Add(o);

        OpcoesMateria.Clear(); OpcoesMateria.Add(new OpcaoMateria(null, "—"));
        foreach (var m in materias) OpcoesMateria.Add(new OpcaoMateria(m, m.Nome));
        OpcoesOrdem.Clear(); OpcoesOrdem.Add(new OpcaoOrdem(null, "—"));
        foreach (var o in OrdensAbertas) OpcoesOrdem.Add(new OpcaoOrdem(o, $"{o.Codigo} · {o.Modelo}"));

        // resumo das ordens
        var abertas = Ordens.Where(o => o.Aberta).ToList();
        EmProducao = abertas.Count;
        PecasACaminho = abertas.Sum(o => o.Total);
        Prontas = abertas.Count(o => o.EmAcabamento);
        Atrasadas = abertas.Count(o => o.Atrasada);
        PreencherLista();

        OrdemSelecionada = Ordens.FirstOrDefault(o => o.Ordem.Id == selOrdem);
        MateriaSelecionada = Materias.FirstOrDefault(m => m.Materia.Id == selMateria);
        PreencherAgenda(ordens);
        PdMotivo ??= Motivos[0];

        // abas
        var baixas = materias.Where(m => m.AbaixoDoMinimo).Select(m => m.Nome).ToList();
        ContagemOrdens = EmProducao.ToString(PtBr);
        ContagemAtrasadasAba = Atrasadas > 0 ? Atrasadas.ToString(PtBr) : "";
        ContagemBaixasAba = baixas.Count > 0 ? baixas.Count.ToString(PtBr) : "";
        ContagemPerdas = perdas.Count.ToString(PtBr);
        ContagemMaterias = $"{materias.Count} material(is)";
        TemAlertas = baixas.Count > 0;
        ResumoAlertas = baixas.Count == 0 ? "" : $"{string.Join(", ", baixas)}.";

        // perdas
        TotalPerdas = perdas.Count.ToString(PtBr);
        CustoPerdas = Dinheiro.Formatar(perdas.Sum(p => p.CustoEstimadoCentavos));
        var porMotivo = perdas.GroupBy(p => p.Motivo)
            .Select(g => (Motivo: NomeMotivo(g.Key), Custo: g.Sum(p => p.CustoEstimadoCentavos)))
            .Where(x => x.Custo > 0).OrderByDescending(x => x.Custo).ToList();
        MotivoMaisCusta = porMotivo.Count > 0 ? porMotivo[0].Motivo : "—";
        CustoPorMotivo.Clear();
        var maior = porMotivo.Count > 0 ? porMotivo[0].Custo : 1;
        foreach (var x in porMotivo) CustoPorMotivo.Add(new BarraWeb(x.Motivo, Dinheiro.Formatar(x.Custo), "", (double)x.Custo / maior));
    });

    private void PreencherLista()
    {
        bool Passa(LinhaOrdem o) => Filtro switch
        {
            "todas" => true,
            "prontas" => o.EmAcabamento,
            "atrasadas" => o.Atrasada,
            _ => o.Aberta
        };
        var sel = OrdemSelecionada;
        OrdensLista.Clear();
        foreach (var o in Ordens.Where(Passa)
                     .OrderByDescending(o => o.Aberta)
                     .ThenBy(o => o.Grupo)
                     .ThenBy(o => o.Ordem.PrevisaoTermino ?? DateTime.MaxValue))
            OrdensLista.Add(o);
        if (sel is not null && OrdensLista.Contains(sel)) OrdemSelecionada = sel;
    }

    // ================= ordens =================

    /// <summary>Clique num número do resumo: mostra só aquelas ordens (clicar de novo volta para as abertas).</summary>
    [RelayCommand]
    private void Filtrar(string? chave)
    {
        chave ??= "abertas";
        Filtro = Filtro == chave && chave != "abertas" ? "abertas" : chave;
    }

    [RelayCommand] private void FecharOrdem() => OrdemSelecionada = null;
    [RelayCommand] private void IrParaTransferencia() => AbaOrdem = 1;

    [RelayCommand]
    private void AbrirNovaOrdem()
    {
        OpModelo = OpReferencia = OpCategoria = OpGrade = OpCustoPeca = OpTecido = OpObservacoes = "";
        OpPrevisao = null;
        NovaOrdemAberta = true;
    }

    [RelayCommand] private void FecharNovaOrdem() => NovaOrdemAberta = false;

    [RelayCommand]
    private Task CriarOrdemAsync() => ExecutarAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(OpModelo)) throw new RegraDeNegocioException("Informe o modelo.");
        var grade = LerGrade(OpGrade);
        if (grade.Count == 0) throw new RegraDeNegocioException("Informe a grade, por exemplo P:10, M:20, G:5.");
        var ordem = await _servico.CriarOrdemAsync(new DadosOrdemProducao(OpModelo, grade, OpReferencia, OpCategoria, OpPrevisao,
            OpTecido, null, Centavos(OpCustoPeca, "Custo por peça"), OpObservacoes));
        OpModelo = OpReferencia = OpCategoria = OpGrade = OpCustoPeca = OpTecido = OpObservacoes = "";
        OpPrevisao = null;
        NovaOrdemAberta = false;
        Aba = 0;
        Filtro = "abertas";
        await CarregarAsync();
        OrdemSelecionada = Ordens.FirstOrDefault(o => o.Ordem.Id == ordem.Id);
        MostrarSucesso($"Ordem {ordem.Codigo} criada.");
    });

    [RelayCommand]
    private Task AvancarEtapaAsync() => ExecutarAsync(async () =>
    {
        var ordem = Selecionada();
        var nova = await _servico.AvancarEtapaAsync(ordem.Id);
        await CarregarAsync();
        MostrarSucesso($"{nova.Codigo} agora está em: {NomeEtapa(nova.Status)}.");
    });

    [RelayCommand]
    private Task CancelarOrdemAsync() => ExecutarAsync(async () =>
    {
        var ordem = Selecionada();
        if (!Confirmar($"A ordem {ordem.Codigo} ({ordem.Modelo}) fica cancelada e sai da produção.")) return;
        await _servico.CancelarOrdemAsync(ordem.Id);
        await CarregarAsync();
        MostrarSucesso($"{ordem.Codigo} cancelada.");
    });

    [RelayCommand]
    private Task TransferirParaLojaAsync() => ExecutarAsync(async () =>
    {
        var ordem = Selecionada();
        var grade = LerGrade(TrGrade);
        if (grade.Count == 0) throw new RegraDeNegocioException("Informe as peças prontas por tamanho (ex.: P:10, M:20)");
        var r = await _servico.TransferirParaLojaAsync(ordem.Id, new DadosTransferenciaFabrica(grade, Nome: TrNome,
            PrecoVendaCentavos: Centavos(TrPrecoVarejo, "Preço de varejo"), PrecoAtacadoCentavos: Centavos(TrPrecoAtacado, "Preço de atacado")));
        TrPrecoVarejo = TrPrecoAtacado = "";
        await CarregarAsync();
        MostrarSucesso($"{r.TotalPecas} peça(s) de \"{r.ProdutoNome}\" entraram no estoque da loja{(r.ProdutoNovo ? " (produto novo)" : "")}. {ordem.Codigo} concluída.");
    });

    private OrdemProducao Selecionada() =>
        OrdemSelecionada?.Ordem ?? throw new RegraDeNegocioException("Escolha uma ordem de produção na lista.");

    /// <summary>Esc: fecha a ficha aberta (ordem ou matéria-prima).</summary>
    [RelayCommand]
    private void FecharPainel()
    {
        if (NovaOrdemAberta) { NovaOrdemAberta = false; return; }
        if (PerdaAberta) { PerdaAberta = false; return; }
        OrdemSelecionada = null;
        if (MateriaSelecionada is not null) NovaMateria();
    }

    // ================= matéria-prima =================

    private DadosMateriaPrima LerMateria() =>
        new(MpNome, string.IsNullOrWhiteSpace(MpTipo) ? "Outro" : MpTipo, string.IsNullOrWhiteSpace(MpUnidade) ? "un" : MpUnidade,
            Numero(MpMinimo, "Estoque mínimo"), Centavos(MpCusto, "Custo"), MpFornecedor, MpLocal);

    [RelayCommand]
    private void NovaMateria()
    {
        MateriaSelecionada = null;
        LimparMateria();
    }

    [RelayCommand]
    private Task CadastrarMateriaAsync() => ExecutarAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(MpNome)) throw new RegraDeNegocioException("Informe o nome da matéria-prima.");
        var m = await _servico.CadastrarMateriaAsync(LerMateria(), Numero(MpEstoqueInicial, "Estoque inicial"));
        LimparMateria();
        await CarregarAsync();
        MateriaSelecionada = Materias.FirstOrDefault(x => x.Materia.Id == m.Id);
        MostrarSucesso($"{m.Nome} cadastrada.");
    });

    [RelayCommand]
    private Task SalvarMateriaAsync() => ExecutarAsync(async () =>
    {
        var m = (MateriaSelecionada ?? throw new RegraDeNegocioException("Escolha uma matéria-prima na lista.")).Materia;
        await _servico.EditarMateriaAsync(m.Id, LerMateria());
        await CarregarAsync();
        MostrarSucesso("Matéria-prima salva");
    });

    [RelayCommand] private Task EntradaMateriaAsync() => MoverEstoque(+1);
    [RelayCommand] private Task SaidaMateriaAsync() => MoverEstoque(-1);

    private Task MoverEstoque(int sinal) => ExecutarAsync(async () =>
    {
        var m = (MateriaSelecionada ?? throw new RegraDeNegocioException("Escolha uma matéria-prima na lista.")).Materia;
        var qtd = Numero(MpMovimento, "Quantidade");
        if (qtd <= 0) throw new RegraDeNegocioException("Informe a quantidade, maior que zero.");
        var r = await _servico.AjustarEstoqueMateriaAsync(m.Id, sinal * qtd);
        MpMovimento = "";
        await CarregarAsync();
        MostrarSucesso($"{r.Nome}: agora tem {r.EstoqueAtual.ToString("0.###", PtBr)} {r.Unidade}");
    });

    [RelayCommand]
    private Task DesativarMateriaAsync() => ExecutarAsync(async () =>
    {
        var m = (MateriaSelecionada ?? throw new RegraDeNegocioException("Escolha uma matéria-prima na lista.")).Materia;
        if (!Confirmar($"{m.Nome} sai da lista. O histórico de perdas continua.")) return;
        await _servico.DefinirMateriaAtivaAsync(m.Id, false);
        MateriaSelecionada = null;
        LimparMateria();
        await CarregarAsync();
        MostrarSucesso("Matéria-prima desativada");
    });

    private void LimparMateria()
    {
        MpNome = MpTipo = MpCusto = MpFornecedor = MpLocal = MpMovimento = "";
        MpMinimo = MpEstoqueInicial = "0";
        MpUnidade = "m";
    }

    // ================= perdas =================

    [RelayCommand]
    private void AbrirPerda()
    {
        PdMotivo = Motivos[0];
        PdMateriaOpcao = OpcoesMateria.FirstOrDefault();
        PdOrdemOpcao = OpcoesOrdem.FirstOrDefault();
        PdQuantidade = PdCusto = PdObservacao = PdMaterialLivre = "";
        PdBaixar = true;
        PerdaAberta = true;
    }

    [RelayCommand] private void FecharPerda() => PerdaAberta = false;

    [RelayCommand]
    private Task RegistrarPerdaAsync() => ExecutarAsync(async () =>
    {
        var perda = await _servico.RegistrarPerdaAsync(new DadosPerda(PdMotivo?.Valor ?? MotivoPerda.Outro, Numero(PdQuantidade, "Quantidade"),
            PdMaterialLivre, PdMateria?.Id, PdOrdem?.Id, null,
            string.IsNullOrWhiteSpace(PdCusto) ? null : Centavos(PdCusto, "Custo estimado"), PdObservacao, PdBaixar));
        PdQuantidade = PdCusto = PdObservacao = PdMaterialLivre = "";
        PdMateria = null; PdOrdem = null;
        PdMateriaOpcao = null; PdOrdemOpcao = null;
        PerdaAberta = false;
        await CarregarAsync();
        MostrarSucesso($"Perda registrada: {perda.Quantidade.ToString("0.###", PtBr)} {perda.Unidade} de {perda.MaterialNome} ({Dinheiro.Formatar(perda.CustoEstimadoCentavos)}).");
    });
}
