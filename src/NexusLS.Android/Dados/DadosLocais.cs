using System.Globalization;
using System.Text;

namespace NexusLS.Android.Dados;

public sealed record ItemVendaMobile(string Nome, int Quantidade, decimal PrecoUnitario)
{
    public decimal Subtotal => Quantidade * PrecoUnitario;
}

public sealed record VendaMobile(
    int Id,
    string Cliente,
    string FormaPagamento,
    string Hora,
    string Origem,
    DateTime DataHora,
    List<ItemVendaMobile> Itens,
    decimal Desconto = 0m,
    decimal Acrescimo = 0m,
    int Parcelas = 1,
    string? TelefoneCliente = null)
{
    public decimal Subtotal => Itens.Sum(i => i.Subtotal);
    public decimal Total => Math.Max(0m, Subtotal - Desconto + Acrescimo);
}

public sealed record ClienteMobile(
    string Id,
    string Nome,
    string Telefone,
    string Documento,
    bool AtacadoPadrao,
    decimal LimiteCredito,
    decimal SaldoDevedor);

public sealed record ProdutoMobile(
    string Referencia,
    string CodigoBarras,
    string Nome,
    string Categoria,
    decimal PrecoVenda,
    decimal PrecoCusto,
    int EstoqueMinimo,
    int Vendas30Dias,
    Dictionary<string, int> Grade,
    string Id = "",
    decimal PrecoAtacado = 0m,
    bool VenderSemBaixa = false)
{
    public int EstoqueTotal => Grade.Values.Sum();

    public decimal PrecoPara(bool atacado) => atacado && PrecoAtacado > 0m ? PrecoAtacado : PrecoVenda;

    public decimal MargemPercentual => PrecoVenda > 0 ? ((PrecoVenda - PrecoCusto) / PrecoVenda) * 100m : 0m;

    public (string Situacao, string TipoCor, bool PrecisaAtencao) ObterSituacao()
    {
        var total = EstoqueTotal;
        if (total <= 0) return ("Esgotado", "perigo", true);
        if (total < EstoqueMinimo) return ("Acabando", "aviso", true);
        var zerados = Grade.Where(kv => kv.Value <= 0).Select(kv => kv.Key).ToList();
        if (zerados.Count > 0) return ($"Sem {string.Join(", ", zerados)}", "aviso", true);
        return ("Ok", "ok", false);
    }
}

public sealed record BarraGrafico(string Dia, decimal Valor, bool Pico = false);

public sealed class PeriodoResumo
{
    public required string Chave { get; init; }
    public required string Rotulo { get; init; }
    public decimal Faturamento { get; set; }
    public decimal PeriodoAnterior { get; set; }
    public int Pecas { get; set; }
    public int QuantidadeVendas { get; set; }
    public decimal SaldoCaixa { get; set; }
    public decimal TotalGrafico { get; set; }
    public required List<BarraGrafico> Barras { get; init; }
}

public sealed record RelatorioMobile(
    string Id,
    string Titulo,
    string Subtitulo,
    Func<List<(string Rotulo, string Valor)>> GerarLinhas,
    Func<string> ObterTotal);

/// <summary>
/// Repositório em memória do Nexus Mobile.
/// Começa zerado (sem dados fictícios) e é preenchido 100% pelos dados reais lidos do Firebase do ERP PDV Life.
/// </summary>
public static class DadosLocais
{
    public const string NomeLoja = "Life Surf";
    public static readonly CultureInfo CulturaBr = new("pt-BR");

    public static bool UsandoDadosReais { get; private set; }
    public static DateTime? UltimaSincronizacao { get; private set; }

    public static event Action? DadosAlterados;

    private static List<BarraGrafico> CriarBarrasZeradas()
    {
        var ini7 = DateTime.Today.AddDays(-6);
        return Enumerable.Range(0, 7).Select(i =>
        {
            var dia = ini7.AddDays(i);
            var rotulo = i == 6 ? "hoje" : dia.ToString("ddd", CulturaBr).TrimEnd('.');
            return new BarraGrafico(rotulo, 0m, i == 6);
        }).ToList();
    }

    public static Dictionary<string, PeriodoResumo> Periodos { get; } = new()
    {
        ["hoje"] = new PeriodoResumo { Chave = "hoje", Rotulo = "Vendas de hoje", Barras = CriarBarrasZeradas() },
        ["semana"] = new PeriodoResumo { Chave = "semana", Rotulo = "Vendas dos últimos 7 dias", Barras = CriarBarrasZeradas() },
        ["mes"] = new PeriodoResumo { Chave = "mes", Rotulo = "Vendas deste mês", Barras = CriarBarrasZeradas() }
    };

    public static List<VendaMobile> Vendas { get; } = [];

    public static List<ProdutoMobile> Produtos { get; } = [];

    public static List<ClienteMobile> Clientes { get; } = [];

    public static List<RelatorioMobile> Relatorios { get; } =
    [
        new("vendas-dia", "Resumo de vendas do dia", "Totais por forma de pagamento e ticket médio",
            () =>
            {
                var hoje = Vendas.Where(v => v.DataHora.Date == DateTime.Today).ToList();
                if (hoje.Count == 0) return [("Nenhuma venda hoje", "R$ 0,00")];
                return hoje
                    .GroupBy(v => v.FormaPagamento)
                    .Select(g => (g.Key, FormatarMoeda(g.Sum(x => x.Total))))
                    .ToList();
            },
            () => FormatarMoeda(Periodos["hoje"].Faturamento)),
        new("caixa", "Fechamento de caixa", "Entradas do dia por vendas registradas",
            () =>
            [
                ("Vendas hoje", $"{Periodos["hoje"].QuantidadeVendas} venda(s)"),
                ("Peças vendidas", $"{Periodos["hoje"].Pecas} un."),
                ("Entradas de vendas", FormatarMoeda(Periodos["hoje"].Faturamento))
            ],
            () => FormatarMoeda(Periodos["hoje"].SaldoCaixa)),
        new("estoque", "Posição de estoque da loja", "Quantidade de peças, valor a custo e alertas",
            () =>
            {
                var pecas = Produtos.Sum(p => p.EstoqueTotal);
                var custo = Produtos.Sum(p => p.EstoqueTotal * p.PrecoCusto);
                var esg = Produtos.Count(p => p.EstoqueTotal <= 0);
                return
                [
                    ("Produtos ativos", $"{Produtos.Count} itens"),
                    ("Total de peças", $"{pecas} un."),
                    ("Produtos esgotados", $"{esg} item(ns)"),
                    ("Valor em estoque (a custo)", FormatarMoeda(custo))
                ];
            },
            () => $"{Produtos.Sum(p => p.EstoqueTotal)} peças")
    ];

    public static string FormatarMoeda(decimal valor) => "R$ " + valor.ToString("N2", CulturaBr);

    /// <summary>
    /// Mensagem padrão do Nexus para acompanhar o comprovante em PDF.
    /// Baseada em NexusLS.Core.Comunicacao.WhatsApp.MensagemComprovante.
    /// </summary>
    public static string MensagemComprovante(VendaMobile venda)
    {
        var primeiroNome = string.IsNullOrWhiteSpace(venda.Cliente) || venda.Cliente.Equals("Cliente balcão", StringComparison.OrdinalIgnoreCase)
            ? null
            : venda.Cliente.Trim().Split(' ')[0];

        var sb = new StringBuilder();
        sb.AppendLine(primeiroNome is null ? "Olá!" : $"Olá, {primeiroNome}!");
        sb.AppendLine($"Segue o comprovante da sua compra nº {venda.Id} na *{NomeLoja}*, em {venda.DataHora:dd/MM/yyyy}.");
        sb.AppendLine("Você comprou:");
        foreach (var item in venda.Itens)
            sb.AppendLine($"• {item.Quantidade}x {item.Nome} ({FormatarMoeda(item.Subtotal)})");
        sb.AppendLine($"Total: *{FormatarMoeda(venda.Total)}* ({venda.FormaPagamento})");
        sb.AppendLine();
        sb.Append("Obrigado pela preferência!");
        return sb.ToString();
    }

    public static string MensagemRelatorio(RelatorioMobile relatorio) =>
        $"Olá! Segue o relatório *{relatorio.Titulo}* da *{NomeLoja}* ({DateTime.Now:dd/MM/yyyy HH:mm}).";

    public static VendaMobile RegistrarVenda(string cliente, ProdutoMobile produto, string forma, string origem = "Celular", int quantidade = 1)
    {
        var novoId = Vendas.Count > 0 ? Vendas.Max(v => v.Id) + 1 : 1001;
        var agora = DateTime.Now;
        var venda = new VendaMobile(
            novoId,
            string.IsNullOrWhiteSpace(cliente) ? "Cliente balcão" : cliente.Trim(),
            forma,
            agora.ToString("HH:mm"),
            origem,
            agora,
            [new ItemVendaMobile(produto.Nome, quantidade, produto.PrecoVenda)]);

        Vendas.Insert(0, venda);
        RecalcularPeriodos();
        DadosAlterados?.Invoke();
        return venda;
    }

    public static VendaMobile RegistrarVendaCompleta(
        string cliente,
        List<ItemVendaMobile> itens,
        string forma,
        decimal desconto,
        decimal acrescimo,
        int parcelas,
        string? telefoneCliente,
        DateTime agora,
        string origem = "Celular")
    {
        var novoId = Vendas.Count > 0 ? Vendas.Max(v => v.Id) + 1 : 1001;
        var venda = new VendaMobile(
            novoId,
            string.IsNullOrWhiteSpace(cliente) ? "Consumidor Final" : cliente.Trim(),
            forma,
            agora.ToString("HH:mm"),
            origem,
            agora,
            itens,
            desconto,
            acrescimo,
            parcelas,
            telefoneCliente);

        Vendas.Insert(0, venda);
        RecalcularPeriodos();
        DadosAlterados?.Invoke();
        return venda;
    }

    /// <summary>Zera todos os dados em memória (usado ao desconectar).</summary>
    public static void LimparDados()
    {
        Produtos.Clear();
        Vendas.Clear();
        Clientes.Clear();
        UsandoDadosReais = false;
        UltimaSincronizacao = null;
        RecalcularPeriodos();
        DadosAlterados?.Invoke();
    }

    /// <summary>Substitui tudo pelos dados reais lidos do Firebase do ERP PDV Life (somente leitura).</summary>
    public static void AplicarDadosDoErp(List<ProdutoMobile> produtos, List<VendaMobile> vendas, List<ClienteMobile>? clientes = null)
    {
        Produtos.Clear();
        Produtos.AddRange(produtos);

        Vendas.Clear();
        Vendas.AddRange(vendas.OrderByDescending(v => v.DataHora));

        if (clientes is not null)
        {
            Clientes.Clear();
            Clientes.AddRange(clientes.OrderBy(c => c.Nome, StringComparer.OrdinalIgnoreCase));
        }

        RecalcularPeriodos();
        UsandoDadosReais = true;
        UltimaSincronizacao = DateTime.Now;
        DadosAlterados?.Invoke();
    }

    private static void RecalcularPeriodos()
    {
        var hoje = DateTime.Today;
        var ontem = hoje.AddDays(-1);
        var ini7 = hoje.AddDays(-6);
        var iniMes = new DateTime(hoje.Year, hoje.Month, 1);

        var vendasHoje = Vendas.Where(v => v.DataHora.Date == hoje).ToList();
        var vendasOntem = Vendas.Where(v => v.DataHora.Date == ontem).ToList();
        var vendas7 = Vendas.Where(v => v.DataHora.Date >= ini7).ToList();
        var vendasMes = Vendas.Where(v => v.DataHora.Date >= iniMes).ToList();

        var barras7 = Enumerable.Range(0, 7).Select(i =>
        {
            var dia = ini7.AddDays(i);
            var totDia = Vendas.Where(v => v.DataHora.Date == dia).Sum(v => v.Total);
            var rotulo = i == 6 ? "hoje" : dia.ToString("ddd", CulturaBr).TrimEnd('.');
            return new BarraGrafico(rotulo, totDia, i == 6);
        }).ToList();

        var pHoje = Periodos["hoje"];
        pHoje.Faturamento = vendasHoje.Sum(v => v.Total);
        pHoje.PeriodoAnterior = vendasOntem.Sum(v => v.Total);
        pHoje.QuantidadeVendas = vendasHoje.Count;
        pHoje.Pecas = vendasHoje.Sum(v => v.Itens.Sum(it => it.Quantidade));
        pHoje.SaldoCaixa = pHoje.Faturamento;
        pHoje.TotalGrafico = vendas7.Sum(v => v.Total);
        pHoje.Barras.Clear();
        pHoje.Barras.AddRange(barras7);

        var pSem = Periodos["semana"];
        pSem.Faturamento = vendas7.Sum(v => v.Total);
        pSem.PeriodoAnterior = 0m;
        pSem.QuantidadeVendas = vendas7.Count;
        pSem.Pecas = vendas7.Sum(v => v.Itens.Sum(it => it.Quantidade));
        pSem.SaldoCaixa = pSem.Faturamento;
        pSem.TotalGrafico = pSem.Faturamento;
        pSem.Barras.Clear();
        pSem.Barras.AddRange(barras7);

        var pMes = Periodos["mes"];
        pMes.Faturamento = vendasMes.Sum(v => v.Total);
        pMes.PeriodoAnterior = 0m;
        pMes.QuantidadeVendas = vendasMes.Count;
        pMes.Pecas = vendasMes.Sum(v => v.Itens.Sum(it => it.Quantidade));
        pMes.SaldoCaixa = pMes.Faturamento;
        pMes.TotalGrafico = pMes.Faturamento;
        pMes.Barras.Clear();
        pMes.Barras.AddRange(barras7);
    }
}
