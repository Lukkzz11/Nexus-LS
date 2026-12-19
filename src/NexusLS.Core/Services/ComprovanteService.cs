using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

/// <summary>Gestão › Comprovantes: guarda documentos por pasta, com busca e ligação a contas, compras, fornecedores etc.</summary>
public class ComprovanteService
{
    public static readonly string[] PastasProntas = { "Pagamentos", "Notas fiscais", "Boletos", "Contratos", "Fornecedores", "Funcionários", "Impostos", "Outros" };
    public static readonly string[] Ligacoes = { "Conta a pagar", "Compra", "Fornecedor", "Funcionário", "Venda", "Cliente" };
    public const long LimiteDoArquivo = 40L * 1024 * 1024;

    private readonly IDbContextFactory<PdvDbContext> _fabrica;
    private readonly Func<DateTime> _agora;

    public ComprovanteService(IDbContextFactory<PdvDbContext> fabrica, Func<DateTime>? agora = null)
    {
        _fabrica = fabrica;
        _agora = agora ?? (() => DateTime.Now);
    }

    public async Task<List<string>> ListarPastasAsync(CancellationToken ct = default)
    {
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        var extras = await db.ComprovantePastas.AsNoTracking().OrderBy(p => p.Nome).Select(p => p.Nome).ToListAsync(ct);
        return PastasProntas.Concat(extras.Where(e => !PastasProntas.Contains(e, StringComparer.OrdinalIgnoreCase))).ToList();
    }

    public async Task CriarPastaAsync(string nome, CancellationToken ct = default)
    {
        nome = (nome ?? "").Trim();
        if (nome.Length == 0) throw new RegraDeNegocioException("Digite o nome da pasta.");
        if (nome.Length > 80) throw new RegraDeNegocioException("O nome da pasta é muito grande (máximo 80 letras).");
        if ((await ListarPastasAsync(ct)).Contains(nome, StringComparer.OrdinalIgnoreCase)) throw new RegraDeNegocioException("Já existe uma pasta com esse nome.");
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        db.ComprovantePastas.Add(new ComprovantePasta { Nome = nome });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Lista sem o conteúdo dos arquivos. <paramref name="pasta"/> vazio = todas.</summary>
    public async Task<List<Comprovante>> ListarAsync(string? pasta = null, string? busca = null, CancellationToken ct = default)
    {
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        var q = db.Comprovantes.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(pasta)) q = q.Where(c => c.Categoria == pasta);
        var lista = await q.OrderByDescending(c => c.Data).ThenByDescending(c => c.Id)
            .Select(c => new Comprovante
            {
                Id = c.Id, Nome = c.Nome, Categoria = c.Categoria, Data = c.Data, ValorCentavos = c.ValorCentavos, LigadoTipo = c.LigadoTipo,
                LigadoTexto = c.LigadoTexto, Observacao = c.Observacao, ArquivoNome = c.ArquivoNome, Tamanho = c.Tamanho, CriadoEm = c.CriadoEm
            }).ToListAsync(ct);
        if (string.IsNullOrWhiteSpace(busca)) return lista;
        var t = busca.Trim();
        return lista.Where(c => Contem(c.Nome, t) || Contem(c.LigadoTexto, t) || Contem(c.Observacao, t) || Contem(c.Categoria, t)).ToList();
    }

    private static bool Contem(string? texto, string trecho) => texto?.Contains(trecho, StringComparison.CurrentCultureIgnoreCase) == true;

    public async Task<Dictionary<string, int>> ContarPorPastaAsync(CancellationToken ct = default)
    {
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        return await db.Comprovantes.AsNoTracking().GroupBy(c => c.Categoria).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
    }

    public async Task<Comprovante> AdicionarAsync(string nome, string pasta, DateTime? data, long? valorCentavos, string arquivoNome, byte[] conteudo, string? ligadoTipo = null, string? ligadoTexto = null, string? observacao = null, CancellationToken ct = default)
    {
        if (conteudo is null || conteudo.Length == 0) throw new RegraDeNegocioException("O arquivo está vazio.");
        if (conteudo.Length > LimiteDoArquivo) throw new RegraDeNegocioException("O arquivo é grande demais (limite de 40 MB).");
        if (valorCentavos is < 0) throw new RegraDeNegocioException("O valor não pode ser negativo.");
        var c = new Comprovante
        {
            Nome = string.IsNullOrWhiteSpace(nome) ? System.IO.Path.GetFileNameWithoutExtension(arquivoNome) : nome.Trim(),
            Categoria = string.IsNullOrWhiteSpace(pasta) ? "Outros" : pasta.Trim(),
            Data = (data ?? _agora()).Date, ValorCentavos = valorCentavos, LigadoTipo = Vazio(ligadoTipo), LigadoTexto = Vazio(ligadoTexto), Observacao = Vazio(observacao),
            ArquivoNome = string.IsNullOrWhiteSpace(arquivoNome) ? "comprovante.pdf" : System.IO.Path.GetFileName(arquivoNome),
            Tamanho = conteudo.Length, Conteudo = conteudo, CriadoEm = _agora()
        };
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        db.Comprovantes.Add(c);
        await db.SaveChangesAsync(ct);
        return c;
    }

    private static string? Vazio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public async Task AtualizarAsync(int id, string nome, string pasta, DateTime data, long? valorCentavos, string? ligadoTipo, string? ligadoTexto, string? observacao, CancellationToken ct = default)
    {
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        var c = await db.Comprovantes.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new RegraDeNegocioException("Comprovante não encontrado.");
        if (string.IsNullOrWhiteSpace(nome)) throw new RegraDeNegocioException("Dê um nome ao comprovante.");
        if (valorCentavos is < 0) throw new RegraDeNegocioException("O valor não pode ser negativo.");
        c.Nome = nome.Trim(); c.Categoria = string.IsNullOrWhiteSpace(pasta) ? "Outros" : pasta.Trim(); c.Data = data.Date; c.ValorCentavos = valorCentavos;
        c.LigadoTipo = Vazio(ligadoTipo); c.LigadoTexto = Vazio(ligadoTexto); c.Observacao = Vazio(observacao);
        await db.SaveChangesAsync(ct);
    }

    public async Task<Comprovante?> LerAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        return await db.Comprovantes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task RemoverAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _fabrica.CreateDbContextAsync(ct);
        var c = await db.Comprovantes.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return;
        db.Comprovantes.Remove(c);
        await db.SaveChangesAsync(ct);
    }
}
