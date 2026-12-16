using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.Core.Importacao.Erp;

/// <summary>Quanto de cada coleção foi lido e o que aconteceu com cada documento.</summary>
public class ResumoColecaoErp
{
    public string Colecao { get; init; } = "";
    public int Lidos { get; set; }
    public int Novos { get; set; }
    public int Atualizados { get; set; }
    public int SemMudanca { get; set; }
    public int Ignorados { get; set; }
}

public class ResultadoImportacaoErp
{
    public List<ResumoColecaoErp> Colecoes { get; } = new();
    public List<string> Avisos { get; } = new();

    /// <summary>Total de documentos lidos no ERP = leituras cobradas no Firestore dele.</summary>
    public int Leituras => Colecoes.Sum(c => c.Lidos);
    public int Novos => Colecoes.Sum(c => c.Novos);
    public int Atualizados => Colecoes.Sum(c => c.Atualizados);
}

/// <summary>
/// Traz do Firebase do ERP para o SQLite: produtos (com a grade e o estoque), clientes, turnos de caixa e vendas.
/// Só lê o ERP, nunca grava nele. Para gastar poucas leituras, a primeira vez lê tudo e depois só o que foi criado ou
/// alterado desde a última vez (campo de data, em páginas). Importar duas vezes o mesmo documento atualiza o mesmo
/// registro; e o que não mudou (mesmo hash) nem é regravado. Vendas importadas NÃO mexem no estoque: o saldo vem do produto.
/// </summary>
public sealed class ImportadorErp
{
    public const int TamanhoPagina = 300;
    private const int LimiteMaximoPagina = 4800;
    private static readonly TimeSpan Folga = TimeSpan.FromMinutes(5);

    private readonly IDbContextFactory<PdvDbContext> _fabrica;
    private readonly IFonteErp _fonte;
    private readonly Func<DateTime> _agora;

    private readonly bool _usarCursores;

    /// <param name="usarCursores">
    /// false = lê tudo o que a fonte entrega e não lê nem grava os cursores de data (fonte que é um arquivo: o cursor do
    /// Firestore não pode andar por causa de um arquivo antigo, e o arquivo não deve ser filtrado por ele).
    /// </param>
    public ImportadorErp(IDbContextFactory<PdvDbContext> fabrica, IFonteErp fonte, Func<DateTime>? agora = null, bool usarCursores = true)
    {
        _usarCursores = usarCursores;
        _fabrica = fabrica;
        _fonte = fonte;
        _agora = agora ?? (() => DateTime.UtcNow);
    }

    private delegate Task<bool?> Aplicar(PdvDbContext db, DocumentoErp doc, ImportacaoErpItem? ligacao, ResultadoImportacaoErp r);

    /// <param name="soEssenciais">Só produtos, clientes e vendas (a busca de todo minuto). O resto (caixa, pedidos, financeiro, fábrica) muda pouco
    /// e fica para a busca completa de tempos em tempos: cada consulta custa pelo menos uma leitura no Firebase, mesmo sem nada novo.</param>
    public async Task<ResultadoImportacaoErp> ImportarAsync(CancellationToken ct = default, IProgress<string>? progresso = null, bool soEssenciais = false)
    {
        _progresso = progresso;
        var r = new ResultadoImportacaoErp();
        // Ordem importa: vendas apontam para produtos e clientes.
        await ColecaoAsync("produtos", new[] { "atualizadoEm" }, ProdutoAsync, r, ct);
        await ColecaoAsync("clientes", new[] { "atualizadoEm" }, ClienteAsync, r, ct);
        if (soEssenciais)
        {
            await ColecaoAsync("vendas", new[] { "criadoEm", "atualizadoEm" }, VendaAsync, r, ct);
            return r;
        }
        await ColecaoAsync("caixa_turnos", new[] { "criadoEm", "atualizadoEm" }, TurnoAsync, r, ct);
        await ColecaoAsync("vendas", new[] { "criadoEm", "atualizadoEm" }, VendaAsync, r, ct);
        await ColecaoAsync("contas_receber", new[] { "criadoEm", "atualizadoEm" }, TituloAsync, r, ct);
        await ColecaoAsync("pedidos", new[] { "criadoEm", "atualizadoEm" }, PedidoAsync, r, ct);
        await ColecaoAsync("transacoes_financeiras", new[] { "criadoEm", "atualizadoEm" }, TransacaoAsync, r, ct);
        // Fábrica: a matéria-prima e as ordens vêm antes das perdas, que apontam para as duas.
        await ColecaoAsync("materia_prima", new[] { "atualizadoEm" }, MateriaPrimaAsync, r, ct);
        await ColecaoAsync("ordens_producao", new[] { "criadoEm", "atualizadoEm" }, OrdemProducaoAsync, r, ct);
        await ColecaoAsync("perdas_producao", new[] { "criadoEm" }, PerdaProducaoAsync, r, ct);
        return r;
    }

    private IProgress<string>? _progresso;

    /// <summary>Só uma importação por vez (a manual da tela e a automática não podem mexer no banco juntas).</summary>
    public static readonly SemaphoreSlim TravaImportacao = new(1, 1);

    /// <summary>O registro daqui que o Nexus enviou ao ERP com este id (anotado como <c>enviado_*</c> pelo <see cref="EnviadorErp"/>).</summary>
    private static async Task<Guid?> GuidEnviadoAsync(PdvDbContext db, string colecao, string erpId)
    {
        var nome = "enviado_" + colecao;
        var item = await db.ImportacaoErp.AsNoTracking().FirstOrDefaultAsync(x => x.Colecao == nome && x.ErpId == erpId);
        return item?.EntidadeGuid;
    }

    private async Task ColecaoAsync(string colecao, string[] campos, Aplicar aplicar, ResultadoImportacaoErp r, CancellationToken ct)
    {
        _progresso?.Report($"Lendo {colecao} do ERP...");
        var resumo = new ResumoColecaoErp { Colecao = colecao };
        r.Colecoes.Add(resumo);
        var inicio = _agora();

        var leuTudo = false;
        foreach (var campo in campos)
        {
            if (!_usarCursores && campo != campos[0]) continue; // sem cursor uma leitura completa basta
            var chave = $"{colecao}:{campo}";
            DateTime? cursor;
            await using (var db = await _fabrica.CreateDbContextAsync(ct))
                cursor = !_usarCursores ? null : (await db.ImportacaoErpCursores.AsNoTracking().FirstOrDefaultAsync(c => c.Chave == chave, ct))?.Valor;

            var primeira = cursor is null;
            if (primeira && leuTudo) // a leitura completa deste campo já trouxe tudo: só marca o ponto de partida
            {
                await using var d = await _fabrica.CreateDbContextAsync(ct);
                await SalvarCursorAsync(d, chave, inicio - Folga, ct);
                await d.SaveChangesAsync(ct);
                continue;
            }
            if (primeira) leuTudo = true;
            var limite = TamanhoPagina;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var docs = await _fonte.LerAsync(colecao, campo, cursor, limite, ct);
                resumo.Lidos += docs.Count;
                _progresso?.Report($"{colecao}: {resumo.Lidos} documentos lidos...");

                // Nova posição: a maior data lida; sem nenhuma data (primeira leitura) vale "agora - folga".
                DateTime? maior = docs.Select(d => LerData(d.Campos, campo)).Where(x => x is not null).Max();
                var proximo = primeira ? (maior is { } m && m > inicio - Folga ? m : inicio - Folga) : maior ?? cursor;

                await using (var db = await _fabrica.CreateDbContextAsync(ct))
                {
                    await GravarPaginaAsync(db, colecao, docs, aplicar, resumo, r, ct);
                    if (_usarCursores) await SalvarCursorAsync(db, chave, proximo, ct);
                    await db.SaveChangesAsync(ct);
                }

                if (primeira || docs.Count < limite) break; // a primeira leitura traz a coleção toda, sem paginar
                if (proximo is { } p && cursor is { } c && p <= c) // página inteira com a mesma data: aumenta a página
                {
                    if (limite >= LimiteMaximoPagina) { r.Avisos.Add($"{colecao}: muitos documentos com a mesma data; parou em {p:u}."); break; }
                    limite = Math.Min(limite * 2, LimiteMaximoPagina);
                    continue;
                }
                cursor = proximo;
            }
        }
    }

    private async Task GravarPaginaAsync(PdvDbContext db, string colecao, IReadOnlyList<DocumentoErp> docs, Aplicar aplicar,
        ResumoColecaoErp resumo, ResultadoImportacaoErp r, CancellationToken ct)
    {
        // Um documento pode vir nas duas leituras (criadoEm e atualizadoEm); aqui vale o último da página.
        var unicos = docs.GroupBy(d => d.Id).Select(g => g.Last()).ToList();
        var ids = unicos.Select(d => d.Id).ToList();
        var ligacoes = await db.ImportacaoErp.Where(x => x.Colecao == colecao && ids.Contains(x.ErpId)).ToDictionaryAsync(x => x.ErpId, ct);

        foreach (var doc in unicos)
        {
            ligacoes.TryGetValue(doc.Id, out var ligacao);
            var hash = Hash(doc.Campos);
            if (ligacao is not null && ligacao.Hash == hash) { resumo.SemMudanca++; continue; }
            // O que este PC mesmo enviou (caixa, financeiro, pedidos, fábrica) não entra de novo como se fosse de outro.
            if (ligacao is null && EnviadorErp.ColecoesDeGestao.Contains(colecao) && await GuidEnviadoAsync(db, colecao, doc.Id) is not null) { resumo.SemMudanca++; continue; }

            bool? novo;
            try { novo = await aplicar(db, doc, ligacao, r); }
            catch (Exception ex) when (ex is FormatException or InvalidOperationException or ArgumentException)
            {
                r.Avisos.Add($"{colecao}/{doc.Id}: ignorado ({ex.Message})");
                resumo.Ignorados++;
                continue;
            }
            if (novo is null) { resumo.Ignorados++; continue; }

            if (ligacao is null)
            {
                db.ImportacaoErp.Add(new ImportacaoErpItem { Colecao = colecao, ErpId = doc.Id, EntidadeGuid = UltimoGuid, Hash = hash, ImportadoEm = _agora() });
                resumo.Novos++;
            }
            else
            {
                ligacao.EntidadeGuid = UltimoGuid; // se o registro daqui sumiu, foi recriado
                ligacao.Hash = hash;
                ligacao.ImportadoEm = _agora();
                resumo.Atualizados++;
            }
        }
    }

    /// <summary>Guid do registro criado pelo último <c>aplicar</c> (cada aplicador o informa aqui).</summary>
    private Guid UltimoGuid { get; set; }

    private static async Task SalvarCursorAsync(PdvDbContext db, string chave, DateTime? valor, CancellationToken ct)
    {
        if (valor is null) return;
        var atual = await db.ImportacaoErpCursores.FirstOrDefaultAsync(c => c.Chave == chave, ct);
        if (atual is null) db.ImportacaoErpCursores.Add(new ImportacaoErpCursor { Chave = chave, Valor = valor.Value });
        else if (valor > atual.Valor) atual.Valor = valor.Value;
    }

    // ------------------------------------------------------------------ produtos

    private async Task<bool?> ProdutoAsync(PdvDbContext db, DocumentoErp doc, ImportacaoErpItem? ligacao, ResultadoImportacaoErp r)
    {
        var c = doc.Campos;
        var nome = Texto(c, "nome");
        if (nome is null) return null;

        Produto? p = ligacao is null ? null : await db.Produtos.Include(x => x.Tamanhos).FirstOrDefaultAsync(x => x.Guid == ligacao.EntidadeGuid);
        // Produto que o próprio Nexus enviou ao ERP: volta para o mesmo registro daqui, nunca vira um segundo produto.
        if (p is null && ligacao is null && await GuidEnviadoAsync(db, "produtos", doc.Id) is { } enviado)
            p = await db.Produtos.Include(x => x.Tamanhos).FirstOrDefaultAsync(x => x.Guid == enviado);
        // Produto que já existe aqui (cadastrado à mão ou por CSV) e ainda não foi ligado ao ERP: liga em vez de criar outro igual.
        if (p is null && ligacao is null) p = await AcharProdutoLocalAsync(db, nome, Texto(c, "referencia"), Texto(c, "codigoBarras"));
        var novo = p is null;
        if (novo)
        {
            p = new Produto { Guid = Guid.NewGuid() };
            db.Produtos.Add(p);
        }

        p!.Nome = nome;
        p.Categoria = Texto(c, "categoria");
        p.Referencia = Texto(c, "referencia");
        p.PrecoVendaCentavos = Centavos(c, "precoVarejo");
        p.PrecoAtacadoCentavos = Centavos(c, "precoAtacado");
        p.PrecoCustoCentavos = Centavos(c, "custoUnitario");
        p.Ativo = Booleano(c, "ativo") ?? true;
        p.Sobra = Booleano(c, "sobra") ?? p.Sobra; // sobra da loja: só a marca da lista, continua estoque normal

        var codigo = Texto(c, "codigoBarras");
        if (codigo is not null && (db.Produtos.Local.Any(x => x.CodigoBarras == codigo && x.Guid != p.Guid)
                                   || await db.Produtos.AnyAsync(x => x.CodigoBarras == codigo && x.Guid != p.Guid)))
        {
            r.Avisos.Add($"produtos/{doc.Id}: código de barras {codigo} já pertence a outro produto; importado sem código.");
            codigo = null;
        }
        p.CodigoBarras = codigo;

        // Grade: cada tamanho com o seu estoque. Sem grade, o saldo total vai para "Sem tamanho".
        var grade = new Dictionary<string, int>();
        if (c["gradeTamanhos"] is JsonObject g)
            foreach (var (tam, qtd) in g) grade[tam.Trim()] = Math.Max(0, (int)Math.Round(Numero(qtd)));
        if (grade.Count == 0) grade[Tamanhos.SemTamanho] = Math.Max(0, (int)Math.Round(Numero(c["estoqueTotal"])));

        // Cada mudança de saldo vira uma movimentação (o extrato do produto precisa explicar de onde veio o estoque).
        void Registrar(ProdutoTamanho linha, int novoSaldo)
        {
            var delta = novoSaldo - linha.Estoque;
            linha.Estoque = novoSaldo;
            if (delta == 0) return;
            db.Movimentacoes.Add(new MovimentacaoEstoque
            {
                Produto = p, DataHora = _agora().ToLocalTime(), Tipo = novo ? TipoMovimentacao.Entrada : TipoMovimentacao.Correcao,
                Quantidade = delta, Tamanho = linha.Tamanho, Motivo = novo ? "Importação do ERP (estoque inicial)" : "Importação do ERP (saldo atualizado)"
            });
        }

        var temTamanhoReal = grade.Keys.Any(k => !string.Equals(k, Tamanhos.SemTamanho, StringComparison.OrdinalIgnoreCase));
        foreach (var antigo in p.Tamanhos.Where(t => !grade.ContainsKey(t.Tamanho) && (!t.EhSemTamanho || temTamanhoReal)).ToList())
            Registrar(antigo, 0); // tamanho que sumiu no ERP (ou "Sem tamanho" quando o ERP já tem grade): zera, não apaga, pode haver venda no histórico
        foreach (var (tam, qtd) in grade)
        {
            var linha = p.Tamanhos.FirstOrDefault(t => t.Tamanho == tam);
            if (linha is null) { linha = new ProdutoTamanho { Tamanho = tam, Estoque = 0 }; p.Tamanhos.Add(linha); }
            Registrar(linha, qtd);
        }
        if (!p.Tamanhos.Any(t => t.EhSemTamanho)) p.Tamanhos.Add(new ProdutoTamanho { Tamanho = Tamanhos.SemTamanho, Estoque = 0 }); // todo produto tem esta linha
        p.EstoqueAtual = p.Tamanhos.Sum(t => t.Estoque);

        UltimoGuid = p.Guid;
        return novo;
    }

    /// <summary>
    /// Procura aqui o produto que o ERP está trazendo, entre os que ainda não têm ligação com o ERP:
    /// pelo código de barras; senão pelo mesmo nome e referência; senão pelo mesmo nome quando um dos lados não tem referência.
    /// </summary>
    private static async Task<Produto?> AcharProdutoLocalAsync(PdvDbContext db, string nome, string? referencia, string? codigo)
    {
        var ligados = db.ImportacaoErp.Where(x => x.Colecao == "produtos").Select(x => x.EntidadeGuid);
        var livres = db.Produtos.Include(x => x.Tamanhos).Where(x => !ligados.Contains(x.Guid));

        if (codigo is not null)
        {
            var porCodigo = await livres.FirstOrDefaultAsync(x => x.CodigoBarras == codigo);
            if (porCodigo is not null) return porCodigo;
        }

        var nomeMin = nome.Trim().ToLower();
        var mesmoNome = await livres.Where(x => x.Nome.ToLower() == nomeMin).ToListAsync();
        var refMin = referencia?.Trim().ToLower();
        var igualNomeERef = mesmoNome.FirstOrDefault(x => refMin is not null && (x.Referencia ?? "").Trim().ToLower() == refMin);
        if (igualNomeERef is not null) return igualNomeERef;
        return mesmoNome.FirstOrDefault(x => refMin is null || string.IsNullOrWhiteSpace(x.Referencia));
    }

    // ------------------------------------------------------------------ clientes

    private async Task<bool?> ClienteAsync(PdvDbContext db, DocumentoErp doc, ImportacaoErpItem? ligacao, ResultadoImportacaoErp r)
    {
        var c = doc.Campos;
        var nome = Texto(c, "nome");
        if (nome is null) return null;

        Cliente? cli = ligacao is null ? null : await db.Clientes.FirstOrDefaultAsync(x => x.Guid == ligacao.EntidadeGuid);
        if (cli is null && ligacao is null && await GuidEnviadoAsync(db, "clientes", doc.Id) is { } enviado) // cliente que o Nexus enviou
            cli = await db.Clientes.FirstOrDefaultAsync(x => x.Guid == enviado);
        var novo = cli is null;
        if (novo)
        {
            cli = new Cliente { DataCadastro = LerData(c, "criadoEm")?.ToLocalTime() ?? _agora().ToLocalTime() };
            db.Clientes.Add(cli);
        }
        cli!.Nome = nome;
        cli.Documento = Texto(c, "documento");
        cli.Telefone = Texto(c, "telefone");
        cli.Cidade = Texto(c, "cidade") ?? cli.Cidade;
        cli.Estado = (Texto(c, "estado") ?? cli.Estado)?.Trim().ToUpperInvariant();
        cli.Endereco = Texto(c, "endereco") ?? cli.Endereco;
        cli.InscricaoEstadual = Texto(c, "inscricaoEstadual") ?? cli.InscricaoEstadual;
        cli.LimiteCreditoCentavos = Centavos(c, "limiteCredito");
        cli.Ativo = Booleano(c, "ativo") ?? true;

        UltimoGuid = cli.Guid;
        return novo;
    }

    // ------------------------------------------------------------------ turnos de caixa

    private async Task<bool?> TurnoAsync(PdvDbContext db, DocumentoErp doc, ImportacaoErpItem? ligacao, ResultadoImportacaoErp r)
    {
        var c = doc.Campos;
        var aberto = DataLocal(c, "abertoEm") ?? LerData(c, "criadoEm")?.ToLocalTime();
        if (aberto is null) return null;

        TurnoCaixa? t = ligacao is null ? null : await db.TurnosCaixa.FirstOrDefaultAsync(x => x.Guid == ligacao.EntidadeGuid);
        var novo = t is null;
        if (novo) { t = new TurnoCaixa(); db.TurnosCaixa.Add(t); }
        t!.DataAbertura = aberto.Value;
        t.TrocoInicialCentavos = Centavos(c, "trocoInicial");
        t.Operador = Texto(c, "operador");
        t.DataFechamento = Texto(c, "status") == "aberto" ? null : DataLocal(c, "fechadoEm");

        // A conferência do fechamento (vem de outro Nexus): entra uma vez.
        if (c["conferencia"] is JsonObject f && t.DataFechamento is { } fechado)
        {
            await db.SaveChangesAsync(); // precisa do Id do turno
            if (!await db.Set<FechamentoCaixa>().AnyAsync(x => x.TurnoId == t.Id))
                db.Set<FechamentoCaixa>().Add(new FechamentoCaixa
                {
                    TurnoId = t.Id, DataHora = DataLocal(f, "quando") ?? fechado, Operador = Texto(f, "operador"), Observacao = Texto(f, "observacao"),
                    EsperadoDinheiroCentavos = Centavos(f, "esperadoDinheiro"), ConferidoDinheiroCentavos = Centavos(f, "conferidoDinheiro"),
                    EsperadoCartaoCentavos = Centavos(f, "esperadoCartao"), ConferidoCartaoCentavos = Centavos(f, "conferidoCartao"),
                    EsperadoPixCentavos = Centavos(f, "esperadoPix"), ConferidoPixCentavos = Centavos(f, "conferidoPix")
                });
        }

        UltimoGuid = t.Guid;
        return novo;
    }

    // ------------------------------------------------------------------ vendas

    private async Task<bool?> VendaAsync(PdvDbContext db, DocumentoErp doc, ImportacaoErpItem? ligacao, ResultadoImportacaoErp r)
    {
        var c = doc.Campos;
        var cancelada = Texto(c, "status") == "cancelada";

        if (ligacao is not null) // venda já importada: só pode ter mudado o cancelamento
        {
            var existente = await db.Vendas.FirstOrDefaultAsync(v => v.Guid == ligacao.EntidadeGuid);
            if (existente is null) return null;
            AplicarCancelamento(existente, c, cancelada);
            if (cancelada) await AnotarCancelamentoRecebidoAsync(db, existente.Guid);
            UltimoGuid = existente.Guid;
            return false;
        }

        // Venda que o próprio Nexus enviou ao ERP já existe aqui: trazê-la de volta a duplicaria. Só o cancelamento feito em
        // outro PC (ou no celular) precisa chegar: marca a venda daqui como cancelada (o estoque vem pelo produto).
        if (await GuidEnviadoAsync(db, "vendas", doc.Id) is { } guidMinha)
        {
            if (!cancelada) return null;
            var minha = await db.Vendas.FirstOrDefaultAsync(v => v.Guid == guidMinha);
            if (minha is null) return null;
            var jaEstava = minha.Cancelada;
            AplicarCancelamento(minha, c, true);
            await AnotarCancelamentoRecebidoAsync(db, minha.Guid);
            if (jaEstava) return null;
            UltimoGuid = minha.Guid;
            return false;
        }

        var forma = Forma(Texto(c, "formaPagamento"));
        if (forma is null)
        {
            r.Avisos.Add($"vendas/{doc.Id}: forma de pagamento \"{Texto(c, "formaPagamento")}\" não reconhecida; venda ignorada.");
            return null;
        }
        if (c["itens"] is not JsonArray itens || itens.Count == 0) return null;
        var quando = DataLocal(c, "dataHoraVenda") ?? LerData(c, "criadoEm")?.ToLocalTime();
        if (quando is null) return null;

        var venda = new Venda
        {
            DataHora = quando.Value,
            TabelaPreco = Texto(c, "tipoVenda") == "atacado" ? TabelaPreco.Atacado : TabelaPreco.Varejo,
            FormaPagamento = forma.Value,
            Operador = Texto(c, "operador"),
        };

        var info = c["infoPagamento"] as JsonObject;
        venda.Parcelas = Math.Clamp((int)Math.Round(Numero(info?["parcelas"])), 1, 4);
        if (info?["valorEntregue"] is { } entregue && forma == FormaPagamento.Dinheiro) venda.ValorRecebidoCentavos = Reais(entregue);
        venda.TrocoCentavos = Reais(info?["troco"]);

        foreach (var node in itens.OfType<JsonObject>())
        {
            var produtoId = await ProdutoLocalAsync(db, Texto(node, "id"), Texto(node, "nome") ?? "Produto", r);
            if (produtoId is null) continue;
            var qtd = (int)Math.Round(Numero(node["quantidade"]));
            if (qtd <= 0) continue;
            var preco = Centavos(node, "precoUnitario");
            var subtotalItem = node["subtotal"] is null ? preco * qtd : Centavos(node, "subtotal");
            venda.Itens.Add(new ItemVenda
            {
                ProdutoId = produtoId.Value,
                NomeProduto = Texto(node, "nome") ?? "Produto",
                Tamanho = Texto(node, "tamanho") ?? Tamanhos.SemTamanho,
                PrecoUnitarioCentavos = preco,
                Quantidade = qtd,
                TotalCentavos = subtotalItem,
                BaixouEstoque = c["semBaixaEstoque"] is not JsonValue sb || !sb.GetValue<bool>()
            });
        }
        if (venda.Itens.Count == 0) return null;

        var soma = venda.Itens.Sum(i => i.TotalCentavos);
        venda.TotalCentavos = c["total"] is null ? soma : Centavos(c, "total");
        venda.SubtotalCentavos = c["subtotal"] is null ? soma : Centavos(c, "subtotal");
        // Desconto como o ERP gravou; o que sobra acima de "subtotal - desconto" é o acréscimo do crédito.
        venda.DescontoCentavos = c["desconto"] is null ? Math.Max(0, venda.SubtotalCentavos - venda.TotalCentavos) : Math.Clamp(Centavos(c, "desconto"), 0, venda.SubtotalCentavos);
        venda.AcrescimoCentavos = Math.Max(0, venda.TotalCentavos - (venda.SubtotalCentavos - venda.DescontoCentavos));

        var clienteErp = (c["cliente"] as JsonObject) is { } cl ? Texto(cl, "id") : null;
        if (clienteErp is not null)
        {
            var ligCliente = await db.ImportacaoErp.AsNoTracking().FirstOrDefaultAsync(x => x.Colecao == "clientes" && x.ErpId == clienteErp);
            if (ligCliente is not null) venda.ClienteId = (await db.Clientes.AsNoTracking().FirstOrDefaultAsync(x => x.Guid == ligCliente.EntidadeGuid))?.Id;
        }
        AplicarCancelamento(venda, c, cancelada);

        db.Vendas.Add(venda);
        UltimoGuid = venda.Guid;
        return true;
    }

    /// <summary>
    /// Venda que a nuvem cancelou: fica anotada como "cancelamento já recebido", para o envio não devolver esse cancelamento à nuvem
    /// (devolveria o estoque duas vezes).
    /// </summary>
    private async Task AnotarCancelamentoRecebidoAsync(PdvDbContext db, Guid guid)
    {
        var erpId = guid.ToString("D");
        if (await db.ImportacaoErp.AnyAsync(x => x.Colecao == "enviado_cancelamentos" && x.ErpId == erpId)) return;
        db.ImportacaoErp.Add(new ImportacaoErpItem { Colecao = "enviado_cancelamentos", ErpId = erpId, EntidadeGuid = guid, Hash = "recebido", ImportadoEm = _agora().ToUniversalTime() });
    }

    private static void AplicarCancelamento(Venda v, JsonObject c, bool cancelada)
    {
        if (!cancelada) return; // a nuvem nunca "descancela": uma venda cancelada aqui (e ainda não enviada) continua cancelada
        v.Cancelada = true;
        v.DataCancelamento = DataLocal(c, "canceladoEm") ?? v.DataCancelamento;
        v.MotivoCancelamento = Texto(c, "motivoCancelamento") ?? v.MotivoCancelamento ?? "Cancelada no ERP";
        v.CanceladoPor = Texto(c, "canceladoPor") ?? v.CanceladoPor;
        v.EstoqueDevolvido = Booleano(c, "estoqueRestaurado") ?? false;
    }

    /// <summary>Id do produto aqui. Se o produto não existe mais no ERP, cria um inativo só para o histórico da venda.</summary>
    private async Task<int?> ProdutoLocalAsync(PdvDbContext db, string? erpId, string nome, ResultadoImportacaoErp r)
    {
        if (erpId is null) return null;
        var lig = db.ImportacaoErp.Local.FirstOrDefault(x => x.Colecao == "produtos" && x.ErpId == erpId)
                  ?? await db.ImportacaoErp.FirstOrDefaultAsync(x => x.Colecao == "produtos" && x.ErpId == erpId);
        if (lig is not null)
        {
            var existente = db.Produtos.Local.FirstOrDefault(x => x.Guid == lig.EntidadeGuid)
                            ?? await db.Produtos.FirstOrDefaultAsync(x => x.Guid == lig.EntidadeGuid);
            if (existente is not null)
            {
                if (existente.Id == 0) { await db.SaveChangesAsync(); } // produto novo da mesma página: precisa do Id
                return existente.Id;
            }
        }

        var p = new Produto { Nome = nome, Ativo = false, Tamanhos = { new ProdutoTamanho { Tamanho = Tamanhos.SemTamanho, Estoque = 0 } } };
        db.Produtos.Add(p);
        await db.SaveChangesAsync();
        db.ImportacaoErp.Add(new ImportacaoErpItem { Colecao = "produtos", ErpId = erpId, EntidadeGuid = p.Guid, Hash = "historico", ImportadoEm = _agora() });
        r.Avisos.Add($"Produto {erpId} ({nome}) não está mais no ERP; criado inativo só para o histórico das vendas.");
        return p.Id;
    }

    // ------------------------------------------------------------------ pagamentos de dívidas (contas_receber)

    /// <summary>
    /// A dívida aqui é "vendas a prazo - pagamentos". As vendas a prazo já vieram em <c>vendas</c>; do título só interessam os
    /// pagamentos recebidos, que viram <see cref="PagamentoCliente"/> (um por entrada do histórico). Pagamento estornado no ERP
    /// deixa de existir aqui (o registro importado é removido). Título sem venda de origem (saldo anterior) não tem
    /// onde entrar na dívida daqui e fica de fora, com aviso.
    /// </summary>
    private async Task<bool?> TituloAsync(PdvDbContext db, DocumentoErp doc, ImportacaoErpItem? ligacao, ResultadoImportacaoErp r)
    {
        var c = doc.Campos;
        UltimoGuid = ligacao?.EntidadeGuid ?? Guid.NewGuid();

        var vendaErp = Texto(c, "origemVendaId");
        var clienteErp = c["cliente"] is JsonObject cl ? Texto(cl, "id") : null;
        var ligVenda = vendaErp is null ? null : await db.ImportacaoErp.AsNoTracking().FirstOrDefaultAsync(x => x.Colecao == "vendas" && x.ErpId == vendaErp);
        var ligCliente = clienteErp is null ? null : await db.ImportacaoErp.AsNoTracking().FirstOrDefaultAsync(x => x.Colecao == "clientes" && x.ErpId == clienteErp);
        if (ligVenda is null || ligCliente is null)
        {
            r.Avisos.Add($"contas_receber/{doc.Id}: sem venda ou cliente importados (saldo anterior ou venda ignorada); fica fora da dívida daqui.");
            return null;
        }
        var clienteId = (await db.Clientes.AsNoTracking().FirstOrDefaultAsync(x => x.Guid == ligCliente.EntidadeGuid))?.Id;
        var vendaCancelada = await db.Vendas.AsNoTracking().AnyAsync(v => v.Guid == ligVenda.EntidadeGuid && v.Cancelada);
        if (clienteId is null) return null;

        var historico = c["historicoPagamentos"] as JsonArray ?? new JsonArray();
        var i = 0;
        foreach (var entrada in historico.OfType<JsonObject>())
        {
            var id = Texto(entrada, "id") ?? $"{doc.Id}#{i}";
            i++;
            var valor = Centavos(entrada, "valor");
            var vale = !vendaCancelada && Texto(c, "status") != "cancelado" && Booleano(entrada, "estornado") != true && valor > 0;

            var lig = db.ImportacaoErp.Local.FirstOrDefault(x => x.Colecao == PagamentosDivida && x.ErpId == id)
                      ?? await db.ImportacaoErp.FirstOrDefaultAsync(x => x.Colecao == PagamentosDivida && x.ErpId == id);
            if (vale && lig is null)
            {
                var forma = Forma(Texto(entrada, "forma"));
                if (forma is null or FormaPagamento.APrazo)
                {
                    r.Avisos.Add($"contas_receber/{doc.Id}: forma de recebimento \"{Texto(entrada, "forma")}\" não reconhecida; gravada como dinheiro.");
                    forma = FormaPagamento.Dinheiro;
                }
                var pagamento = new PagamentoCliente
                {
                    ClienteId = clienteId.Value, DataHora = DataDoPagamento(entrada) ?? _agora().ToLocalTime(), ValorCentavos = valor,
                    Forma = forma.Value, Observacao = Texto(entrada, "observacao"), Operador = Texto(entrada, "operador")
                };
                db.PagamentosCliente.Add(pagamento);
                db.ImportacaoErp.Add(new ImportacaoErpItem { Colecao = PagamentosDivida, ErpId = id, EntidadeGuid = pagamento.Guid, Hash = "pagamento", ImportadoEm = _agora() });
            }
            else if (!vale && lig is not null)
            {
                var existente = await db.PagamentosCliente.FirstOrDefaultAsync(p => p.Guid == lig.EntidadeGuid);
                if (existente is not null) db.PagamentosCliente.Remove(existente);
                db.ImportacaoErp.Remove(lig);
                r.Avisos.Add($"contas_receber/{doc.Id}: pagamento de {TextoBr.Numero(valor / 100m)} foi estornado ou cancelado no ERP; removido daqui.");
            }
        }
        return ligacao is null;
    }

    private const string PagamentosDivida = "pagamentos_divida";

    private static DateTime? DataDoPagamento(JsonObject entrada)
    {
        var data = Texto(entrada, "data");
        if (data is null) return null;
        var texto = Texto(entrada, "hora") is { } h ? $"{data} {h}" : data;
        return DateTime.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    // ------------------------------------------------------------------ pedidos (atacado, WhatsApp, catálogo, venda a prazo)

    private async Task<bool?> PedidoAsync(PdvDbContext db, DocumentoErp doc, ImportacaoErpItem? ligacao, ResultadoImportacaoErp r)
    {
        var c = doc.Campos;
        var status = StatusDoPedido(Texto(c, "status"));
        var agora = _agora().ToLocalTime(); // o Pedido guarda a hora local

        Pedido? p = ligacao is null ? null : await db.Pedidos.Include(x => x.Historico).FirstOrDefaultAsync(x => x.Guid == ligacao.EntidadeGuid);
        if (p is not null)
        {
            if (p.Status != status)
            {
                p.Status = status;
                p.Historico.Add(new EventoPedido { Status = status, DataHora = agora, Operador = "Importado do ERP", Observacao = "Mudança de etapa no ERP" });
            }
            p.MotivoCancelamento = status == StatusPedido.Cancelado ? Texto(c, "motivoCancelamento") ?? p.MotivoCancelamento ?? "Cancelado no ERP" : p.MotivoCancelamento;
            p.AtualizadoEm = agora;
            UltimoGuid = p.Guid;
            return false;
        }

        var cliente = c["cliente"] as JsonObject;
        var clienteErp = cliente is null ? null : Texto(cliente, "id");
        int? clienteId = null;
        if (clienteErp is not null)
        {
            var lig = await db.ImportacaoErp.AsNoTracking().FirstOrDefaultAsync(x => x.Colecao == "clientes" && x.ErpId == clienteErp);
            if (lig is not null) clienteId = (await db.Clientes.AsNoTracking().FirstOrDefaultAsync(x => x.Guid == lig.EntidadeGuid))?.Id;
        }
        int? vendaId = null;
        if (Texto(c, "vendaId") is { } vendaErp)
        {
            var lig = await db.ImportacaoErp.AsNoTracking().FirstOrDefaultAsync(x => x.Colecao == "vendas" && x.ErpId == vendaErp);
            if (lig is not null) vendaId = (await db.Vendas.AsNoTracking().FirstOrDefaultAsync(x => x.Guid == lig.EntidadeGuid))?.Id;
        }

        var criado = DataLocal(c, "criadoEm") ?? agora;
        p = new Pedido
        {
            Numero = Texto(c, "numeroPedido") ?? $"ERP-{doc.Id}",
            ClienteId = clienteId,
            ClienteNome = (cliente is null ? null : Texto(cliente, "nome")) ?? "Consumidor final",
            ClienteTelefone = cliente is null ? null : Texto(cliente, "telefone"),
            Origem = OrigemDoPedido(Texto(c, "origem")),
            Status = status,
            TotalCentavos = Centavos(c, "total"),
            Observacao = Texto(c, "observacoes"),
            VendaId = vendaId,
            CriadoEm = criado,
            AtualizadoEm = DataLocal(c, "atualizadoEm") ?? criado,
            MotivoCancelamento = status == StatusPedido.Cancelado ? Texto(c, "motivoCancelamento") ?? "Cancelado no ERP" : null
        };
        foreach (var item in (c["itens"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
        {
            var qtd = (int)Math.Round(Numero(item["quantidade"]));
            if (qtd <= 0) continue;
            int? produtoId = null;
            if (Texto(item, "id") is { } pErp)
            {
                var lig = await db.ImportacaoErp.AsNoTracking().FirstOrDefaultAsync(x => x.Colecao == "produtos" && x.ErpId == pErp);
                if (lig is not null) produtoId = (await db.Produtos.AsNoTracking().FirstOrDefaultAsync(x => x.Guid == lig.EntidadeGuid))?.Id;
            }
            p.Itens.Add(new ItemPedido
            {
                ProdutoId = produtoId, Nome = Texto(item, "nome") ?? "Item", Tamanho = Texto(item, "tamanho") ?? Tamanhos.SemTamanho,
                Quantidade = qtd, PrecoUnitarioCentavos = Centavos(item, "precoUnitario")
            });
        }
        p.Historico.Add(new EventoPedido { Status = status, DataHora = criado, Operador = "Importado do ERP", Observacao = "Pedido importado do ERP" });
        db.Pedidos.Add(p);
        UltimoGuid = p.Guid;
        return true;
    }

    // ------------------------------------------------------------------ gastos, entradas e movimentos do caixa

    /// <summary>
    /// As "transações financeiras" do ERP: movimentos de dinheiro da gaveta (sangria, reforço, despesa, entrada avulsa) que
    /// pertencem a um turno importado viram movimentos do caixa; o resto (gastos e entradas do Financeiro) vira lançamento.
    /// Retirada e reforço sem turno são só troca de lugar do dinheiro: ficam de fora, com aviso.
    /// </summary>
    private async Task<bool?> TransacaoAsync(PdvDbContext db, DocumentoErp doc, ImportacaoErpItem? ligacao, ResultadoImportacaoErp r)
    {
        var c = doc.Campos;
        var valor = Centavos(c, "valor");
        if (valor <= 0) return null;
        var status = Texto(c, "status")?.ToLowerInvariant() ?? "concluido";
        var natureza = Texto(c, "natureza");
        var entrada = Texto(c, "tipo") == "entrada";
        var agora = _agora().ToLocalTime();
        var dia = Texto(c, "data") is { } d && DateTime.TryParse(d, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dd)
            ? dd : DataLocal(c, "criadoEm") ?? agora;
        var quando = Texto(c, "hora") is { } h && TimeSpan.TryParse(h, CultureInfo.InvariantCulture, out var hh) ? dia.Date + hh : dia;

        // movimento da gaveta, em um turno que já veio do ERP
        int? turnoId = null;
        if (Texto(c, "origem") == "caixa" && Texto(c, "turnoId") is { } turnoErp && Booleano(c, "afetaGaveta") == true)
        {
            var lig = await db.ImportacaoErp.AsNoTracking().FirstOrDefaultAsync(x => x.Colecao == "caixa_turnos" && x.ErpId == turnoErp);
            if (lig is not null) turnoId = (await db.TurnosCaixa.AsNoTracking().FirstOrDefaultAsync(x => x.Guid == lig.EntidadeGuid))?.Id;
        }

        if (turnoId is int turno)
        {
            if (status is "cancelado" or "estornado") return null;
            var tipo = natureza switch
            {
                "retirada" => TipoMovimentoCaixa.Sangria,
                "reforco" => TipoMovimentoCaixa.Reforco,
                "despesa" or "devolucao" => TipoMovimentoCaixa.Despesa,
                _ => entrada ? TipoMovimentoCaixa.EntradaAvulsa : TipoMovimentoCaixa.Despesa
            };
            var m = ligacao is null ? null : await db.MovimentosCaixa.FirstOrDefaultAsync(x => x.Guid == ligacao.EntidadeGuid);
            var novoMov = m is null;
            if (novoMov) { m = new MovimentoCaixa(); db.MovimentosCaixa.Add(m); }
            m!.TurnoId = turno;
            m.DataHora = quando;
            m.Tipo = tipo;
            m.ValorCentavos = valor;
            m.Descricao = Texto(c, "descricao");
            UltimoGuid = m.Guid;
            return novoMov;
        }

        if (Texto(c, "interno") is "true" || Booleano(c, "interno") == true)
        {
            r.Avisos.Add($"transacoes_financeiras/{doc.Id}: {natureza ?? "movimento interno"} sem turno importado ficou de fora (só troca o dinheiro de lugar).");
            return null;
        }

        var l = ligacao is null ? null : await db.Lancamentos.FirstOrDefaultAsync(x => x.Guid == ligacao.EntidadeGuid);
        var novo = l is null;
        if (novo) { l = new Lancamento { CriadoEm = DataLocal(c, "criadoEm") ?? agora }; db.Lancamentos.Add(l); }

        l!.Tipo = entrada ? TipoLancamento.Receita : TipoLancamento.Despesa;
        l.Descricao = Texto(c, "descricao") ?? Texto(c, "categoria") ?? "Importado do ERP";
        l.Categoria = Texto(c, "categoria");
        l.Contraparte = Texto(c, "fornecedorOuCliente");
        l.ValorCentavos = valor;
        l.Vencimento = dia.Date;
        l.PagoEm = status is "pendente" ? null
            : Texto(c, "pagoEm") is { } pg && DateTime.TryParse(pg, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dp) ? dp : dia.Date;
        if (c["classificacao"] is not null) l.Classificacao = (ClassificacaoLancamento)(int)Numero(c["classificacao"]);
        l.FormaPagamento = Texto(c, "formaPagamento")?.ToLowerInvariant() switch
        {
            "dinheiro" => FormaPagamento.Dinheiro,
            "pix" => FormaPagamento.Pix,
            "cartao_debito" or "debito" => FormaPagamento.CartaoDebito,
            "cartao_credito" or "credito" => FormaPagamento.CartaoCredito,
            "cheque" => FormaPagamento.Cheque,
            _ => null
        };
        l.Observacao = Texto(c, "observacoes");
        l.Operador = Texto(c, "responsavel") ?? "Importado do ERP";
        var cancelado = status is "cancelado" or "estornado";
        l.Cancelado = cancelado;
        l.MotivoCancelamento = cancelado ? Texto(c, "motivoCancelamento") ?? "Cancelado no ERP" : null;
        l.CanceladoEm = cancelado ? DataLocal(c, "atualizadoEm") ?? agora : null;
        UltimoGuid = l.Guid;
        return novo;
    }

    // ------------------------------------------------------------------ fábrica

    private async Task<bool?> MateriaPrimaAsync(PdvDbContext db, DocumentoErp doc, ImportacaoErpItem? ligacao, ResultadoImportacaoErp r)
    {
        var c = doc.Campos;
        var nome = Texto(c, "nome");
        if (nome is null) return null;

        var m = ligacao is null ? null : await db.MateriasPrimas.FirstOrDefaultAsync(x => x.Guid == ligacao.EntidadeGuid);
        var novo = m is null;
        if (novo) { m = new MateriaPrima(); db.MateriasPrimas.Add(m); }

        m!.Nome = nome;
        m.Tipo = Texto(c, "tipo") ?? "";
        m.Unidade = Texto(c, "unidade") ?? "un";
        m.EstoqueAtual = (decimal)Numero(c["estoqueAtual"]);
        m.EstoqueMinimo = (decimal)Numero(c["estoqueMinimo"]);
        m.CustoUnitarioCentavos = Centavos(c, "custoUnitario");
        m.Fornecedor = Texto(c, "fornecedor");
        m.Localizacao = Texto(c, "localizacao");
        UltimoGuid = m.Guid;
        return novo;
    }

    private async Task<bool?> OrdemProducaoAsync(PdvDbContext db, DocumentoErp doc, ImportacaoErpItem? ligacao, ResultadoImportacaoErp r)
    {
        var c = doc.Campos;
        var modelo = Texto(c, "modelo");
        if (modelo is null) return null;
        var agora = _agora().ToLocalTime();

        var o = ligacao is null ? null : await db.OrdensProducao.Include(x => x.Grade).FirstOrDefaultAsync(x => x.Guid == ligacao.EntidadeGuid);
        var novo = o is null;
        if (novo)
        {
            o = new OrdemProducao { CriadoEm = DataLocal(c, "criadoEm") ?? agora };
            db.OrdensProducao.Add(o);
        }

        var codigo = Texto(c, "codigoOP") ?? $"ERP-{doc.Id}";
        // O código é único aqui; o do ERP é sorteado e pode repetir. Se já existe outro igual, ganha um sufixo.
        if (await db.OrdensProducao.AnyAsync(x => x.Codigo == codigo && x.Guid != o!.Guid) || db.OrdensProducao.Local.Any(x => x != o && x.Codigo == codigo))
            codigo = $"{codigo}-{doc.Id[..Math.Min(4, doc.Id.Length)]}";
        o!.Codigo = codigo.Length > 20 ? codigo[..20] : codigo;
        o.Modelo = modelo;
        o.Referencia = Texto(c, "referencia");
        o.Categoria = Texto(c, "categoria");
        o.Status = StatusDaOrdem(Texto(c, "status"));
        o.PrevisaoTermino = Texto(c, "previsaoTermino") is { } prev && DateTime.TryParse(prev, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) ? dt : null;
        o.TecidoUtilizado = Texto(c, "tecidoUtilizado");
        o.Responsavel = Texto(c, "responsavel");
        o.CustoEstimadoPecaCentavos = Centavos(c, "custoEstimadoPeca");
        o.Observacoes = Texto(c, "observacoes");
        o.TransferidaEm = DataLocal(c, "transferidaEm");

        o.Grade.Clear();
        if (c["gradePlanejada"] is JsonObject grade)
            foreach (var (tamanho, valor) in grade)
            {
                var qtd = (int)Math.Round(Numero(valor));
                if (qtd > 0) o.Grade.Add(new OrdemProducaoGrade { Tamanho = tamanho, Quantidade = qtd });
            }
        UltimoGuid = o.Guid;
        return novo;
    }

    private static StatusOrdemProducao StatusDaOrdem(string? status) => status?.ToLowerInvariant() switch
    {
        "corte" => StatusOrdemProducao.Corte,
        "costura" => StatusOrdemProducao.Costura,
        "estampa" => StatusOrdemProducao.Estampa,
        "acabamento" => StatusOrdemProducao.Acabamento,
        "concluido" => StatusOrdemProducao.Concluida,
        "cancelado" => StatusOrdemProducao.Cancelada,
        _ => StatusOrdemProducao.Planejamento
    };

    private async Task<bool?> PerdaProducaoAsync(PdvDbContext db, DocumentoErp doc, ImportacaoErpItem? ligacao, ResultadoImportacaoErp r)
    {
        var c = doc.Campos;
        var perda = ligacao is null ? null : await db.PerdasProducao.FirstOrDefaultAsync(x => x.Guid == ligacao.EntidadeGuid);
        var novo = perda is null;
        if (novo) { perda = new PerdaProducao { DataHora = DataLocal(c, "dataHora") ?? DataLocal(c, "criadoEm") ?? _agora().ToLocalTime() }; db.PerdasProducao.Add(perda); }

        var codigo = Texto(c, "opCodigo");
        var material = Texto(c, "materialNome") ?? "Material";
        perda!.OrdemCodigo = codigo is null || codigo == "Geral" ? null : codigo;
        perda.OrdemProducaoId = perda.OrdemCodigo is null ? null : (await db.OrdensProducao.AsNoTracking().FirstOrDefaultAsync(x => x.Codigo == perda.OrdemCodigo))?.Id;
        perda.MaterialNome = material;
        perda.MateriaPrimaId = (await db.MateriasPrimas.AsNoTracking().FirstOrDefaultAsync(x => x.Nome == material))?.Id;
        perda.Motivo = MotivoDaPerda(Texto(c, "motivo"));
        perda.Quantidade = (decimal)Numero(c["quantidade"]);
        perda.Unidade = Texto(c, "unidade") ?? "un";
        perda.CustoEstimadoCentavos = Reais(c["custoEstimadoPerda"]);
        perda.BaixouEstoque = false; // o saldo da matéria-prima já vem pronto do ERP: não baixa de novo
        perda.Observacao = Texto(c, "observacao");
        perda.RegistradoPor = Texto(c, "registradoPor") ?? "Importado do ERP";
        UltimoGuid = perda.Guid;
        return novo;
    }

    private static MotivoPerda MotivoDaPerda(string? motivo) => motivo?.ToLowerInvariant() switch
    {
        "falha_corte" => MotivoPerda.FalhaNoCorte,
        "defeito_tecido" => MotivoPerda.DefeitoNoTecido,
        "erro_costura" => MotivoPerda.ErroNaCostura,
        "falha_estampa" => MotivoPerda.FalhaNaEstampa,
        "sobra_rolo" => MotivoPerda.SobraDeRolo,
        _ => MotivoPerda.Outro
    };

    private static OrigemPedido OrigemDoPedido(string? origem) => origem switch
    {
        "balcao" => OrigemPedido.Balcao,
        "catalogo" => OrigemPedido.Catalogo,
        "encomenda" => OrigemPedido.Encomenda,
        "instagram" => OrigemPedido.Instagram,
        "telefone" => OrigemPedido.Telefone,
        _ => OrigemPedido.WhatsApp // whatsapp, venda_prazo e desconhecidos
    };

    private static StatusPedido StatusDoPedido(string? status) => status?.ToLowerInvariant() switch
    {
        "em_separacao" or "em_producao" => StatusPedido.EmSeparacao,
        "separado" => StatusPedido.Separado,
        "pronto" or "pronto_retirada" => StatusPedido.ProntoRetirada,
        "entregue" => StatusPedido.Entregue,
        "cancelado" => StatusPedido.Cancelado,
        _ => StatusPedido.Novo // novo, pendente, aprovado e desconhecidos
    };

    // ------------------------------------------------------------------ conversões

    private static FormaPagamento? Forma(string? texto) => texto switch
    {
        "dinheiro" => FormaPagamento.Dinheiro,
        "pix" => FormaPagamento.Pix,
        "cartao_debito" or "cartao" or "debito" => FormaPagamento.CartaoDebito,
        "cartao_credito" or "credito" => FormaPagamento.CartaoCredito,
        "cheque" => FormaPagamento.Cheque,
        "prazo" or "a_prazo" => FormaPagamento.APrazo,
        _ => null
    };

    private static string? Texto(JsonObject o, string campo) =>
        o[campo] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;

    private static bool? Booleano(JsonObject o, string campo) =>
        o[campo] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;

    private static double Numero(JsonNode? n)
    {
        if (n is not JsonValue v) return 0;
        if (v.TryGetValue<double>(out var d)) return d;
        if (v.TryGetValue<long>(out var l)) return l;
        return v.TryGetValue<string>(out var s) && double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 0;
    }

    private static long Reais(JsonNode? n) => (long)Math.Round(Numero(n) * 100, MidpointRounding.AwayFromZero);
    private static long Centavos(JsonObject o, string campo) => Reais(o[campo]);

    private static DateTime? LerData(JsonObject o, string campo) =>
        o[campo] is JsonValue v && v.TryGetValue<string>(out var s)
        && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d)
            ? d.UtcDateTime : null;

    private static DateTime? DataLocal(JsonObject o, string campo) => LerData(o, campo)?.ToLocalTime();

    private static string Hash(JsonObject o) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(o.ToJsonString())));
}
