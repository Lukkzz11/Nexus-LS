using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

public class ProdutoService
{
    private readonly IDbContextFactory<PdvDbContext> _fabrica;

    public ProdutoService(IDbContextFactory<PdvDbContext> fabrica) => _fabrica = fabrica;

    /// <summary>
    /// Cadastra um produto. Todo produto nasce com a linha "Sem tamanho" na grade, que recebe o estoque
    /// inicial (se houver, com uma movimentação de entrada). Os demais tamanhos entram depois, com AdicionarTamanhoAsync.
    /// "async/await": o método espera o banco responder sem travar a janela; Task é a "promessa" do resultado.
    /// </summary>
    public async Task<Produto> CadastrarAsync(DadosProduto dados, int estoqueInicial = 0)
    {
        if (estoqueInicial < 0)
            throw new RegraDeNegocioException("O estoque inicial não pode ser negativo.");
        var (codigo, referencia) = Validar(dados);

        await using var db = await _fabrica.CreateDbContextAsync();
        await GarantirCodigoLivreAsync(db, codigo, null);
        await GarantirNaoDuplicadoAsync(db, dados.Nome, referencia, null);

        var produto = new Produto
        {
            Nome = dados.Nome.Trim(),
            CodigoInterno = await ProximoCodigoInternoAsync(db),
            Categoria = Limpar(dados.Categoria),
            Cores = NormalizarCores(dados.Cores),
            Local = LimparLocal(dados.Local),
            Ncm = ValidarNcm(dados.Ncm),
            Cfop = ValidarCfop(dados.Cfop),
            VenderSemBaixa = dados.VenderSemBaixa,
            Sobra = dados.Sobra,
            CodigoBarras = codigo,
            Referencia = referencia,
            PrecoVendaCentavos = dados.PrecoVendaCentavos,
            PrecoAtacadoCentavos = dados.PrecoAtacadoCentavos,
            PrecoCustoCentavos = dados.PrecoCustoCentavos,
            EstoqueMinimo = dados.EstoqueMinimo,
            EstoqueAtual = estoqueInicial,
            Ativo = true
        };
        if (dados.Fiscal is not null) NexusLS.Core.Fiscal.RegrasFiscaisProduto.Aplicar(produto, dados.Fiscal);
        produto.Tamanhos.Add(new ProdutoTamanho { Tamanho = Tamanhos.SemTamanho, Estoque = estoqueInicial });
        db.Produtos.Add(produto);

        if (estoqueInicial > 0)
        {
            db.Movimentacoes.Add(new MovimentacaoEstoque
            {
                Produto = produto,
                DataHora = DateTime.Now,
                Tipo = TipoMovimentacao.Entrada,
                Quantidade = estoqueInicial,
                Tamanho = Tamanhos.SemTamanho,
                Motivo = "Estoque inicial"
            });
        }

        await db.SaveChangesAsync();
        return produto;
    }

    public async Task EditarAsync(int id, DadosProduto dados)
    {
        var (codigo, referencia) = Validar(dados);
        var ncm = ValidarNcm(dados.Ncm);
        var cfop = ValidarCfop(dados.Cfop);

        await using var db = await _fabrica.CreateDbContextAsync();
        var produto = await db.Produtos.FindAsync(id)
            ?? throw new RegraDeNegocioException("Produto não encontrado.");
        await GarantirCodigoLivreAsync(db, codigo, id);
        await GarantirNaoDuplicadoAsync(db, dados.Nome, referencia, id);

        produto.Nome = dados.Nome.Trim();
        produto.Categoria = Limpar(dados.Categoria);
        produto.Cores = NormalizarCores(dados.Cores);
        produto.Local = LimparLocal(dados.Local);
        produto.VenderSemBaixa = dados.VenderSemBaixa;
        produto.Sobra = dados.Sobra;
        produto.CodigoInterno ??= await ProximoCodigoInternoAsync(db); // produtos antigos ganham o código ao serem editados
        produto.CodigoBarras = codigo;
        produto.Referencia = referencia;
        produto.PrecoVendaCentavos = dados.PrecoVendaCentavos;
        produto.PrecoAtacadoCentavos = dados.PrecoAtacadoCentavos;
        produto.PrecoCustoCentavos = dados.PrecoCustoCentavos;
        produto.EstoqueMinimo = dados.EstoqueMinimo;
        if (dados.Ncm is not null) produto.Ncm = ncm;
        if (dados.Cfop is not null) produto.Cfop = cfop;
        if (dados.Fiscal is not null) NexusLS.Core.Fiscal.RegrasFiscaisProduto.Aplicar(produto, dados.Fiscal);
        await db.SaveChangesAsync();
    }

    /// <summary>Muda só o preço de venda (varejo) do produto; nada mais é tocado. Usado pela calculadora de preços.</summary>
    public async Task AplicarPrecoVendaAsync(int id, long precoVendaCentavos)
    {
        if (precoVendaCentavos <= 0)
            throw new RegraDeNegocioException("O preço de venda precisa ser maior que zero.");
        await using var db = await _fabrica.CreateDbContextAsync();
        var produto = await db.Produtos.FindAsync(id)
            ?? throw new RegraDeNegocioException("Produto não encontrado.");
        produto.PrecoVendaCentavos = precoVendaCentavos;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Muda só o preço de custo dos produtos da planilha de custo. Linha cujo número não existe, ou cujo nome não bate
    /// (planilha de outro computador, linha trocada), não é gravada.
    /// </summary>
    public async Task<(int Alterados, int SemMudanca, IReadOnlyList<ProblemaImportacao> Ignorados)> DefinirCustosAsync(
        IReadOnlyList<CustoInformado> custos)
    {
        static string N(string t) => t.Replace(" ", "").ToUpperInvariant();

        await using var db = await _fabrica.CreateDbContextAsync();
        var ids = custos.Select(c => c.ProdutoId).ToList();
        var produtos = await db.Produtos.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

        var ignorados = new List<ProblemaImportacao>();
        int alterados = 0, semMudanca = 0;
        foreach (var c in custos)
        {
            if (!produtos.TryGetValue(c.ProdutoId, out var produto) || N(produto.Nome) != N(c.Nome))
                ignorados.Add(new(c.Linha, $"{c.Nome}: não confere com o produto nº {c.ProdutoId} do estoque. Gere a planilha de novo."));
            else if (produto.PrecoCustoCentavos == c.CustoCentavos)
                semMudanca++;
            else
            {
                produto.PrecoCustoCentavos = c.CustoCentavos;
                alterados++;
            }
        }
        if (alterados > 0) await db.SaveChangesAsync();
        return (alterados, semMudanca, ignorados);
    }

    /// <summary>Marca ou desmarca a opção 'Vender sem baixa' de todos os produtos ativos de uma só vez.</summary>
    public async Task<int> MarcarTodosVenderSemBaixaAsync(bool venderSemBaixa = true)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var total = await db.Produtos.Where(p => p.Ativo)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.VenderSemBaixa, venderSemBaixa));
        return total;
    }

    /// <summary>Marca ou desmarca 'Vender sem baixa' só nos produtos escolhidos.</summary>
    public async Task<int> DefinirVenderSemBaixaAsync(IEnumerable<int> ids, bool venderSemBaixa)
    {
        var lista = ids.Distinct().ToList();
        if (lista.Count == 0) return 0;
        await using var db = await _fabrica.CreateDbContextAsync();
        var produtos = await db.Produtos.Where(p => lista.Contains(p.Id) && p.VenderSemBaixa != venderSemBaixa).ToListAsync();
        foreach (var p in produtos) p.VenderSemBaixa = venderSemBaixa;
        await db.SaveChangesAsync();
        return produtos.Count;
    }

    /// <summary>
    /// Código lido que é "código da referência + número do tamanho" (55551 = ref 5555, tamanho 1). Nulo se o código é exatamente
    /// o de um produto (ou uma referência) ou se não casa com nenhum tamanho. Quando mais de um casa, vale o código-base mais longo (ex.: ref. 14351 tamanho 2 ganha de ref. 1435 tamanho 12 para "143512"); o número do tamanho não começa com zero. Código idêntico ao de um produto/referência ativo sempre vence (ref. 10192 ganha de ref. 1019 tamanho 2). EAN-13 nunca leva sufixo.
    /// </summary>
    public async Task<(Produto Produto, ProdutoTamanho Tamanho)?> ObterPorCodigoDeTamanhoAsync(string codigoLido)
    {
        var codigo = (codigoLido ?? "").Trim();
        // A referência pode ter letras (BRM101, 0001M); o número do tamanho, no fim, é sempre dígito.
        if (codigo.Length < 2 || !char.IsAsciiDigit(codigo[^1])) return null;

        await using var db = await _fabrica.CreateDbContextAsync();
        if (await db.Produtos.AnyAsync(p => p.Ativo && (p.CodigoBarras == codigo || p.CodigoInterno == codigo || p.Referencia == codigo)))
            return null;

        var prefixos = Enumerable.Range(1, codigo.Length - 1).Select(i => codigo[..i]).ToList();
        var candidatos = await db.Produtos.AsNoTracking()
            .Where(p => p.Ativo &&
                ((p.CodigoBarras != null && prefixos.Contains(p.CodigoBarras)) ||
                 (p.Referencia != null && prefixos.Contains(p.Referencia))))
            .ToListAsync();

        // Aceita o código novo (referência + ordem, igual ao que a etiqueta imprime) e também o antigo
        // (código de barras do produto + ordem), para as etiquetas já impressas continuarem funcionando.
        var tentativas = candidatos
            .SelectMany(p => new[] { CodigoBarrasTamanho.BaseDoCodigo(p), p.CodigoBarras, p.Referencia }
                .Where(b => !string.IsNullOrWhiteSpace(b))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(b => (Produto: p, Base: b!)))
            .Where(x => x.Base.Length < codigo.Length &&
                        (CodigoBarrasTamanho.UsaNumeroDoTamanho(x.Base) ||
                         x.Base == x.Produto.CodigoBarras && CodigoBarrasTamanho.EhCodigoDaCasa(x.Base)) &&
                        codigo.StartsWith(x.Base, StringComparison.Ordinal))
            .OrderByDescending(x => x.Base.Length);

        foreach (var tentativa in tentativas)
        {
            var produto = tentativa.Produto;
            var resto = codigo[tentativa.Base.Length..];
            if (resto[0] == '0') continue; // o número do tamanho nunca começa com zero (101902 não é a ref. 1019 tamanho 2)
            if (!int.TryParse(resto, NumberStyles.None, CultureInfo.InvariantCulture, out var ordem) || ordem < 1) continue;
            var tamanho = await db.TamanhosProduto.AsNoTracking().FirstOrDefaultAsync(t => t.ProdutoId == produto.Id && t.Ordem == ordem);
            if (tamanho is null) continue;
            tamanho.CodigoBarras = codigo;
            return (produto, tamanho);
        }
        return null;
    }

    /// <summary>
    /// Para criar uma referência nova a partir de uma existente: devolve a base (preços, categoria, cores...), os tamanhos dela e a
    /// próxima referência livre do mesmo modelo (as 2 primeiras casas indicam o modelo: 1403 → 1404, 1405...).
    /// </summary>
    public async Task<ModeloDeReferencia> ModeloDaReferenciaAsync(string referenciaBase)
    {
        var texto = (referenciaBase ?? "").Trim();
        if (texto.Length == 0) throw new RegraDeNegocioException("Informe a referência que servirá de base.");
        await using var db = await _fabrica.CreateDbContextAsync();
        var semEspaco = texto.Replace(" ", "");
        var baseProduto = await db.Produtos.AsNoTracking()
            .Where(p => p.Referencia != null && (p.Referencia == texto || p.Referencia.Replace(" ", "") == semEspaco))
            .OrderByDescending(p => p.Ativo).ThenBy(p => p.Nome).FirstOrDefaultAsync()
            ?? throw new RegraDeNegocioException($"Não há produto com a referência {texto}.");

        var nova = ProximaReferencia(baseProduto.Referencia!, await db.Produtos.AsNoTracking()
            .Where(p => p.Referencia != null).Select(p => p.Referencia!).ToListAsync());
        var tamanhos = await db.TamanhosProduto.AsNoTracking()
            .Where(t => t.ProdutoId == baseProduto.Id && t.Tamanho != Tamanhos.SemTamanho)
            .OrderBy(t => t.Ordem).Select(t => t.Tamanho).ToListAsync();
        tamanhos = tamanhos.OrderBy(GradesDeTamanho.Posicao).ToList();
        return new ModeloDeReferencia(baseProduto, tamanhos, nova);
    }

    /// <summary>
    /// Sugere a próxima referência da categoria pelo modelo (bermuda 14xx, calça 15xx...): continua a maior referência numérica já
    /// usada na categoria; se não houver, começa no prefixo do modelo. Categoria sem modelo e sem referências → código interno EAN-13.
    /// Só sugere: quem grava é o cadastro.
    /// </summary>
    public async Task<string> SugerirReferenciaAsync(string? categoria)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var todas = await db.Produtos.AsNoTracking().Where(p => p.Referencia != null).Select(p => new { p.Referencia, p.Categoria }).ToListAsync();
        var chave = ModelosDeReferencia.Chave(categoria);
        var daCategoria = chave.Length == 0 ? new List<string>() : todas
            .Where(p => ModelosDeReferencia.Chave(p.Categoria) == chave)
            .Select(p => p.Referencia!.Trim()).Where(r => r.Length >= 3 && r.All(char.IsAsciiDigit)).ToList();
        var todasRefs = todas.Select(p => p.Referencia!).ToList();

        if (daCategoria.Count > 0)
        {
            var maior = daCategoria.OrderByDescending(r => long.Parse(r, CultureInfo.InvariantCulture)).First();
            return ProximaReferencia(maior, todasRefs);
        }
        var prefixo = ModelosDeReferencia.PrefixoDa(categoria);
        if (prefixo is not null)
        {
            var primeira = ModelosDeReferencia.PrimeiraDe(prefixo);
            var usadas = todasRefs.Select(r => r.Trim()).Where(r => r.Length == primeira.Length && r.StartsWith(prefixo, StringComparison.Ordinal) && r.All(char.IsAsciiDigit)).ToList();
            return usadas.Count == 0 ? primeira : ProximaReferencia(primeira, usadas);
        }
        return await GerarCodigoBarrasInternoAsync();
    }

    /// <summary>Próximo número livre do modelo: mesmas 2 primeiras casas e mesmo tamanho da referência base, só dígitos.</summary>
    public static string ProximaReferencia(string referenciaBase, IEnumerable<string> existentes)
    {
        var b = referenciaBase.Trim();
        if (b.Length < 3 || !b.All(char.IsAsciiDigit))
            throw new RegraDeNegocioException("A referência base precisa ser só de números (ex.: 1403) para gerar a próxima.");
        var prefixo = b[..2];
        var maior = existentes.Select(r => r.Trim())
            .Where(r => r.Length == b.Length && r.StartsWith(prefixo, StringComparison.Ordinal) && r.All(char.IsAsciiDigit))
            .Select(r => long.Parse(r, CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max();
        var proxima = maior + 1;
        var texto = proxima.ToString(CultureInfo.InvariantCulture).PadLeft(b.Length, '0');
        if (texto.Length != b.Length || !texto.StartsWith(prefixo, StringComparison.Ordinal))
            throw new RegraDeNegocioException($"Acabaram os números livres do modelo {prefixo}.");
        return texto;
    }

    /// <summary>Desativar não apaga: o produto some do PDV, mas o histórico de vendas continua intacto.</summary>
    public Task DesativarAsync(int id) => DefinirAtivoAsync(id, false);

    public Task ReativarAsync(int id) => DefinirAtivoAsync(id, true);

    /// <summary>
    /// Busca por palavras-chave no nome, referência, categoria e códigos: cada palavra pode estar em qualquer ordem e
    /// em qualquer um desses campos, sem ligar para acentos nem maiúsculas ("calca jeans" acha "CALÇA SKINNY JEANS").
    /// Sem texto, lista todos.
    /// </summary>
    public async Task<List<Produto>> BuscarAsync(string? texto, bool incluirInativos = false)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        // Com os tamanhos: a lista do Estoque mostra a grade compacta (P 5 · M 7 · G 0).
        IQueryable<Produto> consulta = db.Produtos.AsNoTracking().Include(p => p.Tamanhos);

        if (!incluirInativos)
            consulta = consulta.Where(p => p.Ativo);

        var todos = await consulta.OrderBy(p => p.Nome).ToListAsync();
        texto = texto?.Trim();
        if (string.IsNullOrEmpty(texto)) return todos;

        // A comparação é feita aqui, e não no banco: o LIKE do SQLite não ignora acentos.
        var palavras = SemAcentos(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var semEspaco = SemAcentos(texto).Replace(" ", "");
        string RefDe(Produto p) => SemAcentos(p.Referencia).Replace(" ", "");

        // A referência vem sempre primeiro: igual ao digitado, depois começando por ele, depois o resto (nome etc.).
        return todos
            .Where(p =>
            {
                var campos = SemAcentos($"{p.Nome}\n{p.Referencia}\n{p.CodigoInterno}\n{p.Categoria}\n{p.CodigoBarras}");
                return palavras.All(campos.Contains) || RefDe(p) == semEspaco;
            })
            .OrderBy(p => RefDe(p) == semEspaco ? 0 : RefDe(p).StartsWith(semEspaco, StringComparison.Ordinal) ? 1 : 2)
            .ToList(); // OrderBy é estável: dentro de cada grupo continua por nome
    }

    private static string SemAcentos(string? texto) =>
        new string((texto ?? "").Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToUpperInvariant();

    /// <summary>Produto ativo cuja referência é exatamente o texto (ignora maiúsculas e espaços).</summary>
    public async Task<Produto?> ObterPorReferenciaAsync(string referencia)
    {
        var texto = (referencia ?? "").Trim();
        if (texto.Length == 0) return null;
        var semEspaco = texto.Replace(" ", "");
        await using var db = await _fabrica.CreateDbContextAsync();
        return await db.Produtos.AsNoTracking()
            .Where(p => p.Ativo && p.Referencia != null
                        && (p.Referencia == texto || p.Referencia.Replace(" ", "") == semEspaco))
            .OrderBy(p => p.Nome)
            .FirstOrDefaultAsync();
    }

    /// <summary>Todos os produtos com a grade de tamanhos carregada, para exportar o estoque.</summary>
    public async Task<List<Produto>> ListarComTamanhosAsync(bool incluirInativos = true)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        IQueryable<Produto> consulta = db.Produtos.AsNoTracking().Include(p => p.Tamanhos);
        if (!incluirInativos) consulta = consulta.Where(p => p.Ativo);
        return await consulta.OrderBy(p => p.Nome).ToListAsync();
    }

    /// <summary>Quantas sobras da loja (produtos ativos marcados como sobra) existem.</summary>
    public async Task<int> ContarSobrasAsync()
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        return await db.Produtos.AsNoTracking().CountAsync(p => p.Sobra && p.Ativo);
    }

    public async Task<Produto?> ObterAsync(int id)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        return await db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
    }

    /// <summary>Usado pelo leitor de código de barras no PDV: só produto ativo, código exato.</summary>
    public async Task<Produto?> ObterPorCodigoBarrasAsync(string codigoBarras)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var codigo = codigoBarras.Trim();
        return await db.Produtos.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Ativo && (p.CodigoBarras == codigo || p.CodigoInterno == codigo));
    }

    /// <summary>
    /// A escolha do Enter na busca do PDV: se o operador desceu com ↑↓ até um item, vale esse (<paramref name="destacado"/>);
    /// senão a referência exata tem prioridade, depois o código de barras exato (leitor); senão vale o primeiro resultado da busca. Nulo se não achar nada.
    /// </summary>
    public async Task<Produto?> EscolherParaVendaAsync(string texto, Produto? destacado = null)
    {
        if (destacado is not null) return destacado;

        texto = texto.Trim();
        if (texto.Length == 0) return null;

        // Referência primeiro; só depois o código de barras exato (leitor); por fim o primeiro resultado da busca.
        return await ObterPorReferenciaAsync(texto)
            ?? await ObterPorCodigoBarrasAsync(texto)
            ?? (await BuscarAsync(texto)).FirstOrDefault();
    }

    /// <summary>O próximo código de barras EAN-13 interno livre (prefixo 2). Só gera: quem grava é o cadastro do produto.</summary>
    public async Task<string> GerarCodigoBarrasInternoAsync()
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var existentes = await db.Produtos.AsNoTracking()
            .Where(p => p.CodigoBarras != null && p.CodigoBarras.StartsWith("2") && p.CodigoBarras.Length == 13)
            .Select(p => p.CodigoBarras!).ToListAsync();

        var maior = existentes.Select(CodigoBarrasInterno.SequenciaDe).Where(s => s is not null).Select(s => s!.Value)
            .DefaultIfEmpty(0).Max();
        return CodigoBarrasInterno.Montar(maior + 1);
    }

    /// <summary>Categorias já usadas nos produtos, em ordem alfabética (para sugerir na digitação).</summary>
    public async Task<List<string>> ListarCategoriasAsync()
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        return await db.Produtos.AsNoTracking().Where(p => p.Categoria != null)
            .Select(p => p.Categoria!).Distinct().OrderBy(c => c).ToListAsync();
    }

    // ================= Grade de tamanhos =================

    /// <summary>A grade do produto: "Sem tamanho" primeiro, depois os tamanhos na ordem de venda (P, M, G, GG, G1...).</summary>
    public async Task<List<ProdutoTamanho>> ListarTamanhosAsync(int produtoId)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var lista = await db.TamanhosProduto.AsNoTracking()
            .Where(t => t.ProdutoId == produtoId)
            .OrderBy(t => t.Id)
            .ToListAsync();
        var produto = await db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == produtoId);
        foreach (var t in lista) t.CodigoBarras = t.EhSemTamanho ? null : CodigoBarrasTamanho.DoTamanho(produto, t.Ordem);
        return lista.OrderBy(t => GradesDeTamanho.Posicao(t.Tamanho)).ToList();   // empate: ordem de cadastro
    }

    /// <summary>Acrescenta um tamanho (ex.: "M", "38") com estoque zero. O nome é guardado em maiúsculas.</summary>
    /// <summary>"preto,  branco ,PRETO" vira "preto, branco": tira espaços, repetidos e itens vazios. Nulo se não sobrar nada.</summary>
    /// <summary>Onde o produto fica guardado: tira espaços e corta em 60 letras. Vazio vira nulo.</summary>
    public static string? LimparLocal(string? texto)
    {
        var t = texto?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        return t.Length > 60 ? t[..60] : t;
    }

    public static string? NormalizarCores(string? texto)
    {
        var cores = (texto ?? "").Split(new[] { ',', ';', '/' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        return cores.Count == 0 ? null : string.Join(", ", cores);
    }

    /// <summary>
    /// Cadastra de uma vez a grade pronta (PP..G10, 36..70 ou 1..10). Tamanhos que o produto já tem ficam como estão, com o
    /// estoque deles. Devolve só os que foram criados (com estoque zero; o estoque entra por ajuste).
    /// </summary>
    public async Task<List<ProdutoTamanho>> AdicionarGradeAsync(int produtoId, IEnumerable<string> tamanhos)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        if (!await db.Produtos.AnyAsync(p => p.Id == produtoId))
            throw new RegraDeNegocioException("Produto não encontrado.");

        var existentes = (await db.TamanhosProduto.Where(t => t.ProdutoId == produtoId).Select(t => t.Tamanho).ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var criados = new List<ProdutoTamanho>();
        foreach (var t in tamanhos.Select(NormalizarTamanho).Distinct())
        {
            if (existentes.Contains(t)) continue;
            var novo = new ProdutoTamanho { ProdutoId = produtoId, Tamanho = t, Estoque = 0 };
            db.TamanhosProduto.Add(novo);
            criados.Add(novo);
        }
        if (criados.Count > 0) await db.SaveChangesAsync();
        return criados;
    }

    public async Task<ProdutoTamanho> AdicionarTamanhoAsync(int produtoId, string tamanho)
    {
        var nome = NormalizarTamanho(tamanho);

        await using var db = await _fabrica.CreateDbContextAsync();
        if (!await db.Produtos.AnyAsync(p => p.Id == produtoId))
            throw new RegraDeNegocioException("Produto não encontrado.");
        if (await db.TamanhosProduto.AnyAsync(t => t.ProdutoId == produtoId && t.Tamanho == nome))
            throw new RegraDeNegocioException($"O produto já tem o tamanho {nome}.");

        var novo = new ProdutoTamanho { ProdutoId = produtoId, Tamanho = nome, Estoque = 0 };
        db.TamanhosProduto.Add(novo);
        await db.SaveChangesAsync();
        return novo;
    }

    /// <summary>Remove um tamanho da grade. Só é possível com estoque zerado; "Sem tamanho" nunca sai.</summary>
    public async Task RemoverTamanhoAsync(int produtoId, string tamanho)
    {
        if (string.Equals(tamanho?.Trim(), Tamanhos.SemTamanho, StringComparison.OrdinalIgnoreCase))
            throw new RegraDeNegocioException("A opção \"Sem tamanho\" não pode ser removida.");
        var nome = NormalizarTamanho(tamanho!);

        await using var db = await _fabrica.CreateDbContextAsync();
        var linha = await db.TamanhosProduto.FirstOrDefaultAsync(t => t.ProdutoId == produtoId && t.Tamanho == nome)
            ?? throw new RegraDeNegocioException($"O produto não tem o tamanho {nome}.");
        if (linha.Estoque != 0)
            throw new RegraDeNegocioException(
                $"O tamanho {nome} ainda tem {linha.Estoque} unidade(s) em estoque. Zere o estoque antes de remover.");

        db.TamanhosProduto.Remove(linha);
        await db.SaveChangesAsync();
    }

    private static string NormalizarTamanho(string tamanho)
    {
        var nome = (tamanho ?? "").Trim().ToUpperInvariant();
        if (nome.Length == 0)
            throw new RegraDeNegocioException("Informe o tamanho.");
        if (nome.Length > 30)
            throw new RegraDeNegocioException("O tamanho pode ter no máximo 30 caracteres.");
        if (string.Equals(nome, Tamanhos.SemTamanho, StringComparison.OrdinalIgnoreCase))
            throw new RegraDeNegocioException("\"Sem tamanho\" já existe em todo produto.");
        return nome;
    }

    // ================= Apoio =================

    private async Task DefinirAtivoAsync(int id, bool ativo)
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var produto = await db.Produtos.FindAsync(id)
            ?? throw new RegraDeNegocioException("Produto não encontrado.");
        produto.Ativo = ativo;
        await db.SaveChangesAsync();
    }

    /// <summary>Valida os campos e devolve código de barras e referência já "limpos" (vazio vira nulo).</summary>
    private static (string? codigo, string? referencia) Validar(DadosProduto dados)
    {
        if (string.IsNullOrWhiteSpace(dados.Nome))
            throw new RegraDeNegocioException("Informe o nome do produto.");
        if (dados.PrecoVendaCentavos < 0 || dados.PrecoCustoCentavos < 0 || dados.PrecoAtacadoCentavos < 0)
            throw new RegraDeNegocioException("Os preços não podem ser negativos.");
        if (dados.EstoqueMinimo < 0)
            throw new RegraDeNegocioException("O estoque mínimo não pode ser negativo.");

        var codigo = string.IsNullOrWhiteSpace(dados.CodigoBarras) ? null : dados.CodigoBarras.Trim();
        var referencia = string.IsNullOrWhiteSpace(dados.Referencia) ? null : dados.Referencia.Trim();
        return (codigo, referencia);
    }


    /// <summary>NCM: vazio vira nulo (usa o padrão da página Fiscal); senão tem de ter exatamente 8 números (aceita pontos).</summary>
    public static string? ValidarNcm(string? texto)
    {
        var d = (texto ?? "").Replace(".", "").Trim();
        if (d.Length == 0) return null;
        if (d.Length != 8 || !d.All(char.IsAsciiDigit)) throw new RegraDeNegocioException("O NCM tem 8 números.");
        return d;
    }

    /// <summary>CFOP: vazio vira nulo (usa o padrão da página Fiscal); senão tem de ter exatamente 4 números (aceita ponto).</summary>
    public static string? ValidarCfop(string? texto)
    {
        var d = (texto ?? "").Replace(".", "").Trim();
        if (d.Length == 0) return null;
        if (d.Length != 4 || !d.All(char.IsAsciiDigit)) throw new RegraDeNegocioException("O CFOP tem 4 números.");
        return d;
    }

    private static string? Limpar(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    /// <summary>INT-000001, INT-000002... sempre o maior já usado + 1 (nunca reaproveita número).</summary>
    private static async Task<string> ProximoCodigoInternoAsync(PdvDbContext db)
    {
        var codigos = await db.Produtos.AsNoTracking().Where(p => p.CodigoInterno != null)
            .Select(p => p.CodigoInterno!).ToListAsync();
        var maior = codigos
            .Select(c => c.StartsWith("INT-") && int.TryParse(c.AsSpan(4), out var n) ? n : 0)
            .DefaultIfEmpty(0).Max();
        return $"INT-{maior + 1:D6}";
    }

    /// <summary>Dois produtos ATIVOS não podem ter o mesmo nome E a mesma referência (nome igual com referência diferente pode).</summary>
    private static async Task GarantirNaoDuplicadoAsync(PdvDbContext db, string nome, string? referencia, int? idIgnorado)
    {
        var nomeMinusculo = nome.Trim().ToLower();
        var candidatos = await db.Produtos.AsNoTracking()
            .Where(p => p.Ativo && p.Id != idIgnorado && p.Nome.ToLower() == nomeMinusculo)
            .Select(p => p.Referencia).ToListAsync();

        if (candidatos.Any(r => string.Equals(r, referencia, StringComparison.OrdinalIgnoreCase)))
            throw new RegraDeNegocioException(
                referencia is null
                    ? "Já existe um produto com esse nome. Se for outro modelo, informe uma referência diferente."
                    : "Já existe um produto com esse nome e essa referência.");
    }

    private static async Task GarantirCodigoLivreAsync(PdvDbContext db, string? codigo, int? idIgnorado)
    {
        if (codigo is null) return;
        var existe = await db.Produtos.AnyAsync(p => p.CodigoBarras == codigo && p.Id != idIgnorado);
        if (existe)
            throw new RegraDeNegocioException("Já existe um produto com esse código de barras.");
    }
}
