using System.Globalization;
using System.Text;

namespace NexusLS.Android.Dados;

/// <param name="SubtotalGravado">Subtotal que a venda gravou (preço editado): manda mais que quantidade × preço.</param>
/// <param name="ProdutoId">Id do produto no Firebase (para cancelar devolvendo o estoque ao produto certo).</param>
public sealed record ItemVendaMobile(string Nome, int Quantidade, decimal PrecoUnitario, decimal? SubtotalGravado = null, string? ProdutoId = null, string? Tamanho = null)
{
    public decimal Subtotal => SubtotalGravado ?? Quantidade * PrecoUnitario;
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
    string? TelefoneCliente = null,
    string? DocId = null,
    decimal? TotalGravado = null)
{
    public decimal Subtotal => Itens.Sum(i => i.Subtotal);
    /// <summary>O total que a venda gravou (com acréscimo do crédito); sem ele, soma itens − desconto + acréscimo.</summary>
    public decimal Total => TotalGravado ?? Math.Max(0m, Subtotal - Desconto + Acrescimo);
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
    bool VenderSemBaixa = false,
    string? VersaoServidor = null) // updateTime do documento no Firestore quando foi lido (confere se o estoque mudou antes de vender)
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
        new("resumo-do-dia", "Resumo do dia", "Vendas de hoje por forma de pagamento, peças e ticket médio",
            () =>
            {
                var hoje = Vendas.Where(v => v.DataHora.Date == DateTime.Today).ToList();
                var linhas = new List<(string, string)>
                {
                    ("Vendas hoje", $"{Periodos["hoje"].QuantidadeVendas} venda(s)"),
                    ("Peças vendidas", $"{Periodos["hoje"].Pecas} un."),
                    ("Ticket médio", Periodos["hoje"].QuantidadeVendas > 0 ? FormatarMoeda(Periodos["hoje"].Faturamento / Periodos["hoje"].QuantidadeVendas) : "R$ 0,00")
                };
                if (hoje.Count == 0) linhas.Add(("Nenhuma venda hoje", "R$ 0,00"));
                else linhas.AddRange(hoje.GroupBy(v => v.FormaPagamento).Select(g => ($"Forma · {g.Key}", FormatarMoeda(g.Sum(x => x.Total)))));
                return linhas;
            },
            () => FormatarMoeda(Periodos["hoje"].Faturamento)),

        new("vendas-do-periodo", "Vendas do período (30 dias)", "Extrato das vendas recentes com totais por forma",
            () =>
            {
                var mes = Vendas.Where(v => v.DataHora.Date >= DateTime.Today.AddDays(-29)).Take(25).ToList();
                if (mes.Count == 0) return [("Nenhuma venda nos últimos 30 dias", "R$ 0,00")];
                return mes.Select(v => ($"#{v.Id} · {v.DataHora:dd/MM} · {v.Cliente} ({v.FormaPagamento})", FormatarMoeda(v.Total))).ToList();
            },
            () => FormatarMoeda(Periodos["mes"].Faturamento)),

        new("posicao-de-estoque", "Posição de estoque", "Peças ativas, valor a custo, valor de venda e alertas",
            () =>
            {
                var pecas = Produtos.Sum(p => p.EstoqueTotal);
                var custo = Produtos.Sum(p => p.EstoqueTotal * p.PrecoCusto);
                var venda = Produtos.Sum(p => p.EstoqueTotal * p.PrecoVenda);
                var esg = Produtos.Count(p => p.EstoqueTotal <= 0);
                var baixo = Produtos.Count(p => p.EstoqueTotal > 0 && p.EstoqueTotal < p.EstoqueMinimo);
                return
                [
                    ("Produtos ativos", $"{Produtos.Count} itens"),
                    ("Total de peças", $"{pecas} un."),
                    ("Produtos esgotados", $"{esg} item(ns)"),
                    ("Produtos acabando", $"{baixo} item(ns)"),
                    ("Valor em estoque (a custo)", FormatarMoeda(custo)),
                    ("Potencial de venda (varejo)", FormatarMoeda(venda))
                ];
            },
            () => $"{Produtos.Sum(p => p.EstoqueTotal)} peças"),

        new("lista-de-reposicao", "Lista de reposição", "Itens esgotados ou abaixo do mínimo para repor na loja",
            () =>
            {
                var repor = Produtos.Where(p => p.EstoqueTotal < Math.Max(1, p.EstoqueMinimo)).OrderBy(p => p.EstoqueTotal).Take(30).ToList();
                if (repor.Count == 0) return [("Estoque em dia — nenhum item abaixo do mínimo", "OK")];
                return repor.Select(p => ($"{p.Referencia} · {p.Nome}", $"{p.EstoqueTotal} / mín. {p.EstoqueMinimo}")).ToList();
            },
            () => $"{Produtos.Count(p => p.EstoqueTotal < Math.Max(1, p.EstoqueMinimo))} itens"),

        new("folha-de-inventario", "Folha de inventário", "Lista de produtos e grade para conferência física",
            () =>
            {
                if (Produtos.Count == 0) return [("Nenhum produto carregado", "0 un.")];
                return Produtos.OrderBy(p => p.Nome).Take(35).Select(p =>
                    ($"{p.Referencia} · {p.Nome}", $"Sistema: {p.EstoqueTotal} un. | Contado: ____")).ToList();
            },
            () => $"{Produtos.Count} produtos"),

        new("cliente-ficha", "Ficha de clientes", "Cadastro de clientes sincronizados com telefone e limite",
            () =>
            {
                if (Clientes.Count == 0) return [("Nenhum cliente carregado do Firebase", "0")];
                return Clientes.OrderBy(c => c.Nome).Take(30).Select(c =>
                    ($"{c.Nome}{(string.IsNullOrWhiteSpace(c.Telefone) ? "" : $" · {c.Telefone}")}",
                     c.LimiteCredito > 0 ? $"Lim. {FormatarMoeda(c.LimiteCredito)}" : "Sem limite")).ToList();
            },
            () => $"{Clientes.Count} clientes"),

        new("cliente-extrato", "Extrato de clientes a prazo", "Clientes com saldo devedor aberto no crediário",
            () =>
            {
                var devedores = Clientes.Where(c => c.SaldoDevedor > 0m).OrderByDescending(c => c.SaldoDevedor).ToList();
                if (devedores.Count == 0) return [("Nenhum cliente com saldo em aberto", "R$ 0,00")];
                return devedores.Select(c => ($"{c.Nome}{(string.IsNullOrWhiteSpace(c.Telefone) ? "" : $" · {c.Telefone}")}", FormatarMoeda(c.SaldoDevedor))).ToList();
            },
            () => FormatarMoeda(Clientes.Sum(c => c.SaldoDevedor))),

        new("cliente-lembrete", "Lembrete de pagamento (com Pix)", "Resumo de cobrança com chave Pix da loja para enviar ao cliente",
            () =>
            {
                var devedores = Clientes.Where(c => c.SaldoDevedor > 0m).OrderByDescending(c => c.SaldoDevedor).Take(15).ToList();
                var linhas = new List<(string, string)>
                {
                    ("Chave Pix da loja", string.IsNullOrWhiteSpace(AjustesApp.ChavePix) ? "Não cadastrada" : AjustesApp.ChavePix),
                    ("Favorecido", NomeLoja)
                };
                if (devedores.Count == 0) linhas.Add(("Nenhuma pendência em aberto", "R$ 0,00"));
                else linhas.AddRange(devedores.Select(c => ($"Lembrete · {c.Nome}", FormatarMoeda(c.SaldoDevedor))));
                return linhas;
            },
            () => FormatarMoeda(Clientes.Sum(c => c.SaldoDevedor))),

        new("funcionario-ficha", "Ficha do operador", "Identificação do operador ativo neste aparelho",
            () =>
            [
                ("Operador ativo", AjustesApp.Operador),
                ("Loja / Unidade", $"{NomeLoja} · Matriz"),
                ("Conta ERP", NuvemDaLoja.Email ?? "Não conectado"),
                ("Última sincronização", UltimaSincronizacao?.ToString("dd/MM/yyyy HH:mm") ?? "—")
            ],
            () => AjustesApp.Operador),

        new("funcionario-recibo", "Recibo simples (operador)", "Modelo pronto de recibo de pagamento/adiantamento",
            () =>
            [
                ("Beneficiário", AjustesApp.Operador),
                ("Empresa pagadora", NomeLoja),
                ("Data de emissão", DateTime.Now.ToString("dd/MM/yyyy")),
                ("Referente a", "Comissão / Pagamento / Adiantamento"),
                ("Assinatura", "________________________________")
            ],
            () => DateTime.Now.ToString("dd/MM/yyyy")),

        new("funcionario-desempenho", "Desempenho de vendas (Celular x PC)", "Comparativo de vendas registradas pelo celular e pelo PC",
            () =>
            {
                var porOrigem = Vendas.GroupBy(v => v.Origem).OrderByDescending(g => g.Sum(x => x.Total)).ToList();
                if (porOrigem.Count == 0) return [("Nenhuma venda registrada no período", "R$ 0,00")];
                return porOrigem.Select(g => ($"{g.Key} · {g.Count()} venda(s)", FormatarMoeda(g.Sum(x => x.Total)))).ToList();
            },
            () => FormatarMoeda(Vendas.Sum(v => v.Total)))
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
        string? docId = null,
        string origem = "Celular")
    {
        // Mesmo número que a venda terá quando voltar do Firebase (senão o "#" muda depois da sincronização).
        var novoId = !string.IsNullOrWhiteSpace(docId) ? Servicos.LeitorErpFirebase.IdDaVenda(docId)
            : Vendas.Count > 0 ? Vendas.Max(v => v.Id) + 1 : 1001;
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
            telefoneCliente,
            docId);

        Vendas.Insert(0, venda);
        RecalcularPeriodos();
        DadosAlterados?.Invoke();
        return venda;
    }

    public static void RemoverVendaLocal(VendaMobile venda)
    {
        if (Vendas.Remove(venda))
        {
            RecalcularPeriodos();
            DadosAlterados?.Invoke();
        }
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
