using System.ComponentModel;
using NexusLS.App.Impressao;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Um documento impresso na lista da página "Cupons impressos", com o que a loja ajustou nele.</summary>
public sealed partial class DocumentoCupomViewModel : ObservableObject
{
    public DocumentoCupomViewModel(string chave, string nome, string descricao, string tituloPadrao, int linhasPadrao,
        string? rodapePadrao = null, bool temAviso = false, bool ehVenda = false, bool ehGeral = false)
    {
        Chave = chave; Nome = nome; Descricao = descricao; TituloPadrao = tituloPadrao; LinhasPadrao = linhasPadrao;
        RodapePadrao = rodapePadrao; TemAviso = temAviso; EhVenda = ehVenda; EhGeral = ehGeral;
        if (RotulosDosDocumentos.Por.TryGetValue(chave, out var lista))
            Rotulos = lista.Select(r => new RotuloEditavel(r.Chave, r.Nome, r.Padrao)).ToList();
        foreach (var r in Rotulos) r.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Rotulos));
    }

    /// <summary>Os textos fixos deste documento que a loja pode trocar.</summary>
    public IReadOnlyList<RotuloEditavel> Rotulos { get; } = Array.Empty<RotuloEditavel>();
    public bool TemRotulos => Rotulos.Count > 0;

    public string Chave { get; }
    public string Nome { get; }
    public string Descricao { get; }
    public string TituloPadrao { get; }
    public int LinhasPadrao { get; }
    public string? RodapePadrao { get; }
    /// <summary>Tem código de barras de troca, então leva o aviso embaixo dele.</summary>
    public bool TemAviso { get; }
    /// <summary>O cupom de venda tem a sua tela própria (modelos, garantia, assinatura...).</summary>
    public bool EhVenda { get; }
    /// <summary>Nome da loja, separador, letras e código de barras: vale para todos os documentos.</summary>
    public bool EhGeral { get; }
    public bool PersonalizaTexto => !EhVenda && !EhGeral;
    /// <summary>Só o comprovante para presente mostra endereço e telefone da loja (dá para esconder).</summary>
    public bool TemContato => Chave == PersonalizacaoCupons.Presente;

    public string TituloRotulo => $"Título (padrão: {TituloPadrao})";
    public string RodapeRotulo => RodapePadrao is null
        ? "Mensagem no fim do documento (opcional)"
        : "Mensagem no fim (em branco = o texto padrão do Nexus)";
    public string LinhasRotulo => $"Linhas em branco no fim (padrão: {LinhasPadrao}, de 0 a 15)";

    [ObservableProperty] private string _titulo = "";
    [ObservableProperty] private string _topo = "";
    [ObservableProperty] private string _rodape = "";
    [ObservableProperty] private string _linhasFinais = "";
    [ObservableProperty] private bool _semContato;
    /// <summary>O que a loja marcou para sair neste documento (nulo = o padrão).</summary>
    [ObservableProperty] private HashSet<string>? _mostrar;

    public bool TemCodigo => ItensDoCupom.TemCodigo(Chave);

    public bool Alterado => Titulo.Trim().Length + Topo.Trim().Length + Rodape.Trim().Length + LinhasFinais.Trim().Length > 0 || SemContato
        || Rotulos.Any(r => r.Valor.Trim().Length > 0) || Mostrar is not null;

    public void Limpar() { Titulo = ""; Topo = ""; Rodape = ""; LinhasFinais = ""; SemContato = false; Mostrar = null; foreach (var r in Rotulos) r.Valor = ""; }
}

/// <summary>Uma caixinha de "O que mostrar no cupom" (logo, nome, CNPJ...).</summary>
public sealed class ItemMostrar : ObservableObject
{
    private readonly Func<bool> _ler;
    private readonly Action<bool> _gravar;
    public ItemMostrar(string chave, string nome, Func<bool> ler, Action<bool> gravar) { Chave = chave; Nome = nome; _ler = ler; _gravar = gravar; }
    public string Chave { get; }
    public string Nome { get; }
    public bool Marcado
    {
        get => _ler();
        set { if (_ler() == value) return; _gravar(value); OnPropertyChanged(); }
    }
    public void Recarregar() => OnPropertyChanged(nameof(Marcado));
}

/// <summary>Um rótulo do cupom de venda que a loja pode trocar (ex.: "Subtotal:" por "Soma:").</summary>
public sealed partial class RotuloEditavel : ObservableObject
{
    public RotuloEditavel(string chave, string nome, string padrao) { Chave = chave; Nome = nome; Padrao = padrao; }
    public string Chave { get; }
    public string Nome { get; }
    public string Padrao { get; }
    [ObservableProperty] private string _valor = "";
}

/// <summary>O visual dos cupons que a loja ajusta (nome, letras, separador, rótulos, linhas livres, código de barras e contato).</summary>
public sealed partial class AparenciaCupomViewModel : ObservableObject
{
    public static readonly IReadOnlyList<string> Separadores = new[] { "-", "=", "*", ".", "" };
    public IReadOnlyList<string> SeparadorNomes { get; } =
        new[] { "Traços ( ------ )", "Igual ( ====== )", "Asteriscos ( ****** )", "Pontos ( ...... )", "Nenhum (linha em branco)" };
    public IReadOnlyList<string> TamanhosDoNome { get; } = new[] { "Normal", "Grande", "Extra grande" };

    public IReadOnlyList<RotuloEditavel> Rotulos { get; } = new[]
    {
        new RotuloEditavel("itens", "Título da lista de itens", "ITENS DA VENDA"),
        new RotuloEditavel("venda", "Número da venda", "Venda / Pedido:"),
        new RotuloEditavel("data", "Data e hora", "Data/Hora:"),
        new RotuloEditavel("operador", "Operador", "Operador:"),
        new RotuloEditavel("cliente", "Cliente", "Cliente:"),
        new RotuloEditavel("subtotal", "Subtotal", "Subtotal:"),
        new RotuloEditavel("desconto", "Desconto", "Desconto:"),
        new RotuloEditavel("total", "Total", "TOTAL A PAGAR:"),
        new RotuloEditavel("pagamento", "Forma de pagamento", "Forma de Pagamento:"),
        new RotuloEditavel("recebido", "Valor recebido", "Recebido:"),
        new RotuloEditavel("troco", "Troco", "TROCO:"),
        new RotuloEditavel("impresso", "Linha de assinatura do programa", "Impresso pelo Nexus LS")
    };

    [ObservableProperty] private bool _nomeMostrar = true;
    [ObservableProperty] private string _nomeTexto = "";
    [ObservableProperty] private int _nomeTamanho = 1;
    [ObservableProperty] private int _separador;
    [ObservableProperty] private bool _rotulosNegrito = true;

    [ObservableProperty] private string _tituloTexto = "";
    [ObservableProperty] private bool _cabecalhoEsquerda;
    [ObservableProperty] private string _linhasLivres = "";
    [ObservableProperty] private bool _codigoMostrar = true;
    [ObservableProperty] private bool _rodapeMostrar = true;
    [ObservableProperty] private string _codigoLegenda = "";
    [ObservableProperty] private string _codigoAltura = "44";

    [ObservableProperty] private bool _extrasMostrar = true;
    [ObservableProperty] private string _instagram = "";
    [ObservableProperty] private string _site = "";
    [ObservableProperty] private string _horario = "";

    public AparenciaCupomViewModel()
    {
        foreach (var r in Rotulos) r.PropertyChanged += (_, _) => OnPropertyChanged(string.Empty);
    }

    public void LimparGeral()
    {
        NomeMostrar = true; NomeTexto = ""; NomeTamanho = 1; Separador = 0; RotulosNegrito = true; CodigoLegenda = ""; CodigoAltura = "44";
    }

    public void LimparVenda()
    {
        TituloTexto = ""; CabecalhoEsquerda = false; LinhasLivres = ""; CodigoMostrar = true; RodapeMostrar = true;
        foreach (var r in Rotulos) r.Valor = "";
    }

    public void De(LayoutCupom l)
    {
        NomeMostrar = l.NomeMostrar; NomeTexto = l.NomeTexto ?? ""; NomeTamanho = Math.Clamp(l.NomeTamanho, 0, 2);
        Separador = Math.Max(0, Array.IndexOf(Separadores.ToArray(), l.Separador)); RotulosNegrito = l.RotulosNegrito;
        TituloTexto = l.TituloTexto ?? ""; CabecalhoEsquerda = l.CabecalhoEsquerda; LinhasLivres = l.LinhasLivres ?? "";
        CodigoMostrar = l.CodigoMostrar; RodapeMostrar = l.RodapeMostrar; CodigoLegenda = l.CodigoLegenda ?? ""; CodigoAltura = l.CodigoAltura.ToString();
        ExtrasMostrar = l.ExtrasMostrar; Instagram = l.Instagram ?? ""; Site = l.Site ?? ""; Horario = l.Horario ?? "";
        foreach (var r in Rotulos) r.Valor = l.Rotulos.TryGetValue(r.Chave, out var t) ? t : "";
    }

    public LayoutCupom Para()
    {
        var altura = CodigoAltura.Trim().Length == 0 ? 44
            : int.TryParse(CodigoAltura.Trim(), out var h) && h is >= LayoutCupom.CodigoAlturaMin and <= LayoutCupom.CodigoAlturaMax ? h
            : throw new RegraDeNegocioException($"A altura do código de barras deve ser um número de {LayoutCupom.CodigoAlturaMin} a {LayoutCupom.CodigoAlturaMax}.");
        string? V(string t) => string.IsNullOrWhiteSpace(t) ? null : t.Trim();
        var l = new LayoutCupom
        {
            NomeMostrar = NomeMostrar, NomeTexto = V(NomeTexto), NomeTamanho = NomeTamanho,
            Separador = Separadores[Math.Clamp(Separador, 0, Separadores.Count - 1)], RotulosNegrito = RotulosNegrito,
            TituloTexto = V(TituloTexto), CabecalhoEsquerda = CabecalhoEsquerda, LinhasLivres = V(LinhasLivres),
            CodigoMostrar = CodigoMostrar, RodapeMostrar = RodapeMostrar, CodigoLegenda = V(CodigoLegenda), CodigoAltura = altura,
            ExtrasMostrar = ExtrasMostrar, Instagram = V(Instagram), Site = V(Site), Horario = V(Horario)
        };
        foreach (var r in Rotulos.Where(r => V(r.Valor) is not null)) l.Rotulos[r.Chave] = r.Valor.Trim();
        return l;
    }
}

/// <summary>Página "Cupons impressos": ajustar os textos de cada documento que o Nexus imprime, com prévia.</summary>
public partial class ConfiguracoesViewModel
{
    public IReadOnlyList<DocumentoCupomViewModel> Documentos { get; } = new[]
    {
        new DocumentoCupomViewModel("venda", "Cupom de venda", "O cupom não fiscal que sai a cada venda: modelo, logo, o que aparece, textos de cada linha, mensagens, garantia e assinatura.",
            "CUPOM NÃO FISCAL", 1, temAviso: true, ehVenda: true),
        new DocumentoCupomViewModel(PersonalizacaoCupons.Presente, "Presente", "Sai sem preços, para quem ganhou a peça poder trocar.",
            "*** PARA PRESENTE ***", 0, "PARA TROCAR, APRESENTE ESTE COMPROVANTE NA LOJA", temAviso: true),
        new DocumentoCupomViewModel(PersonalizacaoCupons.Troca, "Troca", "Registra o que o cliente devolveu e o que levou.",
            "COMPROVANTE DE TROCA", 1),
        new DocumentoCupomViewModel(PersonalizacaoCupons.Vale, "Vale-troca", "O crédito que o cliente leva para usar depois.",
            "VALE-TROCA", 1, "Apresente este vale no caixa. Vale como pagamento, no todo ou em parte. Não é trocado por dinheiro."),
        new DocumentoCupomViewModel(PersonalizacaoCupons.Defeito, "Peça com defeito", "Vai presa na peça que voltou com defeito.",
            "*** PEÇA COM DEFEITO ***", 0),
        new DocumentoCupomViewModel(PersonalizacaoCupons.Separacao, "Lista de separação", "Para a expedição conferir cada item do pedido.",
            "LISTA DE SEPARAÇÃO", 1)
    };

    public AparenciaCupomViewModel Aparencia { get; } = new();

    [ObservableProperty] private DocumentoCupomViewModel? _documentoSelecionado;
    [ObservableProperty] private System.Windows.Media.ImageSource? _codigoPreviaImagem;
    [ObservableProperty] private double _codigoPreviaAltura = 44;
    [ObservableProperty] private IReadOnlyList<IReadOnlyList<SegmentoPrevia>> _linhasPosCodigo = Array.Empty<IReadOnlyList<SegmentoPrevia>>();
    [ObservableProperty] private bool _avisoTrocaLigado = true;
    [ObservableProperty] private string _avisoTroca = "";
    [ObservableProperty] private IReadOnlyList<IReadOnlyList<SegmentoPrevia>> _linhasPreviaDoc = Array.Empty<IReadOnlyList<SegmentoPrevia>>();
    [ObservableProperty] private System.Windows.Media.ImageSource? _logoPreviaDoc;
    [ObservableProperty] private IReadOnlyList<ItemMostrar> _itensMostrarDoc = Array.Empty<ItemMostrar>();

    public string TituloMostrarDoc => DocumentoSelecionado is { } d ? $"O que mostrar no {(d.EhVenda ? "cupom de venda" : d.Nome.ToLowerInvariant())}" : "O que mostrar";

    /// <summary>A mensagem do fim: no cupom de venda é a da loja; nos outros documentos, a de cada um.</summary>
    public string MensagemFimDoc
    {
        get => DocumentoSelecionado is { EhVenda: false } d ? d.Rodape : RodapeCupom;
        set
        {
            if (DocumentoSelecionado is { EhVenda: false } d) d.Rodape = value; else RodapeCupom = value;
            OnPropertyChanged();
        }
    }

    public string MensagemFimPadrao => DocumentoSelecionado is { EhVenda: false } d
        ? (d.RodapePadrao is null ? "Opcional" : "Em branco = " + d.RodapePadrao)
        : "Em branco = " + MontadorCupom.MensagemPadrao;

    /// <summary>O que sai por padrão num documento (o logo segue a opção do cupom de venda).</summary>
    private HashSet<string> MostrarPadrao(DocumentoCupomViewModel d)
    {
        var m = new HashSet<string>(ItensDoCupom.Padrao(d.Chave));
        if (!CupomMostrarLogo) m.Remove(ItensDoCupom.Logo);
        if (d.SemContato) { m.Remove(ItensDoCupom.Endereco); m.Remove(ItensDoCupom.Tel); }
        return m;
    }

    private void MontarItensMostrar()
    {
        if (DocumentoSelecionado is not { } doc) { ItensMostrarDoc = Array.Empty<ItemMostrar>(); return; }
        var itens = new List<ItemMostrar>();
        foreach (var (chave, nome) in ItensDoCupom.Todos)
        {
            if (chave == ItensDoCupom.Codigo && !doc.TemCodigo) continue;
            if (doc.EhVenda)
            {
                (Func<bool> ler, Action<bool> gravar) = chave switch
                {
                    ItensDoCupom.Logo => (() => CupomMostrarLogo, v => CupomMostrarLogo = v),
                    ItensDoCupom.Nome => (() => Aparencia.NomeMostrar, v => Aparencia.NomeMostrar = v),
                    ItensDoCupom.Razao => (() => CupomMostrarRazaoSocial, v => CupomMostrarRazaoSocial = v),
                    ItensDoCupom.Cnpj => (() => CupomMostrarDocumento, v => CupomMostrarDocumento = v),
                    ItensDoCupom.Ie => (() => CupomMostrarInscricao, v => CupomMostrarInscricao = v),
                    ItensDoCupom.Tel => (() => CupomMostrarTelefone, v => CupomMostrarTelefone = v),
                    ItensDoCupom.Email => (() => CupomMostrarEmail, v => CupomMostrarEmail = v),
                    ItensDoCupom.Endereco => (() => CupomMostrarEndereco, v => CupomMostrarEndereco = v),
                    ItensDoCupom.Cidade => (() => CupomMostrarCidade, v => CupomMostrarCidade = v),
                    ItensDoCupom.Instagram => (() => Aparencia.ExtrasMostrar, v => Aparencia.ExtrasMostrar = v),
                    ItensDoCupom.Rodape => (() => Aparencia.RodapeMostrar, v => Aparencia.RodapeMostrar = v),
                    _ => ((Func<bool>)(() => Aparencia.CodigoMostrar), (Action<bool>)(v => Aparencia.CodigoMostrar = v))
                };
                itens.Add(new ItemMostrar(chave, nome, ler, gravar));
            }
            else
            {
                var c = chave;
                itens.Add(new ItemMostrar(chave, nome,
                    () => (doc.Mostrar ?? MostrarPadrao(doc)).Contains(c),
                    v =>
                    {
                        var m = new HashSet<string>(doc.Mostrar ?? MostrarPadrao(doc));
                        if (v) m.Add(c); else m.Remove(c);
                        doc.Mostrar = m.SetEquals(MostrarPadrao(doc)) ? null : m;
                    }));
            }
        }
        ItensMostrarDoc = itens;
    }

    public string AvisoTrocaPadrao => "Em branco = " + MontadorCupom.AvisoDeTroca;

    private void IniciarDocumentos()
    {
        foreach (var d in Documentos) d.PropertyChanged += DocumentoMudou;
        Aparencia.PropertyChanged += (_, _) => AtualizarPrevia();
        DocumentoSelecionado = Documentos[0];
    }

    private void DocumentoMudou(object? remetente, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DocumentoCupomViewModel.Titulo) or nameof(DocumentoCupomViewModel.Topo) or nameof(DocumentoCupomViewModel.Mostrar)
            or nameof(DocumentoCupomViewModel.Rodape) or nameof(DocumentoCupomViewModel.LinhasFinais) or nameof(DocumentoCupomViewModel.SemContato) or nameof(DocumentoCupomViewModel.Rotulos))
            AtualizarPreviaDocumento();
    }

    partial void OnDocumentoSelecionadoChanged(DocumentoCupomViewModel? value)
    {
        MontarItensMostrar();
        OnPropertyChanged(nameof(MensagemFimDoc));
        OnPropertyChanged(nameof(MensagemFimPadrao));
        OnPropertyChanged(nameof(TituloMostrarDoc));
        AtualizarPreviaDocumento();
    }
    partial void OnAvisoTrocaLigadoChanged(bool value) => AtualizarPreviaDocumento();
    partial void OnAvisoTrocaChanged(string value) => AtualizarPreviaDocumento();

    private void CarregarDocumentos(string? json)
    {
        var p = PersonalizacaoCupons.Ler(json);
        AvisoTrocaLigado = p.AvisoTrocaLigado;
        AvisoTroca = p.AvisoTroca ?? "";
        foreach (var d in Documentos.Where(d => d.PersonalizaTexto))
        {
            var x = p.Doc(d.Chave);
            d.Titulo = x.Titulo ?? "";
            d.Topo = x.Topo ?? "";
            d.Rodape = x.Rodape ?? "";
            d.LinhasFinais = x.LinhasFinais?.ToString() ?? "";
            d.SemContato = x.SemContato;
            d.Mostrar = x.Mostrar is null ? null : new HashSet<string>(x.Mostrar);
            foreach (var r in d.Rotulos) r.Valor = x.Rotulos.TryGetValue(r.Chave, out var t) ? t : "";
        }
        Aparencia.De(p.Lay);
        AtualizarPrevia();
    }

    /// <summary>O que vai para o banco: só o que difere do padrão (vazio se nada foi mudado).</summary>
    private string MontarJsonDosDocumentos()
    {
        var p = new PersonalizacaoCupons { AvisoTrocaLigado = AvisoTrocaLigado, AvisoTroca = AvisoTroca.Trim(), Layout = Aparencia.Para() };
        foreach (var d in Documentos.Where(d => d.PersonalizaTexto && d.Alterado))
        {
            int? linhas = null;
            if (d.LinhasFinais.Trim().Length > 0)
            {
                if (!int.TryParse(d.LinhasFinais.Trim(), out var n) || n is < 0 or > 15)
                    throw new RegraDeNegocioException($"{d.Nome}: as linhas em branco no fim devem ser um número de 0 a 15.");
                linhas = n;
            }
            p.Documentos[d.Chave] = new PersonalizacaoDocumento
            {
                Titulo = Vazio(d.Titulo), Topo = Vazio(d.Topo), Rodape = Vazio(d.Rodape), LinhasFinais = linhas, SemContato = d.SemContato,
                Mostrar = d.Mostrar?.OrderBy(x => x).ToList()
            };
            foreach (var r in d.Rotulos.Where(r => r.Valor.Trim().Length > 0)) p.Documentos[d.Chave].Rotulos[r.Chave] = r.Valor.Trim();
        }
        return p.Gravar();
    }

    private void AtualizarPreviaDocumento()
    {
        if (DocumentoSelecionado is not { } doc) return;
        try
        {
            var loja = ConfigDoFormulario();
            string? codigo = null;
            string texto;
            switch (doc.Chave)
            {
                case PersonalizacaoCupons.Presente:
                    texto = MontadorCupom.MontarPresente(MontadorCupom.VendaDeExemplo(), loja); codigo = "TROCA123"; break;
                case PersonalizacaoCupons.Troca:
                    texto = MontadorCupom.MontarComprovanteTroca(MontadorCupom.TrocaDeExemplo(), null, "Consumidor Final", loja); break;
                case PersonalizacaoCupons.Vale:
                {
                    var (vale, itens) = MontadorCupom.ValeDeExemplo();
                    texto = MontadorCupom.MontarValeTroca(vale, itens, loja); codigo = vale.Codigo; break;
                }
                case PersonalizacaoCupons.Defeito:
                    texto = MontadorCupom.MontarDefeito(MontadorCupom.DefeitoDeExemplo(), loja); codigo = "DEF7"; break;
                case PersonalizacaoCupons.Separacao:
                    texto = MontadorCupom.MontarListaSeparacao(MontadorCupom.PedidoDeExemplo(), loja); break;
                default:
                    texto = MontadorCupom.Montar(VendaDePrevia(), loja);
                    if (MontadorCupom.CodigoDoCupomLigado(loja)) codigo = "TROCA123";
                    break;
            }
            if (codigo is not null && !MontadorCupom.ComCodigo(loja, doc.Chave)) codigo = null;
            LogoPreviaDoc = MontadorCupom.ComLogo(loja, doc.Chave) ? LogoCupom.ParaImpressao(loja.LogoCupom) : null;
            foreach (var item in ItensMostrarDoc) item.Recarregar();
            var largura = Math.Clamp(loja.LarguraCupom, ConfiguracaoService.LarguraMinima, ConfiguracaoService.LarguraMaxima);
            LinhasPreviaDoc = MontadorCupom.Estilizar(texto.TrimEnd('\n', ' '), loja).Select(l => LinhaDaPrevia(l, largura)).ToList();

            if (codigo is null) { CodigoPreviaImagem = null; LinhasPosCodigo = Array.Empty<IReadOnlyList<SegmentoPrevia>>(); return; }
            CodigoPreviaImagem = NexusLS.App.Impressao.ImpressoraWindows.CodigoDeBarras(codigo);
            CodigoPreviaAltura = MontadorCupom.AlturaDoCodigo(loja);
            var sob = new List<IReadOnlyList<SegmentoPrevia>>
            {
                new List<SegmentoPrevia> { new(MontadorCupom.LegendaDoCodigo(loja, codigo), System.Windows.FontWeights.Normal) }
            };
            if (MontadorCupom.AvisoSobBarras(loja, codigo) is { } aviso)
                foreach (var parte in Quebrar(aviso.ReplaceLineEndings("\n").Split('\n'), largura))
                    sob.Add(new List<SegmentoPrevia> { new(parte, System.Windows.FontWeights.Bold) });
            LinhasPosCodigo = sob;
        }
        catch (RegraDeNegocioException) { /* campo ainda incompleto: mantém a prévia anterior */ }
    }

    /// <summary>Quebra o texto por palavras para caber em <paramref name="largura"/> colunas (a prévia do aviso embaixo do código).</summary>
    private static IEnumerable<string> Quebrar(IEnumerable<string> paragrafos, int largura)
    {
        foreach (var paragrafo in paragrafos)
        {
            var atual = "";
            foreach (var palavra in paragrafo.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (atual.Length > 0 && atual.Length + 1 + palavra.Length > largura) { yield return atual; atual = palavra; }
                else atual = atual.Length == 0 ? palavra : atual + " " + palavra;
            }
            if (atual.Length > 0) yield return atual;
        }
    }

    [RelayCommand]
    private Task ImprimirTesteDocumentoAsync() => ExecutarAsync(async () =>
    {
        if (DocumentoSelecionado is not { } doc) return;
        await _cupons.ImprimirTesteDocumentoAsync(ConfigDoFormulario(), doc.Chave);
        VerificarImpressora();
        MostrarSucesso($"\"{doc.Nome}\" de exemplo enviado para a impressora.");
    });

    [RelayCommand]
    private void RestaurarDocumento()
    {
        if (DocumentoSelecionado is not { } doc) return;
        doc.Limpar();
        if (doc.EhGeral) Aparencia.LimparGeral();
        if (doc.EhVenda) Aparencia.LimparVenda();
        if (doc.TemAviso) { AvisoTroca = ""; AvisoTrocaLigado = true; }
        MostrarSucesso($"\"{doc.Nome}\" voltou ao padrão. Clique em Salvar para guardar.");
    }
}
