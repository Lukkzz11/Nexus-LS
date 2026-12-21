using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Comunicacao;
using NexusLS.Core.Data;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.Movel.Celular;

/// <summary>
/// Etapa E2 (docs/NEXUS_MOBILE.md 24.4 item 2 e 24.5): lista de vendas, detalhe e PDF do comprovante.
/// Só leitura. Nunca devolve custo nem lucro.
/// </summary>
public static class VendasCelular
{
    public static void Mapear(WebApplication app)
    {
        app.MapGet("/api/vendas", async (string? de, string? ate, string? texto, HttpContext ctx,
            IDbContextFactory<PdvDbContext> fabrica, CancellationToken ct) =>
        {
            if (AcessoCelular.ExigirAlguma(ctx, AcessoCelular.VerVendas) is { } negado) return negado;
            if (!TentarPeriodo(de, ate, out var inicio, out var fim, out var erro))
                return Results.Json(new { erro }, statusCode: StatusCodes.Status400BadRequest);

            await using var db = await fabrica.CreateDbContextAsync(ct);
            IQueryable<Venda> q = db.Vendas.AsNoTracking().Include(v => v.Itens).Include(v => v.Pagamentos).Include(v => v.Cliente)
                .Where(v => v.DataHora >= inicio && v.DataHora < fim);

            texto = texto?.Trim();
            if (!string.IsNullOrEmpty(texto))
            {
                if (texto.Length > 60)
                    return Results.Json(new { erro = "Texto muito longo." }, statusCode: StatusCodes.Status400BadRequest);
                var numero = texto.TrimStart('#');
                var padrao = $"%{texto}%";
                if (int.TryParse(numero, out var id))
                    q = q.Where(v => v.Id == id);
                else
                    q = q.Where(v => (v.Cliente != null && EF.Functions.Like(v.Cliente.Nome, padrao))
                                  || v.Itens.Any(i => EF.Functions.Like(i.NomeProduto, padrao)));
            }

            var vendas = await q.OrderByDescending(v => v.DataHora).ThenByDescending(v => v.Id).Take(200).ToListAsync(ct);
            var validas = vendas.Where(v => !v.Cancelada).ToList();
            return Results.Ok(new
            {
                de = inicio.ToString("yyyy-MM-dd"),
                ate = fim.AddDays(-1).ToString("yyyy-MM-dd"),
                quantidade = validas.Count,
                totalCentavos = validas.Sum(v => v.TotalCentavos),
                canceladas = vendas.Count - validas.Count,
                itens = vendas.Select(v => new
                {
                    id = v.Id,
                    dataHora = v.DataHora,
                    cliente = v.Cliente?.Nome,
                    totalCentavos = v.TotalCentavos,
                    pagamento = v.PagamentoTexto,
                    pecas = v.Itens.Sum(i => i.Quantidade),
                    cancelada = v.Cancelada
                })
            });
        });

        app.MapGet("/api/vendas/{id:int}", async (int id, HttpContext ctx, IDbContextFactory<PdvDbContext> fabrica, CancellationToken ct) =>
        {
            if (AcessoCelular.ExigirAlguma(ctx, AcessoCelular.VerVendas) is { } negado) return negado;
            await using var db = await fabrica.CreateDbContextAsync(ct);
            var v = await db.Vendas.AsNoTracking().Include(x => x.Itens).Include(x => x.Pagamentos).Include(x => x.Cliente)
                .FirstOrDefaultAsync(x => x.Id == id, ct);
            if (v is null) return Results.NotFound(new { erro = "Venda não encontrada." });

            var fone = RegrasWhatsApp.NormalizarTelefone(v.Cliente?.Telefone);
            return Results.Ok(new
            {
                id = v.Id,
                dataHora = v.DataHora,
                cliente = v.Cliente is null ? null : new { id = v.Cliente.Id, nome = v.Cliente.Nome, telefone = v.Cliente.Telefone },
                vendedor = v.Operador,
                subtotalCentavos = v.SubtotalCentavos,
                descontoCentavos = v.DescontoCentavos,
                acrescimoCentavos = v.AcrescimoCentavos,
                totalCentavos = v.TotalCentavos,
                pagamento = v.PagamentoTexto,
                pagamentos = v.Partes().Select(p => new { forma = Nome(p.Forma), valorCentavos = p.ValorCentavos, parcelas = p.Parcelas }),
                aPrazoCentavos = v.ValorAPrazoCentavos,
                cancelada = v.Cancelada,
                motivoCancelamento = v.Cancelada ? v.MotivoCancelamento : null,
                itens = v.Itens.Select(i => new
                {
                    produto = i.NomeProduto,
                    tamanho = i.Tamanho,
                    quantidade = i.Quantidade,
                    precoCentavos = i.PrecoUnitarioCentavos,
                    totalCentavos = i.TotalCentavos
                }),
                temTelefone = fone is not null
            });
        });

        // O mesmo PDF estreito que o WhatsApp do PC envia. inline = abre no leitor do celular; ?baixar=1 salva o arquivo.
        app.MapGet("/api/vendas/{id:int}/comprovante.pdf", async (int id, bool? baixar, HttpContext ctx, CupomService cupom) =>
        {
            if (AcessoCelular.ExigirAlguma(ctx, AcessoCelular.VerVendas) is { } negado) return negado;
            try
            {
                var (pdf, nome, _, _) = await cupom.ComprovanteEstreitoAsync(id);
                ctx.Response.Headers["Content-Disposition"] = (baixar == true ? "attachment" : "inline") + $"; filename=\"{nome}\"";
                return Results.File(pdf, "application/pdf");
            }
            catch (RegraDeNegocioException)
            {
                return Results.NotFound(new { erro = "Venda não encontrada." });
            }
        });

        // Link do WhatsApp (wa.me abre o app no celular) com a mensagem pronta; o PDF o usuário anexa pelo arquivo baixado.
        app.MapGet("/api/vendas/{id:int}/whatsapp", async (int id, string? telefone, HttpContext ctx, CupomService cupom) =>
        {
            if (AcessoCelular.ExigirAlguma(ctx, AcessoCelular.VerVendas) is { } negado) return negado;
            try
            {
                var (_, _, tel, mensagem) = await cupom.ComprovanteEstreitoAsync(id);
                var fone = RegrasWhatsApp.NormalizarTelefone(string.IsNullOrWhiteSpace(telefone) ? tel : telefone);
                if (fone is null)
                    return Results.Json(new { erro = "Informe um telefone com DDD para enviar." }, statusCode: StatusCodes.Status400BadRequest);
                return Results.Ok(new { link = $"https://wa.me/{fone}?text={Uri.EscapeDataString(mensagem)}", telefone = fone, mensagem });
            }
            catch (RegraDeNegocioException)
            {
                return Results.NotFound(new { erro = "Venda não encontrada." });
            }
        });
    }

    /// <summary>Período em dias inteiros: de (padrão hoje) até ate (padrão = de), no máximo 366 dias.</summary>
    internal static bool TentarPeriodo(string? de, string? ate, out DateTime inicio, out DateTime fim, out string erro)
    {
        erro = "";
        inicio = fim = default;
        var hoje = DateTime.Now.Date;
        var d = hoje;
        var a = hoje;
        if (!string.IsNullOrWhiteSpace(de) && !DateTime.TryParseExact(de, "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out d))
        {
            erro = "Data inicial inválida.";
            return false;
        }
        a = string.IsNullOrWhiteSpace(ate) ? d : a;
        if (!string.IsNullOrWhiteSpace(ate) && !DateTime.TryParseExact(ate, "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out a))
        {
            erro = "Data final inválida.";
            return false;
        }
        if (a < d || (a - d).TotalDays > 366)
        {
            erro = "Período inválido (no máximo 1 ano).";
            return false;
        }
        inicio = d.Date;
        fim = a.Date.AddDays(1);
        return true;
    }

    private static string Nome(FormaPagamento forma) => forma switch
    {
        FormaPagamento.Dinheiro => "Dinheiro",
        FormaPagamento.Pix => "Pix",
        FormaPagamento.CartaoDebito => "Cartão de débito",
        FormaPagamento.CartaoCredito => "Cartão de crédito",
        FormaPagamento.Cheque => "Cheque",
        FormaPagamento.APrazo => "A prazo",
        FormaPagamento.ValeTroca => "Vale-troca",
        _ => forma.ToString()
    };

    internal static IResult AindaNaoFeito(string oque) =>
        Results.Json(new { erro = $"Ainda não feito: {oque}." }, statusCode: StatusCodes.Status501NotImplemented);
}
