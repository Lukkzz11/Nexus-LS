using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Consultor;
using NexusLS.Core.Data;
using NexusLS.Core.Diagnostico;
using NexusLS.Core.Models;

namespace NexusLS.Core.Services;

public enum TipoMensagemCliente { Aniversario, Cobranca, Sumido, Novidade }

/// <summary>Um cliente pronto para receber mensagem manual pelo WhatsApp.</summary>
public sealed record DestinatarioMensagem(
    int ClienteId,
    string Nome,
    string? Telefone,
    string Detalhe,
    long DevidoCentavos = 0,
    long VencidoCentavos = 0,
    DateTime? Vencimento = null,
    int DiasSemComprar = 0,
    int Idade = 0)
{
    public bool TemWhatsApp => MensagensCliente.LinkWhatsApp(Telefone, "oi") is not null;
}

/// <summary>Textos personalizados de aniversário e clientes sumidos (salvos em JSON ao lado do banco).</summary>
public sealed class ModelosMensagens
{
    public string? MensagemAniversario { get; set; }
    public string? MensagemSumido { get; set; }
    public string? MensagemNovidade { get; set; }
    public int DiasSumido { get; set; } = RegraClientesSumidos.DiasSumido;
    public int ComprasMinimasSumido { get; set; } = RegraClientesSumidos.ComprasMinimas;

    public void Normalizar()
    {
        if (MensagemAniversario is { Length: > MensagensCliente.MaximoCaracteres })
            throw new RegraDeNegocioException($"A mensagem de aniversário pode ter no máximo {MensagensCliente.MaximoCaracteres} caracteres.");
        if (MensagemNovidade is { Length: > MensagensCliente.MaximoCaracteres })
            throw new RegraDeNegocioException($"A mensagem de novidades pode ter no máximo {MensagensCliente.MaximoCaracteres} caracteres.");
        if (MensagemSumido is { Length: > MensagensCliente.MaximoCaracteres })
            throw new RegraDeNegocioException($"A mensagem para clientes sumidos pode ter no máximo {MensagensCliente.MaximoCaracteres} caracteres.");
        DiasSumido = Math.Clamp(DiasSumido, 15, 365);
        ComprasMinimasSumido = Math.Clamp(ComprasMinimasSumido, 1, 50);
    }
}

public sealed class ModelosMensagensStore
{
    private readonly string _caminho;

    public ModelosMensagensStore(string caminho) => _caminho = caminho;

    public static string CaminhoPadrao() => Path.Combine(
        PastasDoUsuario.LocalAppData, "NexusLS", "mensagens-clientes.json");

    public ModelosMensagens Carregar()
    {
        try
        {
            if (!File.Exists(_caminho)) return new();
            var m = JsonSerializer.Deserialize<ModelosMensagens>(File.ReadAllText(_caminho)) ?? new();
            m.DiasSumido = Math.Clamp(m.DiasSumido, 15, 365);
            m.ComprasMinimasSumido = Math.Clamp(m.ComprasMinimasSumido, 1, 50);
            return m;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            RegistroDeLog.Falha("ler os modelos de mensagens para clientes", ex);
            return new();
        }
    }

    public void Salvar(ModelosMensagens modelos)
    {
        modelos.Normalizar();
        Directory.CreateDirectory(Path.GetDirectoryName(_caminho)!);
        var tmp = _caminho + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(modelos, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, _caminho, overwrite: true);
    }
}

/// <summary>
/// Reúne as três listas para contato manual via WhatsApp: aniversariantes, cobrança (crediário vencido) e clientes sumidos.
/// Somente leitura no banco; nunca envia nada sozinho.
/// </summary>
public sealed class MensagensClientesService
{
    private readonly IDbContextFactory<PdvDbContext> _fabrica;
    private readonly Func<DateTime> _agora;

    public MensagensClientesService(IDbContextFactory<PdvDbContext> fabrica, Func<DateTime>? agora = null)
    {
        _fabrica = fabrica;
        _agora = agora ?? (() => DateTime.Now);
    }

    /// <summary>Clientes ativos que fazem aniversário de hoje até os próximos <paramref name="diasAFrente"/> dias.</summary>
    public async Task<IReadOnlyList<DestinatarioMensagem>> AniversariantesAsync(int diasAFrente = AvisosAoAbrir.DiasAvisoAniversario)
    {
        var hoje = _agora().Date;
        await using var db = await _fabrica.CreateDbContextAsync();
        var ativos = await db.Clientes.AsNoTracking()
            .Where(c => c.Ativo && c.DataNascimento != null)
            .ToListAsync();

        var resultado = new List<(int DiasAte, DestinatarioMensagem Item)>();
        foreach (var c in ativos)
        {
            var proximo = AvisosAoAbrir.AniversariantesProximos([c], hoje, diasAFrente).FirstOrDefault();
            if (proximo is null) continue;
            var quando = proximo.DiasAte == 0 ? "Hoje" : proximo.DiasAte == 1 ? "Amanhã" : $"Em {proximo.DiasAte} dias ({proximo.Data:dd/MM})";
            var detalhe = $"{quando} · {proximo.Idade} anos";
            resultado.Add((proximo.DiasAte, new DestinatarioMensagem(
                c.Id, c.Nome, c.Telefone, detalhe, Idade: proximo.Idade)));
        }

        return resultado
            .OrderBy(x => x.DiasAte)
            .ThenBy(x => x.Item.Nome, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => x.Item)
            .ToList();
    }

    /// <summary>Clientes ativos com telefone que serve para WhatsApp (aba Novidades), em ordem de nome.</summary>
    public async Task<IReadOnlyList<DestinatarioMensagem>> NovidadesAsync()
    {
        await using var db = await _fabrica.CreateDbContextAsync();
        var ativos = await db.Clientes.AsNoTracking()
            .Where(c => c.Ativo && c.Telefone != null && c.Telefone != "")
            .ToListAsync();
        return ativos
            .Select(c => new DestinatarioMensagem(c.Id, c.Nome, c.Telefone, ""))
            .Where(d => d.TemWhatsApp)
            .OrderBy(d => d.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Clientes ativos com títulos a prazo vencidos, do maior valor vencido para o menor.</summary>
    public async Task<IReadOnlyList<DestinatarioMensagem>> CobrancasAsync()
    {
        var hoje = _agora().Date;
        await using var db = await _fabrica.CreateDbContextAsync();

        var vendasPrazo = await db.Vendas.AsNoTracking()
            .Where(v => !v.Cancelada && v.ClienteId != null && (v.FormaPagamento == FormaPagamento.APrazo || v.PrazoParteCentavos > 0))
            .ToListAsync();
        if (vendasPrazo.Count == 0) return [];

        var clienteIds = vendasPrazo.Select(v => v.ClienteId!.Value).Distinct().ToList();
        var clientes = await db.Clientes.AsNoTracking()
            .Where(c => c.Ativo && clienteIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id);

        var pagamentos = await db.PagamentosCliente.AsNoTracking()
            .Where(p => clienteIds.Contains(p.ClienteId))
            .ToListAsync();
        var vendaIds = vendasPrazo.Select(v => v.Id).ToList();
        var ajustes = await db.AjustesTitulosPrazo.AsNoTracking()
            .Where(a => vendaIds.Contains(a.VendaId))
            .ToListAsync();

        var vendasPorCliente = vendasPrazo.GroupBy(v => v.ClienteId!.Value).ToDictionary(g => g.Key, g => g.ToList());
        var pagsPorCliente = pagamentos.GroupBy(p => p.ClienteId).ToDictionary(g => g.Key, g => g.ToList());
        var ajustesPorVenda = ajustes.GroupBy(a => a.VendaId).ToDictionary(g => g.Key, g => g.ToList());

        var lista = new List<DestinatarioMensagem>();
        foreach (var (id, cliente) in clientes)
        {
            var vendasDoCliente = vendasPorCliente.GetValueOrDefault(id) ?? [];
            var pagsDoCliente = pagsPorCliente.GetValueOrDefault(id) ?? [];
            var ajustesDoCliente = vendasDoCliente.SelectMany(v => ajustesPorVenda.GetValueOrDefault(v.Id) ?? []).ToList();

            var conta = ContaCorrente.Calcular(vendasDoCliente, pagsDoCliente, ajustesDoCliente);
            var vencidos = conta.Titulos.Where(t => t.SaldoCentavos > 0 && t.Vencimento.Date < hoje).ToList();
            var vencidoCentavos = vencidos.Sum(t => t.SaldoCentavos);
            if (vencidoCentavos <= 0) continue;

            var maisAntigo = vencidos.Min(t => t.Vencimento);
            var diasAtraso = Math.Max(1, (hoje - maisAntigo.Date).Days);
            var detalhe = $"Vencido: {Dinheiro.Formatar(vencidoCentavos)} · Total em aberto: {Dinheiro.Formatar(conta.SaldoDevedorCentavos)} · Venceu em {maisAntigo:dd/MM/yyyy} ({diasAtraso}d)";

            lista.Add(new DestinatarioMensagem(
                cliente.Id,
                cliente.Nome,
                cliente.Telefone,
                detalhe,
                DevidoCentavos: conta.SaldoDevedorCentavos,
                VencidoCentavos: vencidoCentavos,
                Vencimento: maisAntigo));
        }

        return lista
            .OrderByDescending(x => x.VencidoCentavos)
            .ThenBy(x => x.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Clientes ativos que tinham compras recorrentes e não compram há pelo menos <paramref name="diasSumido"/> dias.</summary>
    public async Task<IReadOnlyList<DestinatarioMensagem>> SumidosAsync(
        int diasSumido = RegraClientesSumidos.DiasSumido,
        int comprasMinimas = RegraClientesSumidos.ComprasMinimas)
    {
        var hoje = _agora().Date;
        await using var db = await _fabrica.CreateDbContextAsync();

        var resumoVendas = await db.Vendas.AsNoTracking()
            .Where(v => !v.Cancelada && v.ClienteId != null)
            .GroupBy(v => v.ClienteId!.Value)
            .Select(g => new
            {
                ClienteId = g.Key,
                Compras = g.Count(),
                TotalCentavos = g.Sum(v => v.TotalCentavos),
                UltimaCompra = g.Max(v => v.DataHora)
            })
            .ToListAsync();

        var candidatos = resumoVendas
            .Where(r => r.Compras >= comprasMinimas && (hoje - r.UltimaCompra.Date).Days >= diasSumido)
            .ToList();
        if (candidatos.Count == 0) return [];

        var ids = candidatos.Select(c => c.ClienteId).ToList();
        var clientes = await db.Clientes.AsNoTracking()
            .Where(c => c.Ativo && ids.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id);

        var lista = new List<(long Total, DestinatarioMensagem Item)>();
        foreach (var r in candidatos)
        {
            if (!clientes.TryGetValue(r.ClienteId, out var c)) continue;
            var dias = Math.Max(0, (hoje - r.UltimaCompra.Date).Days);
            var detalhe = $"Última compra há {dias} dias ({r.UltimaCompra:dd/MM/yyyy}) · {r.Compras} compras ({Dinheiro.Formatar(r.TotalCentavos)})";
            lista.Add((r.TotalCentavos, new DestinatarioMensagem(
                c.Id, c.Nome, c.Telefone, detalhe, DiasSemComprar: dias)));
        }

        return lista
            .OrderByDescending(x => x.Total)
            .ThenBy(x => x.Item.Nome, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => x.Item)
            .ToList();
    }
}
