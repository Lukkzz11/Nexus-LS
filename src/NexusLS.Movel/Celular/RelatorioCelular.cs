using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Diagnostico;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using ZXing;
using ZXing.Common;

namespace NexusLS.Movel.Celular;

/// <summary>Relatório do dia pelo QR, fechar o caixa e desligar o computador, pelo celular.</summary>
public static class RelatorioCelular
{
    /// <summary>Quem vê o relatório completo (tem todos os valores do dia).</summary>
    public const Permissao VerRelatorio = Permissao.Caixa | Permissao.Relatorios;

    /// <summary>Tempo para quem está no computador cancelar o desligamento.</summary>
    public const int SegundosParaDesligar = 60;

    private const int MaiorFoto = 1600 * 1600;

    public sealed record PedidoImprimir(string? Data);
    public sealed record PedidoFechar(long? DinheiroCentavos, long? CartaoCentavos, long? PixCentavos, string? Observacao, bool Imprimir);
    public sealed record PedidoDesligar(bool MesmoAssim);

    // Um fechamento por vez: dois toques seguidos não podem gravar duas versões.
    private static readonly SemaphoreSlim Fechando = new(1, 1);

    public static void Mapear(WebApplication app)
    {
        app.MapGet("/api/relatorio/dia", async (string? data, HttpContext ctx, IDbContextFactory<PdvDbContext> fabrica, CancellationToken ct) =>
        {
            if (AcessoCelular.ExigirAlguma(ctx, VerRelatorio) is { } negado) return negado;
            if (!DateTime.TryParseExact(data, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var dia))
                return Erro("Data inválida.");
            return Results.Ok(Resposta(await RelatorioDiaQr.MontarAsync(fabrica, dia, ct)));
        });

        // A foto do QR vem já em tons de cinza (um byte por ponto), então não precisa de biblioteca de imagem.
        app.MapPost("/api/relatorio/ler", async (int largura, int altura, HttpContext ctx, CancellationToken ct) =>
        {
            if (AcessoCelular.ExigirAlguma(ctx, VerRelatorio) is { } negado) return negado;
            if (largura < 50 || altura < 50 || (long)largura * altura > MaiorFoto) return Erro("Foto inválida.");
            var pontos = new byte[largura * altura];
            try { await ctx.Request.Body.ReadExactlyAsync(pontos, ct); }
            catch (EndOfStreamException) { return Erro("A foto chegou incompleta. Tente de novo."); }

            var fonte = new RGBLuminanceSource(pontos, largura, altura, RGBLuminanceSource.BitmapFormat.Gray8);
            var leitor = new BarcodeReaderGeneric
            {
                AutoRotate = true,
                Options = new DecodingOptions { TryHarder = true, PossibleFormats = new[] { BarcodeFormat.QR_CODE } }
            };
            var texto = leitor.Decode(fonte)?.Text;
            if (texto is null) return Erro("Não achei o QR na foto. Chegue mais perto e fotografe de novo.");
            return RelatorioDiaQr.LerCodigo(texto) is { } dia
                ? Results.Ok(new { data = dia.ToString("yyyy-MM-dd") })
                : Erro("Este QR não é um relatório do Nexus.");
        });

        app.MapPost("/api/relatorio/imprimir", async (PedidoImprimir pedido, HttpContext ctx, OpcoesCelular celular) =>
        {
            if (AcessoCelular.ExigirAlguma(ctx, VerRelatorio) is { } negado) return negado;
            if (!DateTime.TryParse(pedido.Data, System.Globalization.CultureInfo.InvariantCulture, out var dia)) return Erro("Data inválida.");
            if (celular.Pc is null) return Erro("Este computador não imprime pelo celular.");
            try { await celular.Pc.ImprimirRelatorioAsync(dia); }
            catch (Exception ex) when (ex is RegraDeNegocioException or InvalidOperationException) { return Erro(ex.Message); }
            return Results.Ok(new { ok = true });
        });

        app.MapGet("/api/caixa", async (HttpContext ctx, CaixaService caixa) =>
        {
            if (AcessoCelular.Exigir(ctx, Permissao.Caixa) is { } negado) return negado;
            if (await caixa.ObterAbertoAsync() is not { } turno) return Results.Ok(new { aberto = false });
            var r = await caixa.ResumoAsync(turno.Id);
            return Results.Ok(new
            {
                aberto = true,
                numero = turno.Id,
                desde = turno.DataAbertura,
                vendas = r.VendasValidas,
                dinheiroCentavos = r.EsperadoDinheiroCentavos,
                cartaoCentavos = r.EsperadoCartaoCentavos,
                pixCentavos = r.EsperadoPixCentavos
            });
        });

        app.MapPost("/api/caixa/fechar", async (PedidoFechar pedido, HttpContext ctx, CaixaService caixa, OpcoesCelular celular) =>
        {
            if (AcessoCelular.Exigir(ctx, Permissao.Caixa) is { } negado) return negado;
            if (celular.Pc?.VendaEmAndamento == true) return Erro("Há uma venda em andamento no computador. Termine a venda antes de fechar.");

            FechamentoCaixa fechamento;
            await Fechando.WaitAsync();
            try
            {
                if (await caixa.ObterAbertoAsync() is not { } turno) return Erro("Não há caixa aberto.");
                var r = await caixa.ResumoAsync(turno.Id);
                // Campo vazio = confere com o esperado, igual ao fechamento rápido do computador.
                fechamento = await caixa.FecharAsync(turno.Id, new ConferenciaCaixa(
                    pedido.DinheiroCentavos ?? r.EsperadoDinheiroCentavos,
                    pedido.CartaoCentavos ?? r.EsperadoCartaoCentavos,
                    pedido.PixCentavos ?? r.EsperadoPixCentavos,
                    pedido.Observacao));
            }
            catch (RegraDeNegocioException ex) { return Erro(ex.Message); }
            finally { Fechando.Release(); }

            string? aviso = null;
            if (celular.Pc is { } pc)
            {
                // O caixa já fechou: falha aqui vira aviso, nunca "não fechou".
                try { await pc.DepoisDeFecharCaixaAsync(); }
                catch (Exception ex) { RegistroDeLog.Erro("Fechamento pelo celular: falha depois de fechar.", ex); }
                if (pedido.Imprimir)
                {
                    try { await pc.ImprimirRelatorioAsync(DateTime.Today); }
                    catch (Exception ex) { aviso = "Caixa fechado, mas o relatório não imprimiu: " + ex.Message; }
                }
            }
            return Results.Ok(new { numero = fechamento.TurnoId, diferencaCentavos = fechamento.DiferencaTotalCentavos, aviso });
        });

        app.MapPost("/api/pc/desligar", async (PedidoDesligar pedido, HttpContext ctx, CaixaService caixa, OpcoesCelular celular) =>
        {
            if (AcessoCelular.Exigir(ctx, Permissao.Configuracoes) is { } negado) return negado;
            if (celular.Pc is not { } pc) return Erro("Este computador não pode ser desligado pelo celular.");

            var avisos = new List<string>();
            if (pc.VendaEmAndamento) avisos.Add("Há uma venda em andamento no computador.");
            if (await caixa.ObterAbertoAsync() is not null) avisos.Add("O caixa ainda está aberto.");
            if (avisos.Count > 0 && !pedido.MesmoAssim)
                return Results.Json(new { erro = string.Join(" ", avisos), avisos }, statusCode: StatusCodes.Status409Conflict);

            RegistroDeLog.Erro($"Desligamento do computador pedido pelo celular por {AcessoCelular.Sessao(ctx).Pessoa.Nome}.",
                new OperationCanceledException("registro"));
            pc.Desligar(SegundosParaDesligar);
            return Results.Ok(new { segundos = SegundosParaDesligar });
        });

        app.MapPost("/api/pc/cancelar-desligamento", (HttpContext ctx, OpcoesCelular celular) =>
        {
            if (AcessoCelular.Exigir(ctx, Permissao.Configuracoes) is { } negado) return negado;
            celular.Pc?.CancelarDesligamento();
            return Results.Ok(new { ok = true });
        });
    }

    private static IResult Erro(string mensagem) => Results.Json(new { erro = mensagem }, statusCode: StatusCodes.Status400BadRequest);

    private static object Resposta(RelatorioDiaCompleto r) => new
    {
        data = r.Dia.ToString("yyyy-MM-dd"),
        vendas = r.Vendas,
        canceladas = r.Canceladas,
        pecas = r.Pecas,
        totalCentavos = r.TotalCentavos,
        descontoCentavos = r.DescontoCentavos,
        acrescimoCentavos = r.AcrescimoCentavos,
        porForma = r.PorForma.Select(f => new { forma = SelecaoPagamento.Nome(f.Forma), vendas = f.Vendas, valorCentavos = f.TotalCentavos }),
        lista = r.Lista.Select(v => new
        {
            id = v.Id, dataHora = v.DataHora, vendedor = v.Vendedor, cliente = v.Cliente, pagamento = v.Pagamento,
            totalCentavos = v.TotalCentavos, pecas = v.Pecas, cancelada = v.Cancelada
        })
    };
}
