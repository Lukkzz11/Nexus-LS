using NexusLS.Core.Diagnostico;
using System.Globalization;
using System.Text;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>
/// Gera arquivos CSV que o Excel brasileiro abre direto: separador ponto e vírgula, números com vírgula
/// decimal (sem símbolo de moeda nem ponto de milhar), datas dd/MM/aaaa e acentos preservados (UTF-8 com BOM).
/// </summary>
public static class ExportadorCsv
{
    private const char Separador = ';';

    /// <summary>Uma linha por venda (inclusive as canceladas, marcadas na coluna "Situação").</summary>
    public static string Vendas(IEnumerable<Venda> vendas)
    {
        var csv = new StringBuilder();
        Linha(csv, "Nº", "Data", "Cliente", "Tabela", "Pagamento", "Parcelas", "Subtotal", "Desconto", "Acréscimo", "Total",
            "Recebido", "Troco", "Situação", "Operador", "Motivo do cancelamento");

        foreach (var v in vendas.OrderBy(v => v.DataHora).ThenBy(v => v.Id))
        {
            Linha(csv,
                v.Id.ToString(CultureInfo.InvariantCulture),
                Data(v.DataHora),
                v.Cliente?.Nome ?? "",
                v.TabelaPreco == TabelaPreco.Atacado ? "Atacado" : "Varejo",
                SelecaoPagamento.Resumo(v),
                v.Parcelas.ToString(CultureInfo.InvariantCulture),
                Valor(v.SubtotalCentavos),
                Valor(v.DescontoCentavos),
                Valor(v.AcrescimoCentavos),
                Valor(v.TotalCentavos),
                v.ValorRecebidoCentavos is long r ? Valor(r) : "",
                v.FormaPagamento == FormaPagamento.Dinheiro || v.Dividida ? Valor(v.TrocoCentavos) : "",
                v.Cancelada ? "Cancelada" : "Concluída",
                v.Operador ?? "",
                v.MotivoCancelamento ?? "");
        }
        return csv.ToString();
    }

    /// <summary>Desempenho: uma linha por item vendido no período (o que a tela de desempenho soma), já com o filtro aplicado.</summary>
    public static string Desempenho(IEnumerable<DesempenhoVendas.Linha> linhas)
    {
        var csv = new StringBuilder();
        Linha(csv, "Venda", "Data", "Produto", "Categoria", "Quantidade", "Valor", "Custo unitário", "Pagamento", "Operador", "Cliente");
        foreach (var l in linhas.OrderBy(l => l.Dia).ThenBy(l => l.VendaId))
            Linha(csv,
                l.VendaId.ToString(CultureInfo.InvariantCulture),
                Data(l.Dia),
                l.Nome,
                l.Categoria,
                l.Quantidade.ToString(CultureInfo.InvariantCulture),
                Valor(l.ValorCentavos),
                l.CustoUnitarioCentavos is long c ? Valor(c) : "",
                SelecaoPagamento.Nome(l.Forma),
                l.OperadorConfiavel ? l.Operador : "",
                l.Cliente);
        return csv.ToString();
    }

    /// <summary>
    /// Resumo completo de vendas: blocos "Seção;Item;Vendas;Peças;Valor;Variação (%)" um abaixo do outro; se houve pesquisa por
    /// referência/produto, ela vai no fim (por variação e uma linha por venda). Valores com vírgula, sem R$.
    /// </summary>
    public static string ResumoDeVendas(ResumoVendas.Completo r, ResumoVendas.ResultadoBusca? busca = null)
    {
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        string N(int n) => n.ToString(CultureInfo.InvariantCulture);
        string Pct(decimal? v) => v is decimal d ? Math.Round(d, 1, MidpointRounding.AwayFromZero).ToString("0.0", pt) : "";
        string Dia(DayOfWeek d) => pt.DateTimeFormat.GetDayName(d);
        var csv = new StringBuilder();
        Linha(csv, "Seção", "Item", "Vendas", "Peças", "Valor", "Variação (%)");
        Linha(csv, "Período", $"{r.Periodo.Inicio:dd/MM/yyyy} a {r.Periodo.Fim:dd/MM/yyyy}", "", "", "", "");
        Linha(csv, "Período anterior", $"{r.Anterior.Inicio:dd/MM/yyyy} a {r.Anterior.Fim:dd/MM/yyyy}", "", "", "", "");
        Linha(csv, "Resumo", "Total vendido", "", "", Valor(r.Total.Atual), Pct(r.Total.VariacaoPct));
        Linha(csv, "Resumo", "Número de vendas", N((int)r.Vendas.Atual), "", "", Pct(r.Vendas.VariacaoPct));
        Linha(csv, "Resumo", "Ticket médio", "", "", Valor(r.TicketMedio.Atual), Pct(r.TicketMedio.VariacaoPct));
        Linha(csv, "Resumo", "Peças vendidas", "", N((int)r.Pecas.Atual), "", Pct(r.Pecas.VariacaoPct));
        Linha(csv, "Resumo", "Descontos concedidos", "", "", Valor(r.DescontosCentavos), "");
        Linha(csv, "Resumo", "Acréscimos", "", "", Valor(r.AcrescimosCentavos), "");
        Linha(csv, "Resumo", "Total do período anterior", "", "", Valor(r.Total.Anterior), "");
        Linha(csv, "Canceladas (fora do total)", "Vendas canceladas", N(r.Canceladas), "", Valor(r.CanceladasCentavos), "");
        foreach (var f in r.PorForma) Linha(csv, "Forma de pagamento", SelecaoPagamento.Nome(f.Forma), N(f.Vendas), "", Valor(f.ValorCentavos), "");
        foreach (var d in r.PorDiaSemana) Linha(csv, "Dia da semana", Dia(d.Dia), N(d.Vendas), "", Valor(d.ValorCentavos), "");
        foreach (var h in r.MelhoresHorarios) Linha(csv, "Melhores horários", $"{h.Hora:00}h às {h.Hora:00}h59", N(h.Vendas), "", Valor(h.ValorCentavos), "");
        foreach (var p in r.MaisVendidosPorQuantidade) Linha(csv, "Mais vendidos (quantidade)", p.Nome, "", N(p.Pecas), Valor(p.ValorCentavos), "");
        foreach (var p in r.MaisVendidosPorValor) Linha(csv, "Mais vendidos (valor)", p.Nome, "", N(p.Pecas), Valor(p.ValorCentavos), "");
        foreach (var v in r.PorVendedor ?? Array.Empty<ResumoVendas.VendedorTotal>()) Linha(csv, "Por vendedor", v.Vendedor, N(v.Vendas), "", Valor(v.ValorCentavos), "");

        if (busca is { Achou: true })
        {
            Linha(csv, "Pesquisa", busca.Texto, "", N(busca.Unidades), Valor(busca.ValorCentavos), "");
            foreach (var x in busca.Variacoes)
                Linha(csv, "Pesquisa por variação", x.Tamanho.Length == 0 ? "Sem tamanho" : x.Tamanho, "", N(x.Unidades), Valor(x.ValorCentavos), "");
            foreach (var x in busca.Vendas)
                Linha(csv, "Pesquisa: vendas", $"{x.DataHora:dd/MM/yyyy HH:mm} · venda {x.VendaId} · {x.Produto}{(x.Tamanho.Length > 0 ? " (" + x.Tamanho + ")" : "")}",
                    "", N(x.Quantidade), Valor(x.ValorCentavos), "");
        }
        return csv.ToString();
    }

    /// <summary>Uma linha por item vendido, com o número e a data da venda repetidos (bom para filtrar e somar no Excel).</summary>
    public static string Itens(IEnumerable<Venda> vendas)
    {
        var csv = new StringBuilder();
        Linha(csv, "Venda", "Data", "Produto", "Tamanho", "Quantidade", "Unitário", "Total", "Situação");

        foreach (var v in vendas.OrderBy(v => v.DataHora).ThenBy(v => v.Id))
            foreach (var i in v.Itens)
                Linha(csv,
                    v.Id.ToString(CultureInfo.InvariantCulture),
                    Data(v.DataHora),
                    i.NomeProduto,
                    i.Tamanho == Tamanhos.SemTamanho ? "" : i.Tamanho,
                    i.Quantidade.ToString(CultureInfo.InvariantCulture),
                    Valor(i.PrecoUnitarioCentavos),
                    Valor(i.TotalCentavos),
                    v.Cancelada ? "Cancelada" : "Concluída");
        return csv.ToString();
    }

    /// <summary>Uma linha por conta a pagar/receber da lista mostrada (inclusive as canceladas, marcadas na coluna "Situação").</summary>
    public static string Lancamentos(IEnumerable<Lancamento> lancamentos, DateTime hoje)
    {
        var csv = new StringBuilder();
        Linha(csv, "Tipo", "Descrição", "Categoria", "Fornecedor/Cliente", "Valor", "Vencimento", "Situação", "Pago em", "Forma", "Observação");
        foreach (var l in lancamentos.OrderBy(l => l.Vencimento).ThenBy(l => l.Id))
        {
            var situacao = RegrasFinanceiras.Situacao(l, hoje);
            Linha(csv,
                l.Tipo == TipoLancamento.Despesa ? "A pagar" : "A receber",
                l.Descricao, l.Categoria ?? "", l.Contraparte ?? "",
                Valor(l.ValorCentavos),
                l.Vencimento.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                situacao switch
                {
                    SituacaoLancamento.Pago => l.Tipo == TipoLancamento.Despesa ? "Pago" : "Recebido",
                    SituacaoLancamento.Atrasado => "Atrasado",
                    SituacaoLancamento.Cancelado => "Cancelado",
                    _ => "Em aberto"
                },
                l.PagoEm is DateTime p ? Data(p) : "",
                l.FormaPagamento is FormaPagamento f ? SelecaoPagamento.Nome(f) : "",
                l.Observacao ?? "");
        }
        return csv.ToString();
    }

    /// <summary>
    /// Estoque da loja: uma linha por tamanho de cada produto (produto sem grade sai numa linha só, com o estoque total).
    /// Preços e custo vão como valor com vírgula, sem R$. A coluna "Situação" marca os desativados e os abaixo do mínimo.
    /// </summary>
    public static string Estoque(IEnumerable<Produto> produtos)
    {
        var csv = new StringBuilder();
        Linha(csv, "Produto", "Referência", "Categoria", "Código de barras", "Código interno", "Tamanho", "Estoque", "Estoque mínimo",
            "Preço de varejo", "Preço de atacado", "Preço de custo", "Situação");

        foreach (var p in produtos.OrderBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Id))
        {
            var situacao = !p.Ativo ? "Desativado" : p.EstoqueBaixo ? "Abaixo do mínimo" : "Normal";
            var tamanhos = p.Tamanhos.OrderBy(t => NexusLS.Core.Models.GradesDeTamanho.Posicao(t.Tamanho)).ThenBy(t => t.Id).ToList();
            var linhas = tamanhos.Count > 0
                ? tamanhos.Select(t => (t.EhSemTamanho ? "" : t.Tamanho, t.Estoque))
                : new[] { ("", p.EstoqueAtual) };

            foreach (var (tamanho, estoque) in linhas)
                Linha(csv, p.Nome, p.Referencia ?? "", p.Categoria ?? "", p.CodigoBarras ?? "", p.CodigoInterno ?? "", tamanho,
                    estoque.ToString(CultureInfo.InvariantCulture), p.EstoqueMinimo.ToString(CultureInfo.InvariantCulture),
                    Valor(p.PrecoVendaCentavos), p.PrecoAtacadoCentavos > 0 ? Valor(p.PrecoAtacadoCentavos) : "",
                    Valor(p.PrecoCustoCentavos), situacao);
        }
        return csv.ToString();
    }

    /// <summary>Cópia dos dados de um cliente, para entregar à própria pessoa (LGPD).</summary>
    public static string DadosDoTitular(IEnumerable<DadoDoTitular> dados)
    {
        var csv = new StringBuilder();
        Linha(csv, "Seção", "Campo", "Valor");
        foreach (var d in dados) Linha(csv, d.Secao, d.Campo, d.Valor);
        return csv.ToString();
    }

    /// <summary>Planilha para preencher o custo: uma linha por produto; o custo que já existe vem preenchido.</summary>
    public static string Custos(IEnumerable<Produto> produtos)
    {
        var csv = new StringBuilder();
        Linha(csv, PlanilhaDeCusto.ColunaCodigo, PlanilhaDeCusto.ColunaNome, "Referência", "Preço de varejo", PlanilhaDeCusto.ColunaCusto);

        foreach (var p in produtos.OrderBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Id))
            Linha(csv, p.Id.ToString(CultureInfo.InvariantCulture), p.Nome, p.Referencia ?? "", Valor(p.PrecoVendaCentavos),
                p.PrecoCustoCentavos > 0 ? Valor(p.PrecoCustoCentavos) : "");
        return csv.ToString();
    }

    /// <summary>
    /// Funcionários: uma linha por pessoa (inclusive desativados, marcados em "Situação"). Nunca leva PIN, hash, código de
    /// recuperação nem foto. O salário só sai se <paramref name="incluirSalario"/> (quem tem esse direito decide).
    /// </summary>
    public static string Funcionarios(IEnumerable<Funcionario> funcionarios, bool incluirSalario)
    {
        var csv = new StringBuilder();
        var cab = new List<string> { "Nome", "Cargo", "Perfil", "Situação", "Telefone", "E-mail", "CPF", "RG", "Nascimento", "Admissão",
            "CEP", "Endereço", "Número", "Complemento", "Bairro", "Cidade", "Estado" };
        if (incluirSalario) cab.Add("Salário");
        cab.AddRange(new[] { "Contato de emergência", "Telefone de emergência", "Observação" });
        Linha(csv, cab.ToArray());

        foreach (var f in funcionarios.OrderBy(f => f.Nome, StringComparer.CurrentCultureIgnoreCase).ThenBy(f => f.Id))
        {
            var l = new List<string>
            {
                f.Nome, f.Cargo ?? "", f.PerfilTexto, f.Ativo ? "Ativo" : "Desativado", f.Telefone ?? "", f.Email ?? "",
                f.CpfFormatado, f.Rg ?? "", Dia(f.DataNascimento), Dia(f.DataAdmissao),
                f.Cep ?? "", f.Endereco ?? "", f.Numero ?? "", f.Complemento ?? "", f.Bairro ?? "", f.Cidade ?? "", f.Estado ?? ""
            };
            if (incluirSalario) l.Add(f.SalarioCentavos is long s ? Valor(s) : "");
            l.AddRange(new[] { f.ContatoEmergenciaNome ?? "", f.ContatoEmergenciaTelefone ?? "", f.Observacao ?? "" });
            Linha(csv, l.ToArray());
        }
        return csv.ToString();
    }

    private static string Dia(DateTime? data) => data?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";

    public static string MaisVendidos(IEnumerable<ProdutoMaisVendido> ranking, bool porTamanho)
    {
        var csv = new StringBuilder();
        if (porTamanho) Linha(csv, "Posição", "Produto", "Tamanho", "Quantidade", "Faturamento", "Vendas");
        else Linha(csv, "Posição", "Produto", "Quantidade", "Faturamento", "Vendas");

        foreach (var p in ranking)
        {
            if (porTamanho)
                Linha(csv, p.Posicao.ToString(CultureInfo.InvariantCulture), p.Nome,
                    p.Tamanho == Tamanhos.SemTamanho ? "" : p.Tamanho ?? "",
                    p.Quantidade.ToString(CultureInfo.InvariantCulture), Valor(p.FaturamentoCentavos),
                    p.NumeroDeVendas.ToString(CultureInfo.InvariantCulture));
            else
                Linha(csv, p.Posicao.ToString(CultureInfo.InvariantCulture), p.Nome,
                    p.Quantidade.ToString(CultureInfo.InvariantCulture), Valor(p.FaturamentoCentavos),
                    p.NumeroDeVendas.ToString(CultureInfo.InvariantCulture));
        }
        return csv.ToString();
    }

    /// <summary>
    /// Grava a planilha. Se o arquivo escolhido termina em ".pdf", em vez do CSV sai o mesmo relatório no PDF padrão do
    /// Nexus (cabeçalho da loja, tabela, assinatura); uma cópia vai também para a gaveta, se o programa a tiver ligado.
    /// CSV: UTF-8 COM BOM, sem ele o Excel mostraria "ConcluÃ­da" no lugar de "Concluída".
    /// </summary>
    public static void Salvar(string caminho, string conteudo)
    {
        if (string.Equals(Path.GetExtension(caminho), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            var (titulo, periodo) = Pdf.CsvParaPdf.TituloDoArquivo(caminho);
            var loja = Pdf.CsvParaPdf.ProvedorLoja?.Invoke() ?? new Models.ConfiguracaoLoja();
            var bytes = Pdf.CsvParaPdf.Gerar(conteudo, titulo, periodo, loja);
            File.WriteAllBytes(caminho, bytes);
            try { Pdf.CsvParaPdf.AoGerar?.Invoke(Path.GetFileName(caminho), bytes); }
            catch (Exception erro) { /* a cópia na gaveta é um extra: nunca derruba a exportação */ RegistroDeLog.Falha("guardar a cópia do CSV na gaveta", erro); }
            return;
        }
        File.WriteAllText(caminho, conteudo, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    /// <summary>Linhas soltas para CSV, com o mesmo cuidado das outras exportações. Linha sem campos fica em branco.</summary>
    public static string Tabela(IEnumerable<string[]> linhas)
    {
        var csv = new StringBuilder();
        foreach (var l in linhas) Linha(csv, l);
        return csv.ToString();
    }

    private static void Linha(StringBuilder csv, params string[] campos)
    {
        csv.Append(string.Join(Separador, campos.Select(Campo))).Append("\r\n");
    }

    /// <summary>
    /// Põe aspas quando o texto tem separador, aspas ou quebra de linha. Texto que começa com = + - @ ganha
    /// um apóstrofo na frente, para o Excel não o executar como fórmula.
    /// </summary>
    private static string Campo(string? texto)
    {
        texto ??= "";
        if (texto.Length > 0 && texto[0] is '=' or '+' or '-' or '@' && !EhNumero(texto)) texto = "'" + texto;

        return texto.IndexOfAny(new[] { Separador, '"', '\r', '\n' }) >= 0
            ? "\"" + texto.Replace("\"", "\"\"") + "\""
            : texto;
    }

    /// <summary>Números negativos (ex.: "-10,00") são valores, não fórmulas: ficam como estão.</summary>
    private static bool EhNumero(string texto) =>
        decimal.TryParse(texto, NumberStyles.Number, new CultureInfo("pt-BR"), out _);

    private static string Valor(long centavos) => Dinheiro.FormatarSimples(centavos);

    private static string Data(DateTime data) => data.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
}
