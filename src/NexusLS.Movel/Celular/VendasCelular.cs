using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;

namespace NexusLS.Movel.Celular;

/// <summary>
/// Etapa E2 (docs/NEXUS_MOBILE.md 24.4 item 2 e 24.5): lista de vendas, detalhe e PDF do comprovante.
/// Só leitura. ESQUELETO: as rotas existem e respondem 501 até serem feitas.
/// </summary>
public static class VendasCelular
{
    public static void Mapear(WebApplication app)
    {
        // TODO(Sonnet, E2): lista de vendas.
        //  - de/ate (yyyy-MM-dd, padrão hoje), texto (nº da venda, nome do cliente ou produto), no máx. 200 itens.
        //  - Resposta: id, numero, dataHora, cliente (nome), totalCentavos, formas (texto), cancelada.
        //  - Mesmas regras do PC para total (desconto/acréscimo): reaproveitar o que a tela Vendas do App usa.
        app.MapGet("/api/vendas", (string? de, string? ate, string? texto, IDbContextFactory<PdvDbContext> fabrica) =>
            AindaNaoFeito("lista de vendas"));

        // TODO(Sonnet, E2): detalhe — itens (produto, tamanho, qtd, preço, subtotal), desconto, acréscimo,
        //  pagamentos, cliente (nome e telefone, para sugerir no WhatsApp), vendedor. Sem custo/lucro se !Relatorios.
        app.MapGet("/api/vendas/{id:int}", (int id, IDbContextFactory<PdvDbContext> fabrica) =>
            AindaNaoFeito("detalhe da venda"));

        // TODO(Sonnet, E2): PDF com o MESMO gerador do PC (ver ComprovanteWindow / DocumentosPdf.ComprovanteVenda /
        //  ComprovanteEstreito.Gerar — usar o que o botão "Enviar por WhatsApp" da tela Vendas usa).
        //  Results.File(bytes, "application/pdf", $"comprovante-{numero}.pdf"), Content-Disposition inline.
        app.MapGet("/api/vendas/{id:int}/comprovante.pdf", (int id, IDbContextFactory<PdvDbContext> fabrica) =>
            AindaNaoFeito("PDF do comprovante"));
    }

    internal static IResult AindaNaoFeito(string oque) =>
        Results.Json(new { erro = $"Ainda não feito: {oque}." }, statusCode: StatusCodes.Status501NotImplemented);
}
