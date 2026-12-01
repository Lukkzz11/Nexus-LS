using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

/// <summary>Um documento impresso na lista da página "Cupons impressos", com o que a loja ajustou nele.</summary>
public sealed partial class DocumentoCupomViewModel : ObservableObject
{
    public DocumentoCupomViewModel(string chave, string nome, string descricao, string tituloPadrao, int linhasPadrao,
        string? rodapePadrao = null, bool temAviso = false, bool ehVenda = false)
    {
        Chave = chave; Nome = nome; Descricao = descricao; TituloPadrao = tituloPadrao; LinhasPadrao = linhasPadrao;
        RodapePadrao = rodapePadrao; TemAviso = temAviso; EhVenda = ehVenda;
    }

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
    public bool PersonalizaTexto => !EhVenda;

    public string TituloRotulo => $"Título (padrão: {TituloPadrao})";
    public string RodapeRotulo => RodapePadrao is null
        ? "Mensagem no fim do documento (opcional)"
        : "Mensagem no fim (em branco = o texto padrão do Nexus)";
    public string LinhasRotulo => $"Linhas em branco no fim (padrão: {LinhasPadrao}, de 0 a 15)";

    [ObservableProperty] private string _titulo = "";
    [ObservableProperty] private string _topo = "";
    [ObservableProperty] private string _rodape = "";
    [ObservableProperty] private string _linhasFinais = "";

    public bool Alterado => Titulo.Trim().Length + Topo.Trim().Length + Rodape.Trim().Length + LinhasFinais.Trim().Length > 0;

    public void Limpar() { Titulo = ""; Topo = ""; Rodape = ""; LinhasFinais = ""; }
}

/// <summary>Página "Cupons impressos": ajustar os textos de cada documento que o Nexus imprime, com prévia.</summary>
public partial class ConfiguracoesViewModel
{
    public IReadOnlyList<DocumentoCupomViewModel> Documentos { get; } = new[]
    {
        new DocumentoCupomViewModel("venda", "Cupom de venda", "O cupom que sai a cada venda. Os modelos, o que aparece, a garantia e a assinatura ficam em Editar cupom de venda.",
            "CUPOM NÃO FISCAL", 1, temAviso: true, ehVenda: true),
        new DocumentoCupomViewModel(PersonalizacaoCupons.Presente, "Comprovante para presente", "Sai sem preços, para quem ganhou a peça poder trocar.",
            "*** PARA PRESENTE ***", 0, "PARA TROCAR, APRESENTE ESTE COMPROVANTE NA LOJA", temAviso: true),
        new DocumentoCupomViewModel(PersonalizacaoCupons.Troca, "Comprovante de troca", "Registra o que o cliente devolveu e o que levou.",
            "COMPROVANTE DE TROCA", 1),
        new DocumentoCupomViewModel(PersonalizacaoCupons.Vale, "Vale-troca", "O crédito que o cliente leva para usar depois.",
            "VALE-TROCA", 1, "Apresente este vale no caixa. Vale como pagamento, no todo ou em parte. Não é trocado por dinheiro."),
        new DocumentoCupomViewModel(PersonalizacaoCupons.Defeito, "Etiqueta de peça com defeito", "Vai presa na peça que voltou com defeito.",
            "*** PEÇA COM DEFEITO ***", 0),
        new DocumentoCupomViewModel(PersonalizacaoCupons.Separacao, "Lista de separação", "Para a expedição conferir cada item do pedido.",
            "LISTA DE SEPARAÇÃO", 1)
    };

    [ObservableProperty] private DocumentoCupomViewModel? _documentoSelecionado;
    [ObservableProperty] private bool _avisoTrocaLigado = true;
    [ObservableProperty] private string _avisoTroca = "";
    [ObservableProperty] private IReadOnlyList<IReadOnlyList<SegmentoPrevia>> _linhasPreviaDoc = Array.Empty<IReadOnlyList<SegmentoPrevia>>();

    public string AvisoTrocaPadrao => "Em branco = " + MontadorCupom.AvisoDeTroca;

    private void IniciarDocumentos()
    {
        foreach (var d in Documentos) d.PropertyChanged += DocumentoMudou;
        DocumentoSelecionado = Documentos[0];
    }

    private void DocumentoMudou(object? remetente, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DocumentoCupomViewModel.Titulo) or nameof(DocumentoCupomViewModel.Topo)
            or nameof(DocumentoCupomViewModel.Rodape) or nameof(DocumentoCupomViewModel.LinhasFinais))
            AtualizarPreviaDocumento();
    }

    partial void OnDocumentoSelecionadoChanged(DocumentoCupomViewModel? value) => AtualizarPreviaDocumento();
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
        }
        AtualizarPreviaDocumento();
    }

    /// <summary>O que vai para o banco: só o que difere do padrão (vazio se nada foi mudado).</summary>
    private string MontarJsonDosDocumentos()
    {
        var p = new PersonalizacaoCupons { AvisoTrocaLigado = AvisoTrocaLigado, AvisoTroca = AvisoTroca.Trim() };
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
                Titulo = Vazio(d.Titulo), Topo = Vazio(d.Topo), Rodape = Vazio(d.Rodape), LinhasFinais = linhas
            };
        }
        return p.Gravar();
    }

    private void AtualizarPreviaDocumento()
    {
        if (DocumentoSelecionado is not { } doc) return;
        try
        {
            var loja = ConfigDoFormulario();
            var texto = doc.Chave switch
            {
                PersonalizacaoCupons.Presente => MontadorCupom.MontarPresente(MontadorCupom.VendaDeExemplo(), loja)
                    + MontadorCupom.BlocoDoCodigo(loja, "TROCA123"),
                PersonalizacaoCupons.Troca => MontadorCupom.MontarComprovanteTroca(MontadorCupom.TrocaDeExemplo(), null, "Consumidor Final", loja),
                PersonalizacaoCupons.Vale => MontadorCupom.ValeDeExemplo() is var (vale, itens)
                    ? MontadorCupom.MontarValeTroca(vale, itens, loja) + MontadorCupom.BlocoDoCodigo(loja, vale.Codigo) : "",
                PersonalizacaoCupons.Defeito => MontadorCupom.MontarDefeito(MontadorCupom.DefeitoDeExemplo(), loja)
                    + MontadorCupom.BlocoDoCodigo(loja, "DEF7"),
                PersonalizacaoCupons.Separacao => MontadorCupom.MontarListaSeparacao(MontadorCupom.PedidoDeExemplo(), loja),
                _ => MontadorCupom.Montar(VendaDePrevia(), loja) + "\n" + MontadorCupom.BlocoDoCodigo(loja, "TROCA123")
            };
            var largura = Math.Clamp(loja.LarguraCupom, ConfiguracaoService.LarguraMinima, ConfiguracaoService.LarguraMaxima);
            LinhasPreviaDoc = MontadorCupom.Estilizar(texto).Select(l => LinhaDaPrevia(l, largura)).ToList();
        }
        catch (RegraDeNegocioException) { /* campo ainda incompleto: mantém a prévia anterior */ }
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
        if (doc.TemAviso) { AvisoTroca = ""; AvisoTrocaLigado = true; }
        MostrarSucesso($"\"{doc.Nome}\" voltou ao padrão. Clique em Salvar para guardar.");
    }
}
