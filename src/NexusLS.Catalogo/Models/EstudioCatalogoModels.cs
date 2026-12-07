using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace NexusLS.Catalogo.Models;

public sealed class ModeloVisualPreset
{
    public string Id { get; init; } = "";
    public string Nome { get; init; } = "";
    public string Descricao { get; init; } = "";
    public CoresVitrine Cores { get; init; } = new();
    public int Raio { get; init; } = 8;
    public int ColunasPc { get; init; } = 4;
    public int Espacamento { get; init; } = 14;
    public string Fonte { get; init; } = "Segoe UI";
}

public partial class CoresVitrine : ObservableObject
{
    [ObservableProperty] private string _fundo = "#F8FAFC";
    [ObservableProperty] private string _cartao = "#FFFFFF";
    [ObservableProperty] private string _titulo = "#0F172A";
    [ObservableProperty] private string _texto = "#475569";
    [ObservableProperty] private string _destaque = "#0067B8";
    [ObservableProperty] private string _botao = "#0067B8";
    [ObservableProperty] private string _promo = "#DC2626";

    public CoresVitrine Clonar() => new()
    {
        Fundo = Fundo,
        Cartao = Cartao,
        Titulo = Titulo,
        Texto = Texto,
        Destaque = Destaque,
        Botao = Botao,
        Promo = Promo
    };
}

public partial class LayoutVitrine : ObservableObject
{
    [ObservableProperty] private int _colunasPc = 4;
    [ObservableProperty] private int _colunasCelular = 2;
    [ObservableProperty] private int _espacamento = 14;
    [ObservableProperty] private int _raio = 8;
    [ObservableProperty] private string _borda = "solida";
    [ObservableProperty] private string _precoPosicao = "abaixo";
    [ObservableProperty] private string _fonte = "Segoe UI";
    [ObservableProperty] private int _margem = 20;
}

public partial class BlocoVitrine : ObservableObject
{
    public string Id { get; set; } = "";
    public string Nome { get; set; } = "";
    [ObservableProperty] private bool _visivel = true;
}

public partial class IdentidadeLoja : ObservableObject
{
    [ObservableProperty] private string _nome = "Minha Loja";
    [ObservableProperty] private string _dominio = "catalogo.minhaloja.com.br";
    [ObservableProperty] private string _slug = "minhaloja";
    [ObservableProperty] private string _anuncio = "Frete grátis em pedidos acima de R$ 299 · Envio para todo o Brasil";
    [ObservableProperty] private string _tituloVitrine = "Nova Coleção";
    [ObservableProperty] private string _apresentacao = "Peças com estoque atualizado direto da nossa loja.";
    [ObservableProperty] private string _bannerTitulo = "Coleção Verão 2026";
    [ObservableProperty] private string _bannerSubtitulo = "Camisetas, bermudas e acessórios com envio imediato.";
    [ObservableProperty] private string _bannerCta = "Ver ofertas";
    [ObservableProperty] private string _whatsapp = "";
    [ObservableProperty] private string _telefone = "";
    [ObservableProperty] private string _instagram = "";
    [ObservableProperty] private string _endereco = "";
    [ObservableProperty] private string _rodape = "Atendimento de seg. a sáb., das 9h às 19h.";
    [ObservableProperty] private bool _mostrarWhatsapp = true;
}

public partial class FaixaAtacado : ObservableObject
{
    [ObservableProperty] private int _minPecas = 6;
    [ObservableProperty] private string _descricao = "Preço atacado";
}

public partial class ConfiguracaoAtacado : ObservableObject
{
    [ObservableProperty] private bool _ativo = true;
    [ObservableProperty] private bool _protegerComSenha = true;
    [ObservableProperty] private string _senhaLojista = "ATACADO2026";
    public ObservableCollection<FaixaAtacado> Faixas { get; set; } = new()
    {
        new FaixaAtacado { MinPecas = 6, Descricao = "Preço atacado" },
        new FaixaAtacado { MinPecas = 15, Descricao = "+5% extra no total" },
        new FaixaAtacado { MinPecas = 30, Descricao = "+10% extra no total" }
    };
}

public partial class ConfiguracaoPdf : ObservableObject
{
    [ObservableProperty] private string _formato = "A4";
    [ObservableProperty] private string _orientacao = "Retrato";
    [ObservableProperty] private int _colunas = 3;
    [ObservableProperty] private int _linhas = 3;
    [ObservableProperty] private string _tabela = "Varejo";
    [ObservableProperty] private bool _incluirCapa = true;
    [ObservableProperty] private bool _qrPorPagina = true;
}

public partial class CampanhaCatalogo : ObservableObject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    [ObservableProperty] private string _nome = "";
    [ObservableProperty] private string _slug = "";
    [ObservableProperty] private bool _ativa = true;
    [ObservableProperty] private int _descontoPercentual = 15;
    [ObservableProperty] private string _categoria = "Todas";
    [ObservableProperty] private string _periodo = "05/12/2026 → 20/12/2026";
    [ObservableProperty] private string _selo = "-15% Oferta";
    [ObservableProperty] private int _visitas;
}

public partial class CupomCatalogo : ObservableObject
{
    [ObservableProperty] private string _codigo = "";
    [ObservableProperty] private string _descricao = "";
    [ObservableProperty] private decimal _valorMinimo;
    [ObservableProperty] private bool _ativo = true;
    [ObservableProperty] private int _usos;
}

public sealed class ItemPedidoCatalogo
{
    public string Nome { get; set; } = "";
    public string Tamanho { get; set; } = "";
    public int Quantidade { get; set; }
    public decimal PrecoUnitario { get; set; }
    public decimal Subtotal => Quantidade * PrecoUnitario;
}

public partial class PedidoCatalogo : ObservableObject
{
    public string Codigo { get; set; } = "";
    public string Cliente { get; set; } = "";
    public string WhatsApp { get; set; } = "";
    public string Tipo { get; set; } = "Varejo";
    [ObservableProperty] private string _status = "Novo";
    public string RecebidoEm { get; set; } = "";
    public string Cupom { get; set; } = "—";
    public List<ItemPedidoCatalogo> Itens { get; set; } = new();
    public decimal Total => Itens.Sum(i => i.Subtotal);
}

public sealed class SnapshotVitrine
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Nome { get; set; } = "";
    public string CriadoEm { get; set; } = "";
    public string ModeloId { get; set; } = "clean";
    public CoresVitrine Cores { get; set; } = new();
}

public sealed class RegistroPublicacao
{
    public string DataHora { get; set; } = "";
    public string Status { get; set; } = "Sucesso";
    public string Resumo { get; set; } = "";
}

public partial class ProdutoCatalogoItem : ObservableObject
{
    public string GuidId { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Referencia { get; set; } = "";
    public string Categoria { get; set; } = "Sem categoria";
    public decimal PrecoVarejo { get; set; }
    public decimal PrecoAtacado { get; set; }
    public int Estoque { get; set; }
    public string TamanhosTexto { get; set; } = "";
    public string? CaminhoFoto { get; set; }
    public bool TemFoto => !string.IsNullOrWhiteSpace(CaminhoFoto);
    public int Cliques { get; set; }

    [ObservableProperty] private bool _selecionado;
    [ObservableProperty] private bool _visivel = true;
    [ObservableProperty] private bool _destaque;
    [ObservableProperty] private decimal _precoPromocional;
    [ObservableProperty] private string _selo = "";

    public decimal PrecoEfetivoVarejo => PrecoPromocional > 0 ? PrecoPromocional : PrecoVarejo;
    public bool TemPromocao => PrecoPromocional > 0 && PrecoPromocional < PrecoVarejo;

    partial void OnPrecoPromocionalChanged(decimal value)
    {
        OnPropertyChanged(nameof(PrecoEfetivoVarejo));
        OnPropertyChanged(nameof(TemPromocao));
    }
}

public partial class ConfiguracaoHospedagem : ObservableObject
{
    [ObservableProperty] private string _provedor = "Vercel";
    [ObservableProperty] private string _projetoVercel = "meu-catalogo-nexus";
    [ObservableProperty] private string _tokenVercel = "";
    [ObservableProperty] private string _siteIdNetlify = "";
    [ObservableProperty] private string _tokenNetlify = "";
    [ObservableProperty] private string _ultimaUrlPublicada = "";
    [ObservableProperty] private string _instrucaoDns = "";
}

public sealed class EstadoEstudioPersistido
{
    public string ModeloId { get; set; } = "clean";
    public bool OcultarZerados { get; set; } = true;
    public bool TemaEscuro { get; set; }
    public CoresVitrine Cores { get; set; } = new();
    public LayoutVitrine Layout { get; set; } = new();
    public IdentidadeLoja Loja { get; set; } = new();
    public ConfiguracaoHospedagem Hospedagem { get; set; } = new();
    public List<BlocoVitrine> Blocos { get; set; } = new();
    public ConfiguracaoAtacado Atacado { get; set; } = new();
    public ConfiguracaoPdf Pdf { get; set; } = new();
    public List<CampanhaCatalogo> Campanhas { get; set; } = new();
    public List<CupomCatalogo> Cupons { get; set; } = new();
    public List<PedidoCatalogo> Pedidos { get; set; } = new();
    public List<SnapshotVitrine> Snapshots { get; set; } = new();
    public List<RegistroPublicacao> HistoricoPublicacoes { get; set; } = new();
    public Dictionary<string, string> SelosPorProduto { get; set; } = new();
}
