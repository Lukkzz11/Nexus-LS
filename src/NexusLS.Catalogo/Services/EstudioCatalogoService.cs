using System.IO;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusLS.Catalogo.Models;
using NexusLS.Core.Data;
using NexusLS.Core.Services;
using NexusLS.Core.Vitrine;

namespace NexusLS.Catalogo.Services;

/// <summary>
/// Persiste o estado completo do Nexus Catálogo em %LOCALAPPDATA%\NexusLS\catalogo-estudio.json,
/// lê produtos reais e dados da loja do banco local do Nexus LS (nexus.db) e mantém os ajustes por
/// produto sincronizados em catalogo-produtos.json.
/// </summary>
public sealed class EstudioCatalogoService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly string _caminhoEstado;
    private readonly AjustesProdutoStore _ajustesStore;

    public EstudioCatalogoService(string? caminhoEstado = null, AjustesProdutoStore? ajustesStore = null)
    {
        _caminhoEstado = caminhoEstado ?? Path.Combine(PastasDoUsuario.LocalAppData, "NexusLS", "catalogo-estudio.json");
        _ajustesStore = ajustesStore ?? new AjustesProdutoStore(AjustesProdutoStore.CaminhoPadrao());
    }

    public static IReadOnlyList<ModeloVisualPreset> ModelosPadrao { get; } = new[]
    {
        new ModeloVisualPreset
        {
            Id = "clean", Nome = "Estúdio Claro", Descricao = "Fundo limpo, destaque azul e leitura rápida",
            Cores = new CoresVitrine { Fundo = "#F8FAFC", Cartao = "#FFFFFF", Titulo = "#0F172A", Texto = "#475569", Destaque = "#0067B8", Botao = "#0067B8", Promo = "#DC2626" },
            Raio = 8, ColunasPc = 4, Espacamento = 14, Fonte = "Segoe UI"
        },
        new ModeloVisualPreset
        {
            Id = "boutique", Nome = "Boutique Areia", Descricao = "Tons quentes e sofisticados para moda",
            Cores = new CoresVitrine { Fundo = "#FAF7F2", Cartao = "#FFFFFF", Titulo = "#1C1917", Texto = "#57534E", Destaque = "#9A3412", Botao = "#1C1917", Promo = "#B91C1C" },
            Raio = 12, ColunasPc = 3, Espacamento = 18, Fonte = "Georgia"
        },
        new ModeloVisualPreset
        {
            Id = "urbano", Nome = "Noite Urbana", Descricao = "Vitrine escura de alto contraste para streetwear",
            Cores = new CoresVitrine { Fundo = "#0F172A", Cartao = "#1E293B", Titulo = "#F8FAFC", Texto = "#CBD5E1", Destaque = "#38BDF8", Botao = "#0284C7", Promo = "#F97316" },
            Raio = 6, ColunasPc = 4, Espacamento = 12, Fonte = "Segoe UI"
        },
        new ModeloVisualPreset
        {
            Id = "praia", Nome = "Surf & Sol", Descricao = "Leve, vibrante e direto para moda praia",
            Cores = new CoresVitrine { Fundo = "#F0F9FF", Cartao = "#FFFFFF", Titulo = "#0C4A6E", Texto = "#334155", Destaque = "#0284C7", Botao = "#0369A1", Promo = "#E11D48" },
            Raio = 10, ColunasPc = 4, Espacamento = 14, Fonte = "Segoe UI"
        }
    };

    public EstadoEstudioPersistido CarregarEstado()
    {
        try
        {
            if (File.Exists(_caminhoEstado))
            {
                var lido = JsonSerializer.Deserialize<EstadoEstudioPersistido>(File.ReadAllText(_caminhoEstado));
                if (lido is not null)
                {
                    GarantirPadroes(lido);
                    return lido;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Se o arquivo estiver corrompido, inicia limpo com padrões.
        }

        var novo = CriarEstadoPadrao();
        GarantirPadroes(novo);
        return novo;
    }

    public void SalvarEstado(EstadoEstudioPersistido estado)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_caminhoEstado)!);
        var tmp = _caminhoEstado + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(estado, JsonOpts));
        File.Move(tmp, _caminhoEstado, overwrite: true);
    }

    public void SalvarAjustesProdutos(IEnumerable<ProdutoCatalogoItem> produtos)
    {
        var mapa = new Dictionary<string, AjusteProdutoCatalogo>();
        foreach (var p in produtos)
        {
            if (string.IsNullOrWhiteSpace(p.GuidId)) continue;
            mapa[p.GuidId] = new AjusteProdutoCatalogo(
                p.Visivel,
                p.Destaque,
                (long)Math.Round(Math.Max(0m, p.PrecoPromocional) * 100m));
        }
        _ajustesStore.Salvar(mapa);
    }

    /// <summary>Lê os produtos ativos e os dados da loja diretamente do banco SQLite local do Nexus LS.</summary>
    public async Task<(List<ProdutoCatalogoItem> Produtos, bool BancoConectado, string? NomeLojaBanco, string? TelefoneBanco, string? EnderecoBanco)> CarregarDoBancoLocalAsync(
        Dictionary<string, string> selosPorProduto)
    {
        var ajustes = _ajustesStore.Carregar();
        var caminhoDb = CaminhoBanco.Padrao();
        if (!File.Exists(caminhoDb))
            return (ProdutosDemonstracao(), false, null, null, null);

        try
        {
            var opts = new DbContextOptionsBuilder<PdvDbContext>()
                .UseSqlite(CaminhoBanco.StringConexao(caminhoDb))
                .Options;
            var fabrica = new FabricaContexto(opts);

            await using var db = fabrica.CreateDbContext();
            var pastaFotos = FotoProdutoService.PastaPadrao();
            var entidades = await db.Produtos
                .AsNoTracking()
                .Include(p => p.Tamanhos)
                .Where(p => p.Ativo && !p.Sobra)
                .OrderBy(p => p.Nome)
                .ToListAsync();

            var cfgService = new ConfiguracaoService(fabrica);
            var dadosLoja = await cfgService.ObterAsync();

            var lista = new List<ProdutoCatalogoItem>(entidades.Count);
            foreach (var p in entidades)
            {
                var guid = p.Guid.ToString();
                ajustes.TryGetValue(guid, out var aj);
                selosPorProduto.TryGetValue(guid, out var selo);
                var fotoLocal = !string.IsNullOrWhiteSpace(p.FotoArquivo)
                    ? Path.Combine(pastaFotos, p.FotoArquivo)
                    : null;
                if (fotoLocal is not null && !File.Exists(fotoLocal)) fotoLocal = null;

                var tams = p.Tamanhos
                    .Where(t => !string.Equals(t.Tamanho, "Sem tamanho", StringComparison.OrdinalIgnoreCase) && t.Estoque > 0)
                    .Select(t => t.Tamanho)
                    .ToList();

                lista.Add(new ProdutoCatalogoItem
                {
                    GuidId = guid,
                    Nome = p.Nome,
                    Referencia = p.Referencia ?? p.CodigoInterno ?? "",
                    Categoria = string.IsNullOrWhiteSpace(p.Categoria) ? "Geral" : p.Categoria!,
                    PrecoVarejo = p.PrecoVendaCentavos / 100m,
                    PrecoAtacado = (p.PrecoAtacadoCentavos > 0 ? p.PrecoAtacadoCentavos : p.PrecoVendaCentavos) / 100m,
                    Estoque = p.EstoqueAtual,
                    TamanhosTexto = tams.Count > 0 ? string.Join(", ", tams) : "Único",
                    CaminhoFoto = fotoLocal ?? p.FotoUrl,
                    Visivel = aj?.Visivel ?? true,
                    Destaque = aj?.Destaque ?? false,
                    PrecoPromocional = (aj?.PromocaoCentavos ?? 0) / 100m,
                    Selo = selo ?? "",
                    Cliques = Math.Abs(guid.GetHashCode() % 95) + 5
                });
            }

            if (lista.Count == 0)
                return (ProdutosDemonstracao(), true, dadosLoja.NomeLoja, dadosLoja.Telefone, dadosLoja.Endereco);

            return (lista, true, dadosLoja.NomeLoja, dadosLoja.Telefone, dadosLoja.Endereco);
        }
        catch
        {
            return (ProdutosDemonstracao(), false, null, null, null);
        }
    }

    private static EstadoEstudioPersistido CriarEstadoPadrao() => new()
    {
        Campanhas = new List<CampanhaCatalogo>
        {
            new() { Nome = "Liquida Verão 2026", Slug = "verao-2026", Ativa = true, DescontoPercentual = 15, Categoria = "Camisetas", Periodo = "05/12/2026 → 20/12/2026", Selo = "-15% Verão", Visitas = 412 },
            new() { Nome = "Semana do Atacado", Slug = "atacado-vip", Ativa = false, DescontoPercentual = 10, Categoria = "Todas", Periodo = "21/12/2026 → 30/12/2026", Selo = "Atacado VIP", Visitas = 0 }
        },
        Cupons = new List<CupomCatalogo>
        {
            new() { Codigo = "BEMVINDO10", Descricao = "10% OFF na 1ª compra", ValorMinimo = 150m, Ativo = true, Usos = 19 },
            new() { Codigo = "FRETEGRATIS", Descricao = "Frete grátis acima de R$ 299", ValorMinimo = 299m, Ativo = true, Usos = 34 },
            new() { Codigo = "ATACADO5", Descricao = "+5% extra em pedidos atacado", ValorMinimo = 600m, Ativo = false, Usos = 7 }
        },
        Pedidos = new List<PedidoCatalogo>
        {
            new()
            {
                Codigo = "PED-408", Cliente = "Mariana Costa", WhatsApp = "(85) 99741-2201", Tipo = "Varejo",
                Status = "Novo", RecebidoEm = "Há 12 min", Cupom = "BEMVINDO10",
                Itens = new()
                {
                    new() { Nome = "Camiseta Onda Oversized", Tamanho = "M", Quantidade = 1, PrecoUnitario = 74.90m },
                    new() { Nome = "Bermuda Água Maré", Tamanho = "40", Quantidade = 1, PrecoUnitario = 139.90m }
                }
            },
            new()
            {
                Codigo = "PED-407", Cliente = "Boutique Maré Alta (Lojista)", WhatsApp = "(85) 98830-9912", Tipo = "Atacado",
                Status = "Em separação", RecebidoEm = "Há 48 min", Cupom = "—",
                Itens = new()
                {
                    new() { Nome = "Camiseta Onda Oversized", Tamanho = "P/M/G", Quantidade = 6, PrecoUnitario = 59.90m },
                    new() { Nome = "Boné Trucker Costa", Tamanho = "Único", Quantidade = 4, PrecoUnitario = 44.90m }
                }
            }
        },
        Snapshots = new List<SnapshotVitrine>
        {
            new() { Nome = "Vitrine Verão (publicada)", CriadoEm = DateTime.Now.ToString("dd/MM HH:mm"), ModeloId = "clean", Cores = ModelosPadrao[0].Cores.Clonar() },
            new() { Nome = "Black Friday", CriadoEm = "28/11 19:10", ModeloId = "urbano", Cores = ModelosPadrao[2].Cores.Clonar() }
        },
        HistoricoPublicacoes = new List<RegistroPublicacao>
        {
            new() { DataHora = DateTime.Now.AddHours(-2).ToString("dd/MM/yyyy HH:mm"), Status = "Sucesso", Resumo = "Vitrine v2 e produtos publicados." }
        }
    };

    private static void GarantirPadroes(EstadoEstudioPersistido e)
    {
        if (e.Blocos.Count == 0)
        {
            e.Blocos = new List<BlocoVitrine>
            {
                new() { Id = "anuncio", Nome = "Faixa de aviso e cupom", Visivel = true },
                new() { Id = "cabecalho", Nome = "Cabeçalho da loja", Visivel = true },
                new() { Id = "banner", Nome = "Banner principal", Visivel = true },
                new() { Id = "beneficios", Nome = "Faixa de benefícios (Pix, Envio, Troca)", Visivel = true },
                new() { Id = "categorias", Nome = "Atalhos de categorias", Visivel = true },
                new() { Id = "vitrine", Nome = "Grade de produtos", Visivel = true },
                new() { Id = "rodape", Nome = "Rodapé e contatos", Visivel = true }
            };
        }
    }

    private static List<ProdutoCatalogoItem> ProdutosDemonstracao() => new()
    {
        new() { GuidId = "demo-1", Nome = "Camiseta Onda Oversized", Referencia = "CAM-101", Categoria = "Camisetas", PrecoVarejo = 89.90m, PrecoAtacado = 59.90m, PrecoPromocional = 74.90m, Estoque = 18, TamanhosTexto = "P, M, G, GG", Visivel = true, Destaque = true, Selo = "Mais vendido", Cliques = 94 },
        new() { GuidId = "demo-2", Nome = "Bermuda Água Maré", Referencia = "BER-204", Categoria = "Bermudas", PrecoVarejo = 139.90m, PrecoAtacado = 94.90m, Estoque = 11, TamanhosTexto = "38, 40, 42, 44", Visivel = true, Destaque = true, Selo = "Novo", Cliques = 68 },
        new() { GuidId = "demo-3", Nome = "Boné Trucker Costa", Referencia = "BON-032", Categoria = "Acessórios", PrecoVarejo = 69.90m, PrecoAtacado = 44.90m, PrecoPromocional = 54.90m, Estoque = 24, TamanhosTexto = "Único", Visivel = true, Destaque = false, Cliques = 52 },
        new() { GuidId = "demo-4", Nome = "Moletom Brisa Canguru", Referencia = "MOL-310", Categoria = "Casacos", PrecoVarejo = 219.90m, PrecoAtacado = 149.90m, PrecoPromocional = 189.90m, Estoque = 5, TamanhosTexto = "M, G", Visivel = true, Destaque = true, Selo = "Últimas peças", Cliques = 47 },
        new() { GuidId = "demo-5", Nome = "Short Tactel Neon", Referencia = "SHO-219", Categoria = "Bermudas", PrecoVarejo = 99.90m, PrecoAtacado = 66.00m, Estoque = 0, TamanhosTexto = "P, M", Visivel = true, Destaque = false, Cliques = 11 }
    };
}
