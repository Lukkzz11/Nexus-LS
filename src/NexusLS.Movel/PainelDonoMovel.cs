using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using NexusLS.Core.Services;

namespace NexusLS.Movel;

/// <summary>
/// Aba "Painel" do celular (Painel do dono): vendas do dia, situação do caixa, contas a pagar/receber
/// e estoque baixo. Reaproveita <see cref="InicioService"/> (mesma regra do computador). Somente leitura
/// e sem dados pessoais (não sai nome de cliente, contraparte nem funcionário). Fica atrás do mesmo PIN de /api.
/// </summary>
public static class PainelDonoMovel
{
    public static void Mapear(WebApplication app)
    {
        app.MapGet("/api/painel", async (InicioService inicio) =>
        {
            var r = await inicio.ObterAsync();
            decimal? variacaoOntem = r.TotalOntemCentavos > 0
                ? Math.Round((r.TotalHojeCentavos - r.TotalOntemCentavos) * 100m / r.TotalOntemCentavos, 1)
                : null;

            return Results.Ok(new
            {
                dia = r.Dia.ToString("yyyy-MM-dd"),
                atualizadoEm = DateTime.Now.ToString("HH:mm"),
                vendasHoje = new
                {
                    quantidade = r.VendasHoje,
                    pecas = r.PecasHoje,
                    totalCentavos = r.TotalHojeCentavos,
                    ticketMedioCentavos = r.TicketMedioHojeCentavos,
                    canceladas = r.CanceladasHoje,
                    totalOntemCentavos = r.TotalOntemCentavos,
                    variacaoOntemPct = variacaoOntem
                },
                caixa = new
                {
                    aberto = r.CaixaAberto,
                    abertoDesde = r.CaixaAbertoDesde?.ToString("dd/MM HH:mm")
                },
                contasAPagar = new
                {
                    quantidade = r.ContasAPagarQuantidade,
                    totalCentavos = r.ContasAPagarTotalCentavos,
                    atrasadasCentavos = r.ContasAtrasadasCentavos,
                    itens = r.ContasAPagar.Select(c => new
                    {
                        descricao = c.Descricao,
                        vencimento = c.Vencimento.ToString("yyyy-MM-dd"),
                        valorCentavos = c.ValorCentavos,
                        atrasada = c.Atrasada
                    })
                },
                crediario = new
                {
                    clientesComDivida = r.ClientesComDivida,
                    dividaTotalCentavos = r.DividaTotalCentavos,
                    clientesComVencida = r.ClientesComDividaVencida,
                    dividaVencidaCentavos = r.DividaVencidaCentavos
                },
                estoqueBaixo = new
                {
                    totalAbaixoDoMinimo = r.ProdutosAbaixoDoMinimo,
                    piores = r.PioresEstoques.Select(p => new
                    {
                        nome = p.Nome,
                        estoque = p.Estoque,
                        minimo = p.Minimo
                    })
                },
                ultimosDias = r.UltimosDias.Select(d => new
                {
                    dia = d.Dia.ToString("yyyy-MM-dd"),
                    vendas = d.Vendas,
                    totalCentavos = d.TotalCentavos
                })
            });
        });
    }
}
