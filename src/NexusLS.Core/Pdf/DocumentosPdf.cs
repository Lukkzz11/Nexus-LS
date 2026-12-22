using NexusLS.Core.Diagnostico;
using System.Globalization;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.Core.Pdf;

/// <summary>Os documentos do Nexus em PDF, todos no mesmo padrão (cabeçalho da loja, tabelas, totais, assinatura, rodapé).</summary>
public static class DocumentosPdf
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// Converte o logo da loja (PNG guardado nas configurações) em JPEG para entrar no PDF. Quem sabe decodificar imagem
    /// (o programa, com o WPF) preenche este gancho ao abrir; sem ele, o PDF sai só com o nome da loja.
    /// </summary>
    public static Func<byte[], byte[]?>? ConversorLogo { get; set; }

    /// <summary>O programa liga aqui o envio ao Google Drive: recebe as pastas (dentro de "Nexus"), o nome e o PDF.</summary>
    public static Action<IReadOnlyList<string>, string, byte[]>? AoEnviarAoDrive { get; set; }

    /// <summary>Avisa o programa que um PDF foi gerado para o usuário (ele guarda uma cópia na gaveta). Nunca falha.</summary>
    /// <param name="pastasDrive">Se informado (ex.: "Caixa", "2026-12"), o PDF também vai sozinho para Nexus/Caixa/2026-12 no Google Drive.</param>
    public static void Registrar(string nomeArquivo, byte[] bytes, params string[] pastasDrive)
    {
        try { CsvParaPdf.AoGerar?.Invoke(nomeArquivo, bytes); }
        catch (Exception erro) { RegistroDeLog.Falha("guardar a cópia do PDF na gaveta", erro); }
        if (pastasDrive.Length == 0) return;
        try { AoEnviarAoDrive?.Invoke(pastasDrive, nomeArquivo, bytes); }
        catch (Exception erro) { RegistroDeLog.Falha("enviar o PDF ao Drive", erro); }
    }

    public const string DeclaracaoRecebimento =
        "Declaro que conferi e recebi as mercadorias descritas neste comprovante, nas quantidades e valores acima.";

    /// <summary>Dados da loja para o cabeçalho (nome, CNPJ, endereço e contato). O logo é opcional (JPEG).</summary>
    public static EmpresaPdf Empresa(ConfiguracaoLoja loja, byte[]? logoJpeg = null)
    {
        var nome = !string.IsNullOrWhiteSpace(loja.NomeLoja) ? loja.NomeLoja.Trim() : loja.RazaoSocial?.Trim() ?? "Nexus";
        if (logoJpeg is null && loja.CupomMostrarLogo && loja.LogoCupom is { Length: > 0 } png)
        {
            try { logoJpeg = ConversorLogo?.Invoke(png); }
            catch (Exception) { logoJpeg = null; } // logo que não abre: o PDF sai sem ele
        }
        // Como nos modelos aprovados: documento e endereço na primeira linha, telefone e e-mail na segunda.
        var doc = string.IsNullOrWhiteSpace(loja.Documento) ? null
            : (Services.ValidadorDocumento.SoDigitos(loja.Documento).Length == 11 ? "CPF " : "CNPJ ") + Services.ValidadorDocumento.Formatar(loja.Documento);
        var endereco = string.Join(", ", new[] { loja.Endereco, loja.EnderecoNumero, loja.Bairro }
            .Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()));
        var linha1 = string.Join(" · ", new[] { doc, endereco.Length == 0 ? null : endereco }.Where(s => s is not null));
        var linha2 = string.Join(" · ", new[] { loja.Telefone, loja.Email }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()));
        return new EmpresaPdf(nome, linha1.Length == 0 ? null : linha1, linha2.Length == 0 ? null : linha2, logoJpeg);
    }

    // ------------------------------------------------------------------ comprovante de venda

    public static string NomeComprovante(Venda venda) => $"comprovante-venda-{venda.Id}.pdf";

    /// <summary>Comprovante de venda (cupom em PDF). Com <paramref name="pedirAssinatura"/>, sai o campo de assinatura do cliente.</summary>
    public static byte[] ComprovanteVenda(Venda venda, ConfiguracaoLoja loja, byte[]? logoJpeg = null, bool pedirAssinatura = true,
        IReadOnlyDictionary<int, string>? referencias = null)
    {
        var doc = new PdfDocumento($"Comprovante de venda nº {venda.Id}", Empresa(loja, logoJpeg), venda.DataHora,
            "Documento sem valor fiscal");

        var campos = new List<(string, string)>
        {
            ("DATA E HORA", venda.DataHora.ToString("dd/MM/yyyy HH:mm", Br)),
            ("OPERADOR", string.IsNullOrWhiteSpace(venda.Operador) ? "—" : venda.Operador!)
        };
        if (venda.Cliente is { } c)
        {
            campos.Add(("CLIENTE", c.Nome));
            campos.Add(("CPF/CNPJ", string.IsNullOrWhiteSpace(c.Documento) ? "—" : c.Documento!));
            if (!string.IsNullOrWhiteSpace(c.Telefone)) campos.Add(("TELEFONE", c.Telefone!));
        }
        else campos.Add(("CLIENTE", "Consumidor final"));
        doc.Campos(campos);
        if (venda.Cancelada) doc.Paragrafo("VENDA CANCELADA" + (string.IsNullOrWhiteSpace(venda.MotivoCancelamento) ? "" : " — " + venda.MotivoCancelamento), true, 11);

        doc.Secao("Itens");
        var colunas = new[]
        {
            new ColunaPdf("Qtd", 0.7, AlinhamentoPdf.Centro), new ColunaPdf("Descrição", 4.6),
            new ColunaPdf("Unitário", 1.4, AlinhamentoPdf.Direita), new ColunaPdf("Total", 1.4, AlinhamentoPdf.Direita)
        };
        var linhas = venda.Itens.Select(i =>
        {
            var nome = i.NomeProduto + (i.Tamanho == Tamanhos.SemTamanho ? "" : $" — {i.Tamanho}");
            var referencia = i.Referencia ?? (referencias is not null && referencias.TryGetValue(i.ProdutoId, out var r) ? r : null);
            if (!string.IsNullOrWhiteSpace(referencia)) nome += $" (ref. {referencia})";
            return new[] { i.Quantidade.ToString(Br), nome, Dinheiro.Formatar(i.PrecoUnitarioCentavos), Dinheiro.Formatar(i.TotalCentavos) };
        });
        doc.Tabela(colunas, linhas);

        var resumo = new List<(string, string)> { ("Subtotal", Dinheiro.Formatar(venda.SubtotalCentavos)) };
        if (venda.DescontoCentavos > 0) resumo.Add(("Desconto", "- " + Dinheiro.Formatar(venda.DescontoCentavos)));
        if (venda.AcrescimoCentavos > 0) resumo.Add(("Acréscimo", Dinheiro.Formatar(venda.AcrescimoCentavos)));
        if (venda.ValeTrocaCentavos > 0) resumo.Add(("Vale-troca usado", "- " + Dinheiro.Formatar(venda.ValeTrocaCentavos)));
        resumo.Add(("TOTAL", Dinheiro.Formatar(venda.TotalCentavos)));
        doc.Resumo(resumo);

        var forma = SelecaoPagamento.Nome(venda.FormaPagamento);
        if (venda.FormaPagamento == FormaPagamento.CartaoCredito && venda.Parcelas > 1) forma += $" em {venda.Parcelas}x";
        if (venda.Dividida) forma = "Dividido";
        var pagamento = new List<(string, string)> { ("FORMA DE PAGAMENTO", forma) };
        if (venda.Dividida)
            foreach (var parte in venda.Partes())
                pagamento.Add((SelecaoPagamento.Nome(parte.Forma).ToUpperInvariant(), Dinheiro.Formatar(parte.ValorCentavos)));
        if ((venda.FormaPagamento == FormaPagamento.Dinheiro || (venda.Dividida && venda.TrocoCentavos > 0)) && venda.ValorRecebidoCentavos is > 0)
        {
            pagamento.Add(("VALOR RECEBIDO", Dinheiro.Formatar(venda.ValorRecebidoCentavos.Value)));
            pagamento.Add(("TROCO", Dinheiro.Formatar(venda.TrocoCentavos)));
        }
        doc.Campos(pagamento, 3);

        doc.Espaco(8);
        if (!string.IsNullOrWhiteSpace(loja.MensagemCupom)) doc.Paragrafo(loja.MensagemCupom!, alinhamento: AlinhamentoPdf.Centro);
        if (loja.CupomMostrarPix && !string.IsNullOrWhiteSpace(loja.ChavePix)) doc.Paragrafo("Chave Pix da loja: " + loja.ChavePix, alinhamento: AlinhamentoPdf.Centro);
        if (pedirAssinatura && !venda.Cancelada) doc.Assinaturas(new[] { "Assinatura do cliente", "Loja" }, DeclaracaoRecebimento);
        return doc.Gerar();
    }

    // ------------------------------------------------------------------ relatório genérico

    /// <summary>
    /// Relatório em tabela no padrão do Nexus. <paramref name="resumo"/> (opcional) vira o quadro de totais;
    /// <paramref name="assinatura"/> pede "Responsável" e "Conferido por" no fim.
    /// </summary>
    public static byte[] Relatorio(string titulo, string? periodo, ConfiguracaoLoja loja, IReadOnlyList<ColunaPdf> colunas,
        IEnumerable<string[]> linhas, string[]? total = null, IReadOnlyList<(string, string)>? resumo = null,
        bool assinatura = true, byte[]? logoJpeg = null, DateTime? emitidoEm = null)
    {
        var doc = new PdfDocumento(titulo, Empresa(loja, logoJpeg), emitidoEm, periodo);
        if (resumo is { Count: > 0 }) doc.Secao("Resumo").Campos(resumo, 3);
        doc.Secao("Detalhamento").Tabela(colunas, linhas, total);
        if (assinatura) doc.Assinaturas(new[] { "Responsável", "Conferido por" });
        return doc.Gerar();
    }

    // ------------------------------------------------------------------ relatório do dia

    public static byte[] RelatorioDia(IEnumerable<Venda> vendas, DateTime dia, ConfiguracaoLoja loja, byte[]? logoJpeg = null, DateTime? emitidoEm = null)
    {
        var lista = vendas.ToList();
        var validas = lista.Where(v => !v.Cancelada).ToList();
        var total = validas.Sum(v => v.TotalCentavos);
        var pecas = validas.Sum(v => v.Itens.Sum(i => i.Quantidade));

        var doc = new PdfDocumento("Relatório do dia", Empresa(loja, logoJpeg), emitidoEm, dia.ToString("dd/MM/yyyy", Br));
        doc.Secao("Resumo").Campos(new (string, string)[]
        {
            ("VENDAS", validas.Count.ToString(Br)), ("PEÇAS VENDIDAS", pecas.ToString(Br)), ("TOTAL VENDIDO", Dinheiro.Formatar(total)),
            ("TICKET MÉDIO", Dinheiro.Formatar(validas.Count == 0 ? 0 : total / validas.Count)),
            ("DESCONTOS", Dinheiro.Formatar(validas.Sum(v => v.DescontoCentavos))),
            ("CANCELADAS (NÃO SOMADAS)", (lista.Count - validas.Count).ToString(Br))
        }, 3);

        doc.Secao("Por forma de pagamento").Tabela(
            new[] { new ColunaPdf("Forma", 4), new ColunaPdf("Vendas", 1, AlinhamentoPdf.Centro), new ColunaPdf("Total", 2, AlinhamentoPdf.Direita) },
            RelatorioService.ResumoPorForma(lista).Select(f => new[] { SelecaoPagamento.Nome(f.Forma), f.Vendas.ToString(Br), Dinheiro.Formatar(f.TotalCentavos) }),
            new[] { "Total", validas.Count.ToString(Br), Dinheiro.Formatar(total) });

        doc.Secao("Vendas do dia").Tabela(
            new[]
            {
                new ColunaPdf("Nº", 0.8), new ColunaPdf("Hora", 1), new ColunaPdf("Operador", 2.4), new ColunaPdf("Pagamento", 2.2),
                new ColunaPdf("Total", 1.6, AlinhamentoPdf.Direita)
            },
            lista.OrderBy(v => v.DataHora).ThenBy(v => v.Id).Select(v =>
            {
                var forma = SelecaoPagamento.Nome(v.FormaPagamento);
                if (v.FormaPagamento == FormaPagamento.CartaoCredito && v.Parcelas > 1) forma += $" {v.Parcelas}x";
                if (v.Dividida) forma = SelecaoPagamento.Resumo(v);
                return new[] { "#" + v.Id, v.DataHora.ToString("HH:mm", Br), v.Operador ?? "", forma + (v.Cancelada ? " (CANCELADA)" : ""),
                    Dinheiro.Formatar(v.TotalCentavos) };
            }));

        doc.Assinaturas(new[] { "Responsável pelo caixa", "Conferido por" });
        return doc.Gerar();
    }

    // ------------------------------------------------------------------ relatório do caixa por período

    public static byte[] RelatorioCaixa(RelatorioCaixaPeriodo r, ConfiguracaoLoja loja, byte[]? logoJpeg = null)
    {
        var periodo = r.De == r.Ate ? r.De.ToString("dd/MM/yyyy", Br) : $"{r.De:dd/MM/yyyy} a {r.Ate:dd/MM/yyyy}";
        var doc = new PdfDocumento("Relatório do caixa", Empresa(loja, logoJpeg), r.EmitidoEm, periodo);
        doc.Secao("Resumo").Campos(new (string, string)[]
        {
            ("VENDAS", r.VendasQuantidade.ToString(Br)), ("TOTAL VENDIDO", Dinheiro.Formatar(r.VendasCentavos)),
            ("SANGRIAS", Dinheiro.Formatar(r.SangriasCentavos)), ("REFORÇOS", Dinheiro.Formatar(r.ReforcosCentavos)),
            ("DESPESAS", Dinheiro.Formatar(r.DespesasCentavos)), ("ENTRADAS AVULSAS", Dinheiro.Formatar(r.EntradasAvulsasCentavos)),
            ("DIFERENÇA NA CONFERÊNCIA", Dinheiro.Formatar(r.DiferencaTotalCentavos)), ("CANCELADAS (NÃO SOMADAS)", r.VendasCanceladasIgnoradas.ToString(Br))
        }, 3);

        doc.Secao("Vendas por forma de pagamento").Tabela(
            new[] { new ColunaPdf("Forma", 4), new ColunaPdf("Vendas", 1, AlinhamentoPdf.Centro), new ColunaPdf("Total", 2, AlinhamentoPdf.Direita) },
            r.VendasPorForma.Select(f => new[] { SelecaoPagamento.Nome(f.Forma), f.Vendas.ToString(Br), Dinheiro.Formatar(f.TotalCentavos) }),
            new[] { "Total", r.VendasQuantidade.ToString(Br), Dinheiro.Formatar(r.VendasCentavos) });

        doc.Secao("Turnos de caixa").Tabela(
            new[]
            {
                new ColunaPdf("Abertura", 2), new ColunaPdf("Fechamento", 2), new ColunaPdf("Operador", 1.6),
                new ColunaPdf("Vendas", 0.9, AlinhamentoPdf.Centro), new ColunaPdf("Total", 1.5, AlinhamentoPdf.Direita)
            },
            r.Turnos.Select(t => new[]
            {
                t.Abertura.ToString("dd/MM HH:mm", Br), t.Fechamento?.ToString("dd/MM HH:mm", Br) ?? "ABERTO", t.Operador ?? "",
                t.VendasValidas.ToString(Br), Dinheiro.Formatar(t.VendasCentavos)
            }));

        if (r.Movimentos.Count > 0)
            doc.Secao("Movimentos do caixa").Tabela(
                new[] { new ColunaPdf("Data", 1.6), new ColunaPdf("Tipo", 1.4), new ColunaPdf("Descrição", 4), new ColunaPdf("Valor", 1.5, AlinhamentoPdf.Direita) },
                r.Movimentos.Select(m => new[] { m.DataHora.ToString("dd/MM HH:mm", Br), m.Tipo.ToString(), m.Descricao ?? "", Dinheiro.Formatar(m.ValorCentavos) }));

        foreach (var aviso in r.Avisos) doc.Paragrafo("• " + aviso, tamanho: 8.5);
        doc.Assinaturas(new[] { "Responsável pelo caixa", "Conferido por" });
        return doc.Gerar();
    }

    // ------------------------------------------------------------------ resumo do dia (8.4)

    public static string NomeResumoDoDia(DateTime dia) => $"resumo-do-dia-{dia:yyyy-MM-dd}.pdf";

    /// <summary>O mesmo resumo que aparece ao fechar o caixa, em uma folha: números, campeão, vendas por hora e comparação.</summary>
    public static byte[] ResumoDoDiaPdf(NexusLS.Core.Metas.ResumoDoDia r, ConfiguracaoLoja loja, byte[]? logoJpeg = null, DateTime? emitidoEm = null)
    {
        var doc = new PdfDocumento("Resumo do dia", Empresa(loja, logoJpeg), emitidoEm, r.Dia.ToString("dd/MM/yyyy", Br));
        doc.Secao("Números do dia").Campos(new (string, string)[]
        {
            ("TOTAL VENDIDO", Dinheiro.Formatar(r.TotalCentavos)), ("VENDAS", r.Vendas.ToString(Br)),
            ("TICKET MÉDIO", Dinheiro.Formatar(r.TicketMedioCentavos))
        }, 3);
        if (r.CampeaoNome is not null)
            doc.Secao("Produto campeão").Paragrafo($"{r.CampeaoNome} — {r.CampeaoQuantidade} peça(s), {Dinheiro.Formatar(r.CampeaoCentavos)}", negrito: true);
        if (r.VariacaoPercentual is { } v)
            doc.Secao("Comparação").Paragrafo(
                $"{(v >= 0 ? "+" : "")}{v}% em relação ao mesmo dia da semana passada ({Dinheiro.Formatar(r.TotalSemanaPassadaCentavos)}).");
        if (r.TemMeta) doc.Paragrafo(r.MetaBatida ? "Meta do dia batida." : "Meta do dia não batida.");
        if (r.HoraDePico is { } h)
        {
            doc.Secao("Vendas por hora").Tabela(
                new[] { new ColunaPdf("Hora", 1), new ColunaPdf("Total", 2, AlinhamentoPdf.Direita) },
                Enumerable.Range(0, 24).Where(x => r.PorHora[x] > 0)
                    .Select(x => new[] { $"{x:00}h" + (x == h ? "  (pico)" : ""), Dinheiro.Formatar(r.PorHora[x]) }));
        }
        doc.Assinaturas(new[] { "Responsável pelo caixa" });
        return doc.Gerar();
    }

    // ------------------------------------------------------------------ estoque (8.4)

    private static bool ContaEstoque(Produto p) => p.Ativo && p.EstoqueAtual != Produto.EstoqueVirtual;

    /// <summary>Posição de estoque: quantas peças há de cada produto e quanto isso vale (custo e venda).</summary>
    public static byte[] PosicaoDeEstoque(IEnumerable<Produto> produtos, ConfiguracaoLoja loja, byte[]? logoJpeg = null, DateTime? emitidoEm = null)
    {
        var lista = produtos.Where(ContaEstoque).OrderBy(p => p.Categoria).ThenBy(p => p.Nome).ToList();
        var pecas = lista.Sum(p => Math.Max(0, p.EstoqueAtual));
        var custo = lista.Sum(p => Math.Max(0, p.EstoqueAtual) * p.PrecoCustoCentavos);
        var venda = lista.Sum(p => Math.Max(0, p.EstoqueAtual) * p.PrecoVendaCentavos);
        var doc = new PdfDocumento("Posição de estoque", Empresa(loja, logoJpeg), emitidoEm, (emitidoEm ?? DateTime.Now).ToString("dd/MM/yyyy", Br));
        doc.Secao("Resumo").Campos(new (string, string)[]
        {
            ("PRODUTOS", lista.Count.ToString(Br)), ("PEÇAS EM ESTOQUE", pecas.ToString(Br)),
            ("VALOR A CUSTO", Dinheiro.Formatar(custo)), ("VALOR A PREÇO DE VENDA", Dinheiro.Formatar(venda)),
            ("ABAIXO DO MÍNIMO", lista.Count(p => p.EstoqueBaixo).ToString(Br))
        }, 3);
        doc.Secao("Produtos").Tabela(
            new[]
            {
                new ColunaPdf("Produto", 4), new ColunaPdf("Categoria", 2), new ColunaPdf("Qtd", 0.8, AlinhamentoPdf.Centro),
                new ColunaPdf("Custo", 1.4, AlinhamentoPdf.Direita), new ColunaPdf("Venda", 1.4, AlinhamentoPdf.Direita)
            },
            lista.Select(p => new[] { p.Nome, p.Categoria ?? "", p.EstoqueAtual.ToString(Br),
                Dinheiro.Formatar(p.PrecoCustoCentavos), Dinheiro.Formatar(p.PrecoVendaCentavos) }),
            new[] { "Total", "", pecas.ToString(Br), Dinheiro.Formatar(custo), Dinheiro.Formatar(venda) });
        return doc.Gerar();
    }

    /// <summary>Lista de reposição: o que está abaixo do mínimo e quanto falta para chegar nele.</summary>
    public static byte[] ListaDeReposicao(IEnumerable<Produto> produtos, ConfiguracaoLoja loja, byte[]? logoJpeg = null, DateTime? emitidoEm = null)
    {
        var lista = produtos.Where(p => ContaEstoque(p) && p.EstoqueBaixo)
            .OrderByDescending(p => p.EstoqueMinimo - p.EstoqueAtual).ThenBy(p => p.Nome).ToList();
        var doc = new PdfDocumento("Lista de reposição", Empresa(loja, logoJpeg), emitidoEm, (emitidoEm ?? DateTime.Now).ToString("dd/MM/yyyy", Br));
        if (lista.Count == 0) { doc.Paragrafo("Nenhum produto abaixo do estoque mínimo."); return doc.Gerar(); }
        doc.Secao("Resumo").Campos(new (string, string)[]
        {
            ("PRODUTOS A REPOR", lista.Count.ToString(Br)),
            ("PEÇAS QUE FALTAM", lista.Sum(p => p.EstoqueMinimo - p.EstoqueAtual).ToString(Br))
        }, 2);
        doc.Secao("O que repor").Tabela(
            new[]
            {
                new ColunaPdf("Produto", 4.5), new ColunaPdf("Tem", 0.9, AlinhamentoPdf.Centro), new ColunaPdf("Mínimo", 1, AlinhamentoPdf.Centro),
                new ColunaPdf("Falta", 0.9, AlinhamentoPdf.Centro), new ColunaPdf("Pedir", 1.2, AlinhamentoPdf.Centro)
            },
            lista.Select(p => new[] { p.Nome, p.EstoqueAtual.ToString(Br), p.EstoqueMinimo.ToString(Br),
                (p.EstoqueMinimo - p.EstoqueAtual).ToString(Br), "______" }));
        return doc.Gerar();
    }

    /// <summary>Folha de inventário: a lista para contar na prateleira, com uma coluna em branco para anotar a contagem.</summary>
    public static byte[] FolhaDeInventario(IEnumerable<Produto> produtos, ConfiguracaoLoja loja, byte[]? logoJpeg = null, DateTime? emitidoEm = null)
    {
        var lista = produtos.Where(ContaEstoque).OrderBy(p => p.Categoria).ThenBy(p => p.Nome).ToList();
        var doc = new PdfDocumento("Folha de inventário", Empresa(loja, logoJpeg), emitidoEm, (emitidoEm ?? DateTime.Now).ToString("dd/MM/yyyy", Br));
        doc.Secao("Contagem").Tabela(
            new[]
            {
                new ColunaPdf("Produto", 4.5), new ColunaPdf("Categoria", 2), new ColunaPdf("Sistema", 1, AlinhamentoPdf.Centro),
                new ColunaPdf("Contado", 1.3, AlinhamentoPdf.Centro)
            },
            lista.Select(p => new[] { p.Nome, p.Categoria ?? "", p.EstoqueAtual.ToString(Br), "______" }));
        doc.Assinaturas(new[] { "Contado por", "Conferido por" });
        return doc.Gerar();
    }

    // ------------------------------------------------------------------ cliente (8.4)

    public static string NomeDoArquivoDoCliente(string tipo, Cliente c) => $"{tipo}-cliente-{c.Id}.pdf";

    private static IReadOnlyList<(string, string)> DadosDoCliente(Cliente c) => new (string, string)[]
    {
        ("NOME", c.Nome), ("CPF/CNPJ", string.IsNullOrWhiteSpace(c.Documento) ? "—" : c.DocumentoFormatado),
        ("TELEFONE", string.IsNullOrWhiteSpace(c.Telefone) ? "—" : c.Telefone!), ("E-MAIL", string.IsNullOrWhiteSpace(c.Email) ? "—" : c.Email!),
        ("ENDEREÇO", string.IsNullOrWhiteSpace(c.EnderecoCompleto) ? "—" : c.EnderecoCompleto),
        ("CLIENTE DESDE", c.DataCadastro == default ? "—" : c.DataCadastro.ToString("dd/MM/yyyy", Br))
    };

    /// <summary>Ficha do cliente: dados, resumo das compras, o que deve e as últimas compras.</summary>
    public static byte[] FichaDoCliente(Cliente c, HistoricoCliente h, ContaCliente conta, ConfiguracaoLoja loja, DateTime hoje, byte[]? logoJpeg = null)
    {
        var doc = new PdfDocumento("Ficha do cliente", Empresa(loja, logoJpeg), hoje, c.Nome);
        doc.Secao("Dados").Campos(DadosDoCliente(c), 2);
        doc.Secao("Resumo").Campos(new (string, string)[]
        {
            ("COMPRAS", h.Compras.ToString(Br)), ("TOTAL COMPRADO", Dinheiro.Formatar(h.TotalCompradoCentavos)),
            ("ÚLTIMA COMPRA", h.UltimaCompra?.ToString("dd/MM/yyyy", Br) ?? "—"),
            ("DEVE", Dinheiro.Formatar(conta.SaldoDevedorCentavos)), ("LIMITE", Dinheiro.Formatar(c.LimiteCreditoCentavos)),
            ("CRÉDITO NA LOJA", Dinheiro.Formatar(c.CreditoCentavos))
        }, 3);
        if (!string.IsNullOrWhiteSpace(c.Observacao)) doc.Secao("Observação").Paragrafo(c.Observacao!);
        var recentes = h.Vendas.Take(15).ToList();
        if (recentes.Count > 0)
            doc.Secao("Últimas compras").Tabela(
                new[] { new ColunaPdf("Nº", 0.8), new ColunaPdf("Data", 1.6), new ColunaPdf("Pagamento", 2.4), new ColunaPdf("Total", 1.6, AlinhamentoPdf.Direita) },
                recentes.Select(v => new[] { "#" + v.Id, v.DataHora.ToString("dd/MM/yyyy", Br),
                    SelecaoPagamento.Resumo(v) + (v.Cancelada ? " (CANCELADA)" : ""), Dinheiro.Formatar(v.TotalCentavos) }));
        return doc.Gerar();
    }

    /// <summary>Extrato da conta: cada venda a prazo com vencimento e saldo, e os pagamentos recebidos.</summary>
    public static byte[] ExtratoDaConta(Cliente c, ContaCliente conta, IReadOnlyList<PagamentoCliente> pagamentos, ConfiguracaoLoja loja,
        DateTime hoje, byte[]? logoJpeg = null)
    {
        var doc = new PdfDocumento("Extrato da conta", Empresa(loja, logoJpeg), hoje, c.Nome);
        var vencido = conta.Titulos.Where(t => t.VencidoEm(hoje)).Sum(t => t.SaldoCentavos);
        doc.Secao("Situação").Campos(new (string, string)[]
        {
            ("DEVE HOJE", Dinheiro.Formatar(conta.SaldoDevedorCentavos)), ("VENCIDO", Dinheiro.Formatar(vencido)),
            ("JÁ PAGO", Dinheiro.Formatar(conta.TotalPagoCentavos))
        }, 3);
        if (conta.Titulos.Count == 0) doc.Paragrafo("Este cliente não tem vendas a prazo.");
        else
            doc.Secao("Vendas a prazo").Tabela(
                new[]
                {
                    new ColunaPdf("Venda", 0.9), new ColunaPdf("Data", 1.5), new ColunaPdf("Vence", 1.5),
                    new ColunaPdf("Valor", 1.4, AlinhamentoPdf.Direita), new ColunaPdf("Pago", 1.4, AlinhamentoPdf.Direita),
                    new ColunaPdf("Saldo", 1.4, AlinhamentoPdf.Direita)
                },
                conta.Titulos.Select(t => new[] { "#" + t.VendaId + (t.TotalParcelas > 1 ? $" ({t.Parcela}/{t.TotalParcelas})" : ""), t.DataVenda.ToString("dd/MM/yyyy", Br),
                    t.Vencimento.ToString("dd/MM/yyyy", Br) + (t.VencidoEm(hoje) ? " !" : ""),
                    Dinheiro.Formatar(t.TotalCentavos), Dinheiro.Formatar(t.PagoCentavos), Dinheiro.Formatar(t.SaldoCentavos) }),
                new[] { "Total", "", "", "", Dinheiro.Formatar(conta.TotalPagoCentavos), Dinheiro.Formatar(conta.SaldoDevedorCentavos) });
        if (pagamentos.Count > 0)
            doc.Secao("Pagamentos recebidos").Tabela(
                new[] { new ColunaPdf("Data", 1.8), new ColunaPdf("Forma", 2), new ColunaPdf("Valor", 1.6, AlinhamentoPdf.Direita) },
                pagamentos.OrderBy(p => p.DataHora).Select(p => new[] { p.DataHora.ToString("dd/MM/yyyy HH:mm", Br), SelecaoPagamento.Nome(p.Forma), Dinheiro.Formatar(p.ValorCentavos) }));
        return doc.Gerar();
    }

    public static string NomeReciboDoPagamento(PagamentoCliente p) => $"recibo-pagamento-{p.Id}.pdf";

    /// <summary>Recibo de um pagamento recebido do cliente (sem valor fiscal), com o que ainda deve e o crédito dele.</summary>
    public static byte[] ReciboDoPagamentoDoCliente(Cliente c, PagamentoCliente p, long dividaDepoisCentavos, long creditoCentavos,
        ConfiguracaoLoja loja, byte[]? logoJpeg = null)
    {
        var doc = new PdfDocumento($"Recibo de pagamento nº {p.Id}", Empresa(loja, logoJpeg), p.DataHora, "Documento sem valor fiscal");
        doc.Secao("Pagamento").Campos(new (string, string)[]
        {
            ("CLIENTE", c.Nome), ("VALOR RECEBIDO", Dinheiro.Formatar(p.ValorCentavos)),
            ("FORMA", SelecaoPagamento.Nome(p.Forma)), ("DATA", p.DataHora.ToString("dd/MM/yyyy HH:mm", Br))
        }, 2);
        doc.Secao("Situação da conta hoje").Campos(new (string, string)[]
        {
            ("AINDA DEVE", Dinheiro.Formatar(dividaDepoisCentavos)), ("CRÉDITO DO CLIENTE", Dinheiro.Formatar(creditoCentavos))
        }, 2);
        if (!string.IsNullOrWhiteSpace(p.Observacao)) doc.Secao("Observação").Paragrafo(p.Observacao!);
        doc.Paragrafo($"Recebemos de {c.Nome} a quantia de {Dinheiro.Formatar(p.ValorCentavos)}. Obrigado!");
        return doc.Gerar();
    }

    /// <summary>Lembrete de pagamento: uma folha curta e educada com o que está em aberto, para entregar ou mandar.</summary>
    public static byte[] LembreteDePagamento(Cliente c, ContaCliente conta, ConfiguracaoLoja loja, DateTime hoje, byte[]? logoJpeg = null)
    {
        var abertos = conta.Titulos.Where(t => !t.Quitado).ToList();
        var doc = new PdfDocumento("Lembrete de pagamento", Empresa(loja, logoJpeg), hoje, c.Nome);
        doc.Paragrafo($"Olá, {c.Nome}! Passamos para lembrar, com carinho, do que está em aberto na sua conta.");
        if (abertos.Count == 0) { doc.Paragrafo("No momento não há nenhum valor pendente. Obrigado!", negrito: true); return doc.Gerar(); }
        doc.Secao("Em aberto").Tabela(
            new[] { new ColunaPdf("Venda", 1), new ColunaPdf("Compra", 1.6), new ColunaPdf("Vence", 1.6), new ColunaPdf("Saldo", 1.6, AlinhamentoPdf.Direita) },
            abertos.Select(t => new[] { "#" + t.VendaId + (t.TotalParcelas > 1 ? $" ({t.Parcela}/{t.TotalParcelas})" : ""), t.DataVenda.ToString("dd/MM/yyyy", Br),
                t.Vencimento.ToString("dd/MM/yyyy", Br) + (t.VencidoEm(hoje) ? " (vencido)" : ""), Dinheiro.Formatar(t.SaldoCentavos) }),
            new[] { "Total", "", "", Dinheiro.Formatar(conta.SaldoDevedorCentavos) });
        doc.Paragrafo("Se já pagou, desconsidere este aviso. Qualquer dúvida, é só falar com a gente. Obrigado pela confiança!");
        return doc.Gerar();
    }

    // ------------------------------------------------------------------ funcionário (8.4)

    public static string NomeDoArquivoDoFuncionario(string tipo, Funcionario f) => $"{tipo}-funcionario-{f.Id}.pdf";

    private static string Ou(string? v) => string.IsNullOrWhiteSpace(v) ? "—" : v!.Trim();

    /// <summary>Ficha do funcionário. Nunca leva o PIN nem o código de recuperação; o salário só sai se <paramref name="comSalario"/>.</summary>
    public static byte[] FichaDoFuncionario(Funcionario f, ConfiguracaoLoja loja, DateTime hoje, bool comSalario, byte[]? logoJpeg = null)
    {
        var doc = new PdfDocumento("Ficha do funcionário", Empresa(loja, logoJpeg), hoje, f.Nome);
        var endereco = string.Join(", ", new[] { f.Endereco, f.Numero, f.Complemento, f.Bairro, f.Cidade, f.Estado }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()));
        var dados = new List<(string, string)>
        {
            ("NOME", f.Nome), ("CARGO", Ou(f.Cargo)), ("PERFIL", f.PerfilTexto), ("SITUAÇÃO", f.Ativo ? "Ativo" : "Desativado"),
            ("CPF", Ou(f.Cpf) == "—" ? "—" : f.CpfFormatado), ("RG", Ou(f.Rg)),
            ("NASCIMENTO", f.DataNascimento?.ToString("dd/MM/yyyy", Br) ?? "—"), ("ADMISSÃO", f.DataAdmissao?.ToString("dd/MM/yyyy", Br) ?? "—"),
            ("TELEFONE", Ou(f.Telefone)), ("E-MAIL", Ou(f.Email)), ("ENDEREÇO", endereco.Length == 0 ? "—" : endereco)
        };
        if (comSalario) dados.Add(("SALÁRIO COMBINADO", f.SalarioCentavos is long sal ? Dinheiro.Formatar(sal) : "—"));
        doc.Secao("Dados").Campos(dados, 2);
        if (!string.IsNullOrWhiteSpace(f.ContatoEmergenciaNome) || !string.IsNullOrWhiteSpace(f.ContatoEmergenciaTelefone))
            doc.Secao("Contato de emergência").Campos(new (string, string)[] { ("NOME", Ou(f.ContatoEmergenciaNome)), ("TELEFONE", Ou(f.ContatoEmergenciaTelefone)) }, 2);
        if (!string.IsNullOrWhiteSpace(f.Observacao)) doc.Secao("Observação").Paragrafo(f.Observacao!);
        doc.Assinaturas(new[] { "Funcionário", "Responsável" });
        return doc.Gerar();
    }

    /// <summary>Desempenho e comissão do vendedor no período (a linha é a do cálculo de comissões da loja).</summary>
    public static byte[] DesempenhoEComissao(Funcionario f, LinhaComissao? linha, DateTime de, DateTime ate, ConfiguracaoLoja loja, DateTime hoje, byte[]? logoJpeg = null)
    {
        var periodo = $"{de:dd/MM/yyyy} a {ate:dd/MM/yyyy}";
        var doc = new PdfDocumento("Desempenho e comissão", Empresa(loja, logoJpeg), hoje, $"{f.Nome} — {periodo}");
        if (linha is null) { doc.Paragrafo("Este funcionário não registrou vendas no período."); return doc.Gerar(); }
        doc.Secao("Resultado").Campos(new (string, string)[]
        {
            ("VENDAS", linha.Vendas.ToString(Br)), ("VENDIDO", Dinheiro.Formatar(linha.VendidoCentavos)),
            ("TICKET MÉDIO", Dinheiro.Formatar(linha.Vendas == 0 ? 0 : linha.VendidoCentavos / linha.Vendas)),
            ("DEVOLVIDO", Dinheiro.Formatar(linha.DevolvidoCentavos)), ("BASE DA COMISSÃO", Dinheiro.Formatar(linha.BaseCentavos)),
            ("PERCENTUAL", linha.Percentual.ToString("0.##", Br) + "%")
        }, 3);
        doc.Secao("Comissão a pagar").Resumo(new (string, string)[] { ("Comissão do período", Dinheiro.Formatar(linha.ComissaoCentavos)) });
        doc.Assinaturas(new[] { "Responsável", "Funcionário" });
        return doc.Gerar();
    }

    /// <summary>Recibo de pagamento: salário combinado e comissão do período. Não há adiantamentos nem descontos no Nexus; o total é a soma.</summary>
    public static byte[] ReciboDePagamento(Funcionario f, long comissaoCentavos, DateTime de, DateTime ate, ConfiguracaoLoja loja, DateTime hoje, byte[]? logoJpeg = null)
    {
        var salario = f.SalarioCentavos ?? 0;
        var doc = new PdfDocumento("Recibo de pagamento", Empresa(loja, logoJpeg), hoje, $"{f.Nome} — {de:dd/MM/yyyy} a {ate:dd/MM/yyyy}");
        doc.Secao("Funcionário").Campos(new (string, string)[] { ("NOME", f.Nome), ("CARGO", Ou(f.Cargo)), ("CPF", Ou(f.Cpf) == "—" ? "—" : f.CpfFormatado) }, 3);
        doc.Secao("Valores").Tabela(
            new[] { new ColunaPdf("Descrição", 4), new ColunaPdf("Valor", 2, AlinhamentoPdf.Direita) },
            new[] { new[] { "Salário combinado", Dinheiro.Formatar(salario) }, new[] { "Comissão sobre vendas", Dinheiro.Formatar(comissaoCentavos) } },
            new[] { "Total recebido", Dinheiro.Formatar(salario + comissaoCentavos) });
        doc.Assinaturas(new[] { "Funcionário", "Responsável" },
            $"Recebi de {Empresa(loja).Nome} a quantia de {Dinheiro.Formatar(salario + comissaoCentavos)}, referente ao período acima.");
        return doc.Gerar();
    }

    // ------------------------------------------------------------------ vendas do período (8.4)

    public static string NomeVendasDoPeriodo(DateTime de, DateTime ate) => $"vendas-do-periodo-{de:yyyy-MM-dd}_a_{ate:yyyy-MM-dd}.pdf";

    /// <summary>Vendas do período: números, vendas por dia, por forma de pagamento e a lista das vendas.</summary>
    public static byte[] VendasDoPeriodo(RelatorioVendas r, ConfiguracaoLoja loja, byte[]? logoJpeg = null, DateTime? emitidoEm = null)
    {
        var periodo = r.De.Date == r.Ate.Date ? r.De.ToString("dd/MM/yyyy", Br) : $"{r.De:dd/MM/yyyy} a {r.Ate:dd/MM/yyyy}";
        var doc = new PdfDocumento("Vendas do período", Empresa(loja, logoJpeg), emitidoEm, periodo);
        doc.Secao("Resumo").Campos(new (string, string)[]
        {
            ("VENDAS", r.QuantidadeVendas.ToString(Br)), ("TOTAL VENDIDO", Dinheiro.Formatar(r.TotalCentavos)),
            ("TICKET MÉDIO", Dinheiro.Formatar(r.TicketMedioCentavos)), ("DESCONTOS", Dinheiro.Formatar(r.DescontosCentavos)),
            ("CANCELADAS (NÃO SOMADAS)", r.QuantidadeCanceladas.ToString(Br))
        }, 3);
        if (r.PorDia.Count > 0)
        {
            var maior = Math.Max(1, r.PorDia.Max(d => d.TotalCentavos));
            doc.Secao("Por dia").Tabela(
                new[] { new ColunaPdf("Dia", 1.6), new ColunaPdf("Vendas", 1, AlinhamentoPdf.Centro), new ColunaPdf("Total", 1.8, AlinhamentoPdf.Direita), new ColunaPdf("", 3) },
                r.PorDia.OrderBy(d => d.Dia).Select(d => new[]
                {
                    d.Dia.ToString("ddd dd/MM", Br), d.Vendas.ToString(Br), Dinheiro.Formatar(d.TotalCentavos),
                    new string('|', (int)Math.Round(30.0 * d.TotalCentavos / maior))
                }));
        }
        if (r.PorForma.Count > 0)
            doc.Secao("Por forma de pagamento").Tabela(
                new[] { new ColunaPdf("Forma", 4), new ColunaPdf("Vendas", 1, AlinhamentoPdf.Centro), new ColunaPdf("Total", 2, AlinhamentoPdf.Direita) },
                r.PorForma.Select(f => new[] { SelecaoPagamento.Nome(f.Forma), f.Vendas.ToString(Br), Dinheiro.Formatar(f.TotalCentavos) }),
                new[] { "Total", r.QuantidadeVendas.ToString(Br), Dinheiro.Formatar(r.TotalCentavos) });
        doc.Secao("Vendas").Tabela(
            new[]
            {
                new ColunaPdf("Nº", 0.8), new ColunaPdf("Data", 1.8), new ColunaPdf("Operador", 2), new ColunaPdf("Pagamento", 2.2),
                new ColunaPdf("Total", 1.6, AlinhamentoPdf.Direita)
            },
            r.Vendas.OrderBy(v => v.DataHora).ThenBy(v => v.Id).Select(v => new[]
            {
                "#" + v.Id, v.DataHora.ToString("dd/MM HH:mm", Br), v.Operador ?? "",
                SelecaoPagamento.Resumo(v) + (v.Cancelada ? " (CANCELADA)" : ""), Dinheiro.Formatar(v.TotalCentavos)
            }));
        doc.Assinaturas(new[] { "Responsável", "Conferido por" });
        return doc.Gerar();
    }
}
