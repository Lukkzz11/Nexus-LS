using System.Globalization;
using System.Text;
using NexusLS.App.ViewModels;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.App.Busca;

/// <summary>O tipo de um resultado: define o grupo, a cor e a sigla do quadradinho.</summary>
public enum TipoResultado { Produto, Cliente, Venda, Tela, Configuracao }

/// <summary>Um resultado da busca universal. <see cref="Abrir"/> leva até ele.</summary>
public sealed record ResultadoBusca(TipoResultado Tipo, string Titulo, string Detalhe, Action Abrir)
{
    public string Grupo => Tipo switch
    {
        TipoResultado.Produto => "Produtos",
        TipoResultado.Cliente => "Clientes",
        TipoResultado.Venda => "Vendas",
        TipoResultado.Tela => "Telas",
        _ => "Configurações",
    };

    public string Sigla => Tipo switch
    {
        TipoResultado.Produto => "Pr",
        TipoResultado.Cliente => "Cl",
        TipoResultado.Venda => "Ve",
        TipoResultado.Tela => "Te",
        _ => "Cf",
    };

    public string Cor => Tipo switch
    {
        TipoResultado.Produto => "#2563EB",
        TipoResultado.Cliente => "#0F766E",
        TipoResultado.Venda => "#7C3AED",
        TipoResultado.Tela => "#475569",
        _ => "#B45309",
    };
}

/// <summary>Uma tela ou página de configuração que a busca conhece, com palavras que também a acham.</summary>
public sealed record Destino(string Nome, string Detalhe, string[] Palavras, Action Abrir);

/// <summary>
/// 8.4 "Busca universal (Ctrl+K)": uma caixa que acha produto, cliente, venda, tela e configuração, agrupados.
/// As fontes vêm de fora (delegates), para a regra poder ser testada sem banco nem janelas.
/// </summary>
public sealed class BuscaUniversal
{
    public const int MaximoPorGrupo = 4;

    private readonly Func<string, Task<IReadOnlyList<Produto>>>? _produtos;
    private readonly Func<string, Task<IReadOnlyList<Cliente>>>? _clientes;
    private readonly Func<int, Task<Venda?>>? _venda;
    private readonly IReadOnlyList<Destino> _telas;
    private readonly IReadOnlyList<Destino> _configuracoes;
    private readonly Action<Produto>? _abrirProduto;
    private readonly Action<Cliente>? _abrirCliente;
    private readonly Action<Venda>? _abrirVenda;

    public BuscaUniversal(IReadOnlyList<Destino> telas, IReadOnlyList<Destino> configuracoes,
        Func<string, Task<IReadOnlyList<Produto>>>? produtos = null, Action<Produto>? abrirProduto = null,
        Func<string, Task<IReadOnlyList<Cliente>>>? clientes = null, Action<Cliente>? abrirCliente = null,
        Func<int, Task<Venda?>>? venda = null, Action<Venda>? abrirVenda = null)
    {
        _telas = telas;
        _configuracoes = configuracoes;
        _produtos = produtos;
        _abrirProduto = abrirProduto;
        _clientes = clientes;
        _abrirCliente = abrirCliente;
        _venda = venda;
        _abrirVenda = abrirVenda;
    }

    /// <summary>Tudo o que combina com o texto, na ordem dos grupos: produtos, clientes, vendas, telas, configurações.</summary>
    public async Task<IReadOnlyList<ResultadoBusca>> BuscarAsync(string? texto)
    {
        var t = (texto ?? "").Trim();
        if (t.Length < 2) return Array.Empty<ResultadoBusca>();
        var lista = new List<ResultadoBusca>();

        if (_produtos is not null)
            foreach (var p in (await _produtos(t)).Take(MaximoPorGrupo))
                lista.Add(new(TipoResultado.Produto, p.Nome, $"{p.EstoqueAtual} em estoque · {Dinheiro.Formatar(p.PrecoVendaCentavos)}",
                    () => _abrirProduto?.Invoke(p)));

        if (_clientes is not null)
            foreach (var c in (await _clientes(t)).Take(MaximoPorGrupo))
                lista.Add(new(TipoResultado.Cliente, c.Nome, string.IsNullOrWhiteSpace(c.Telefone) ? "cliente" : c.Telefone!,
                    () => _abrirCliente?.Invoke(c)));

        if (_venda is not null && NumeroDaVenda(t) is int numero && await _venda(numero) is { } v)
            lista.Add(new(TipoResultado.Venda, $"Venda nº {v.Id}" + (v.Cliente is { } cli ? $" · {cli.Nome}" : ""),
                $"{v.DataHora:dd/MM HH:mm} · {Dinheiro.Formatar(v.TotalCentavos)}" + (v.Cancelada ? " · cancelada" : ""),
                () => _abrirVenda?.Invoke(v)));

        lista.AddRange(Combinar(_telas, t).Select(d => new ResultadoBusca(TipoResultado.Tela, d.Nome, d.Detalhe, d.Abrir)));
        lista.AddRange(Combinar(_configuracoes, t).Select(d => new ResultadoBusca(TipoResultado.Configuracao, d.Nome, d.Detalhe, d.Abrir)));
        return lista;
    }

    /// <summary>"1284", "nº 1284", "#1284" ou "venda 1284" viram o número da venda.</summary>
    public static int? NumeroDaVenda(string texto)
    {
        var digitos = new string(texto.Where(char.IsDigit).ToArray());
        var resto = Normalizar(new string(texto.Where(c => !char.IsDigit(c)).ToArray())).Replace(" ", "");
        if (digitos.Length is 0 or > 9) return null;
        return resto is "" or "n" or "no" or "nº" or "n°" or "#" or "venda" or "vendan" or "vendano" ? int.Parse(digitos, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Destinos cujo nome ou alguma palavra começa com (ou contém) o texto; os que começam vêm primeiro.</summary>
    public static IEnumerable<Destino> Combinar(IEnumerable<Destino> destinos, string texto)
    {
        var t = Normalizar(texto);
        return destinos
            .Select(d => (d, nota: Nota(d, t)))
            .Where(x => x.nota > 0)
            .OrderByDescending(x => x.nota)
            .Take(MaximoPorGrupo)
            .Select(x => x.d);
    }

    private static int Nota(Destino d, string t)
    {
        var termos = new[] { d.Nome }.Concat(d.Palavras).Select(Normalizar).ToList();
        if (termos.Any(x => x.StartsWith(t, StringComparison.Ordinal) || x.Split(' ').Any(p => p.StartsWith(t, StringComparison.Ordinal)))) return 2;
        return termos.Any(x => x.Contains(t, StringComparison.Ordinal)) ? 1 : 0;
    }

    public static string Normalizar(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }

    /// <summary>As telas do menu com as palavras que o lojista usa para elas.</summary>
    public static IReadOnlyList<Destino> TelasDoMenu(Action<ItemMenu> ir) => new Destino[]
    {
        new("Início", "Indicadores e atalhos", new[] { "inicio", "painel", "home" }, () => ir(ItemMenu.Inicio)),
        new("PDV", "Vender · F1", new[] { "vender", "venda", "caixa registradora", "frente de caixa" }, () => ir(ItemMenu.Pdv)),
        new("Venda para cliente", "Vender a prazo para um cliente", new[] { "crediario", "a prazo", "fiado" }, () => ir(ItemMenu.VendaCliente)),
        new("Caixa", "Vendas do dia, abrir e fechar o caixa", new[] { "fechamento", "sangria", "suprimento", "gaveta", "vendas do dia" }, () => ir(ItemMenu.Caixa)),
        new("Trocas e devoluções", "Trocas e vale-troca", new[] { "troca", "devolucao", "vale-troca", "vale" }, () => ir(ItemMenu.Trocas)),
        new("Pedidos", "Encomendas e retiradas", new[] { "encomenda", "retirada", "pedido" }, () => ir(ItemMenu.Pedidos)),
        new("Orçamentos", "Orçamentos para clientes", new[] { "orcamento", "proposta" }, () => ir(ItemMenu.Orcamentos)),
        new("Mais vendidos", "Ranking de produtos", new[] { "ranking", "campeoes", "top" }, () => ir(ItemMenu.MaisVendidos)),
        new("Desempenho", "Vendas por período e vendedor", new[] { "metas", "vendedores", "grafico" }, () => ir(ItemMenu.Desempenho)),
        new("Estoque da loja", "Produtos, tamanhos e quantidades", new[] { "estoque", "produtos", "cadastro de produto" }, () => ir(ItemMenu.EstoqueDaLoja)),
        new("Resumo do estoque", "Valor do estoque e abaixo do mínimo", new[] { "minimo", "reposicao", "valor do estoque" }, () => ir(ItemMenu.ResumoEstoque)),
        new("Fábrica", "Ordens de produção", new[] { "producao", "costura", "ordem" }, () => ir(ItemMenu.Fabrica)),
        new("Etiquetas", "Imprimir etiquetas", new[] { "etiqueta", "codigo de barras", "imprimir etiqueta" }, () => ir(ItemMenu.Etiquetas)),
        new("Clientes", "Cadastro e crediário (Gestão)", new[] { "cliente", "cadastro de cliente" }, () => ir(ItemMenu.Clientes)),
        new("Financeiro", "Contas a pagar e receber (Gestão)", new[] { "contas", "pagar", "receber", "despesas" }, () => ir(ItemMenu.Financeiro)),
        new("Relatórios", "Relatórios da loja (Gestão)", new[] { "relatorio", "pdf" }, () => ir(ItemMenu.Relatorios)),
        new("Agenda", "Compromissos (Gestão)", new[] { "compromisso", "lembrete" }, () => ir(ItemMenu.Agenda)),
        new("Compras", "Compras de fornecedores (Gestão)", new[] { "compra", "nota de entrada" }, () => ir(ItemMenu.Compras)),
        new("Fornecedores", "Cadastro de fornecedores (Gestão)", new[] { "fornecedor" }, () => ir(ItemMenu.Fornecedores)),
        new("Funcionários", "Vendedores e permissões (Gestão)", new[] { "funcionario", "vendedor", "pin", "permissoes" }, () => ir(ItemMenu.Funcionarios)),
        new("Mensagens para clientes", "WhatsApp para clientes (Gestão)", new[] { "whatsapp", "mensagem", "aniversario" }, () => ir(ItemMenu.MensagensClientes)),
        new("Loja online", "Catálogo na internet (Gestão)", new[] { "catalogo", "site", "loja online" }, () => ir(ItemMenu.CatalogoOnline)),
    };

    /// <summary>As páginas das Configurações (chave da página, nome e palavras).</summary>
    public static IReadOnlyList<Destino> PaginasDeConfiguracao(Action<string> abrir) => new (string chave, string nome, string[] palavras)[]
    {
        ("loja", "Dados da loja", new[] { "nome da loja", "endereco", "cnpj", "logo" }),
        ("impressora", "Impressora", new[] { "cupom", "impressao", "termica" }),
        ("documentos", "Cupons impressos", new[] { "cupom", "garantia", "mensagem do cupom" }),
        ("aparencia", "Aparência", new[] { "tema", "escuro", "claro", "zoom", "tamanho" }),
        ("vendas", "Vendas", new[] { "tela de descanso", "desconto", "prazo de troca", "troca" }),
        ("parametros", "Parâmetros", new[] { "margem", "estoque minimo" }),
        ("caixa", "Caixa", new[] { "troco", "sangria maxima", "fundo de troco" }),
        ("crediario", "Crediário e clientes", new[] { "limite", "a prazo", "juros" }),
        ("comissoes", "Comissões", new[] { "comissao", "vendedor" }),
        ("estoque", "Estoque e produtos", new[] { "produto", "tamanhos", "grade" }),
        ("pagamentos", "Pagamentos (Pix)", new[] { "pix", "mercado pago", "chave pix" }),
        ("fiscal", "Fiscal", new[] { "nota fiscal", "nfce", "xml" }),
        ("seguranca", "Segurança", new[] { "pin", "senha", "gerente", "permissao" }),
        ("backup", "Backup e nuvem", new[] { "copia", "google drive", "nuvem" }),
        ("integracoes", "Integrações", new[] { "erp", "importar" }),
        ("comunicacao", "Comunicação", new[] { "whatsapp", "email" }),
        ("sistema", "Sistema e licença", new[] { "licenca", "versao", "atualizacao" }),
        ("atalhos", "Atalhos do teclado", new[] { "teclas", "atalho" }),
        ("avisos", "Notificações", new[] { "avisos", "alertas" }),
    }.Select(x => new Destino(x.nome, "Configurações", x.palavras, () => abrir(x.chave))).ToList();
}
