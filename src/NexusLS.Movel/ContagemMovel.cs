using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Diagnostico;
using NexusLS.Core.Services;

namespace NexusLS.Movel;

/// <summary>Uma peça contada no celular. "NoSistema" é o estoque no momento da primeira contagem daquele tamanho.</summary>
public sealed record ItemContado(int ProdutoId, string Nome, string? Referencia, string Tamanho, int NoSistema, int Contado, DateTime Hora);

public sealed record TamanhoContado(string Tamanho, int Contado);

public sealed record PedidoContagem(int ProdutoId, List<TamanhoContado>? Tamanhos);

/// <summary>
/// Conferência de estoque pelo celular. NÃO grava no banco da loja: a contagem fica num arquivo próprio
/// (<c>contagem-movel.json</c>) e, ao finalizar, vira uma planilha no formato que o Nexus já importa em
/// Planilhas &gt; Contagem. Quem aplica no estoque é o computador, com a conferência de sempre (quantidade que mudou
/// depois da contagem, por exemplo uma venda, não é gravada).
/// </summary>
public sealed class ContagemMovel
{
    public const int MaximoPorPeca = 100_000;
    private readonly IDbContextFactory<PdvDbContext> _fabrica;
    private readonly string _pasta;
    private readonly Func<DateTime> _agora;
    private readonly object _trava = new();

    public ContagemMovel(IDbContextFactory<PdvDbContext> fabrica, string? pasta = null, Func<DateTime>? agora = null)
    {
        _fabrica = fabrica;
        _pasta = pasta ?? PastaPadrao();
        _agora = agora ?? (() => DateTime.Now);
    }

    public static string PastaPadrao() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NexusLS");

    public static string PastaDasPlanilhas(string pasta) => Path.Combine(pasta, "contagens-movel");
    private string Arquivo => Path.Combine(_pasta, "contagem-movel.json");

    public IReadOnlyList<ItemContado> Listar()
    {
        lock (_trava) return Ler().OrderBy(i => i.Nome, StringComparer.CurrentCultureIgnoreCase).ThenBy(i => i.Tamanho).ToList();
    }

    /// <summary>Guarda as quantidades contadas de um produto. Devolve o erro em texto, ou nulo se deu certo.</summary>
    public async Task<string?> RegistrarAsync(PedidoContagem pedido, CancellationToken ct = default)
    {
        if (pedido.Tamanhos is null || pedido.Tamanhos.Count == 0) return "Informe a quantidade contada.";
        if (pedido.Tamanhos.Any(t => t.Contado < 0 || t.Contado > MaximoPorPeca))
            return $"A quantidade contada precisa estar entre 0 e {MaximoPorPeca}.";

        await using var db = await _fabrica.CreateDbContextAsync(ct);
        var produto = await db.Produtos.AsNoTracking().Include(p => p.Tamanhos).FirstOrDefaultAsync(p => p.Id == pedido.ProdutoId, ct);
        if (produto is null || !produto.Ativo) return "Produto não encontrado.";

        var porNome = produto.Tamanhos.ToDictionary(t => t.Tamanho, StringComparer.OrdinalIgnoreCase);
        foreach (var t in pedido.Tamanhos)
            if (!porNome.ContainsKey(t.Tamanho ?? "")) return $"O produto não tem o tamanho \"{t.Tamanho}\".";

        lock (_trava)
        {
            var itens = Ler();
            foreach (var t in pedido.Tamanhos)
            {
                var tam = porNome[t.Tamanho];
                var existente = itens.FindIndex(i => i.ProdutoId == produto.Id && string.Equals(i.Tamanho, tam.Tamanho, StringComparison.OrdinalIgnoreCase));
                // O "no sistema" fica o da primeira contagem: é com ele que o computador confere se algo mudou depois.
                var noSistema = existente >= 0 ? itens[existente].NoSistema : tam.Estoque;
                var item = new ItemContado(produto.Id, produto.Nome, produto.Referencia, tam.Tamanho, noSistema, t.Contado, _agora());
                if (existente >= 0) itens[existente] = item; else itens.Add(item);
            }
            Gravar(itens);
        }
        return null;
    }

    public void Limpar()
    {
        lock (_trava) Gravar(new List<ItemContado>());
    }

    /// <summary>Gera a planilha na pasta própria e zera a contagem. Devolve o caminho, ou nulo se não há nada contado.</summary>
    public string? Finalizar()
    {
        lock (_trava)
        {
            var itens = Ler();
            if (itens.Count == 0) return null;

            var linhas = new List<string[]>
            {
                new[] { PlanilhaDeContagem.ColunaCodigo, PlanilhaDeContagem.ColunaNome, "Referência", PlanilhaDeContagem.ColunaTamanho,
                        PlanilhaDeContagem.ColunaNoSistema, PlanilhaDeContagem.ColunaContado, PlanilhaDeContagem.ColunaCusto, PlanilhaDeContagem.ColunaVarejo }
            };
            foreach (var i in itens.OrderBy(i => i.Nome, StringComparer.CurrentCultureIgnoreCase).ThenBy(i => i.Tamanho))
                linhas.Add(new[]
                {
                    i.ProdutoId.ToString(CultureInfo.InvariantCulture), i.Nome, i.Referencia ?? "",
                    i.Tamanho == NexusLS.Core.Models.Tamanhos.SemTamanho ? "" : i.Tamanho,
                    i.NoSistema.ToString(CultureInfo.InvariantCulture), i.Contado.ToString(CultureInfo.InvariantCulture), "", ""
                });

            var destino = PastaDasPlanilhas(_pasta);
            Directory.CreateDirectory(destino);
            var caminho = Path.Combine(destino, $"contagem-{_agora():yyyy-MM-dd-HHmmss}.csv");
            File.WriteAllText(caminho, ExportadorCsv.Tabela(linhas), new System.Text.UTF8Encoding(true));
            Gravar(new List<ItemContado>());
            return caminho;
        }
    }

    private List<ItemContado> Ler()
    {
        try
        {
            if (!File.Exists(Arquivo)) return new List<ItemContado>();
            return JsonSerializer.Deserialize<List<ItemContado>>(File.ReadAllText(Arquivo)) ?? new List<ItemContado>();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            RegistroDeLog.Falha("ler a contagem do celular", ex);
            return new List<ItemContado>();
        }
    }

    private void Gravar(List<ItemContado> itens)
    {
        Directory.CreateDirectory(_pasta);
        var temporario = Arquivo + ".tmp";
        File.WriteAllText(temporario, JsonSerializer.Serialize(itens));
        File.Move(temporario, Arquivo, overwrite: true);
    }

    public static void Mapear(WebApplication app)
    {
        app.MapGet("/api/contagem", (ContagemMovel contagem) => Results.Ok(new { itens = contagem.Listar() }));

        app.MapPost("/api/contagem", async (PedidoContagem pedido, ContagemMovel contagem, CancellationToken ct) =>
        {
            var erro = await contagem.RegistrarAsync(pedido, ct);
            return erro is null ? Results.Ok(new { itens = contagem.Listar() }) : Results.BadRequest(new { erro });
        });

        app.MapPost("/api/contagem/limpar", (ContagemMovel contagem) =>
        {
            contagem.Limpar();
            return Results.Ok(new { itens = Array.Empty<ItemContado>() });
        });

        app.MapPost("/api/contagem/finalizar", (ContagemMovel contagem) =>
        {
            var caminho = contagem.Finalizar();
            return caminho is null
                ? Results.BadRequest(new { erro = "Não há nada contado ainda." })
                : Results.Ok(new { arquivo = caminho, pasta = Path.GetDirectoryName(caminho) });
        });
    }
}
