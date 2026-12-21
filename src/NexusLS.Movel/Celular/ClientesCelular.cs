using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;
using NexusLS.Core.Models;
using NexusLS.Core.Pdf;
using NexusLS.Core.Services;

namespace NexusLS.Movel.Celular;

/// <summary>
/// Etapas E3 e E4 (docs/NEXUS_MOBILE.md 24.4 item 3 e 24.5): clientes, conta e dar baixa.
/// As ÚNICAS gravações do site são aqui, e todas passam pelo ClienteService (mesmas regras do PC).
/// Tudo exige Permissao.Clientes.
/// </summary>
public static class ClientesCelular
{
    public sealed record PedidoCliente(string? Nome, string? Documento, string? Telefone, string? Email, string? Observacao);

    public sealed record PedidoPagamento(long ValorCentavos, FormaPagamento Forma, string? Observacao, string? ChaveRepeticao);

    /// <summary>Recebimentos já feitos, por chave de repetição: se o celular reenviar (sinal ruim), devolve o mesmo e não lança de novo.</summary>
    public sealed class RecebimentosFeitos
    {
        private static readonly TimeSpan Validade = TimeSpan.FromMinutes(10);
        private readonly ConcurrentDictionary<string, (DateTime Quando, ResultadoRecebimento Resultado)> _feitos = new(StringComparer.Ordinal);
        public bool TentarObter(string chave, out ResultadoRecebimento resultado)
        {
            if (_feitos.TryGetValue(chave, out var item) && DateTime.UtcNow - item.Quando < Validade)
            {
                resultado = item.Resultado;
                return true;
            }
            resultado = default!;
            return false;
        }

        public void Guardar(string chave, ResultadoRecebimento resultado)
        {
            foreach (var velho in _feitos.Where(p => DateTime.UtcNow - p.Value.Quando >= Validade).Select(p => p.Key).ToList())
                _feitos.TryRemove(velho, out _);
            _feitos[chave] = (DateTime.UtcNow, resultado);
        }

        /// <summary>Um recebimento por vez: dois toques seguidos com a mesma chave não gravam duas vezes.</summary>
        public SemaphoreSlim Trava { get; } = new(1, 1);
    }

    public static void Mapear(WebApplication app)
    {
        app.MapGet("/api/clientes", async (string? texto, HttpContext ctx, ClienteService clientes, CancellationToken ct) =>
        {
            if (AcessoCelular.Exigir(ctx, Permissao.Clientes) is { } negado) return negado;
            if (texto is { Length: > 60 })
                return Erro("Texto muito longo.");

            var lista = (await clientes.BuscarAsync(texto)).Take(50).ToList();
            var contas = await clientes.ContasAsync();
            var hoje = DateTime.Today;
            return Results.Ok(new
            {
                itens = lista.Select(c =>
                {
                    contas.TryGetValue(c.Id, out var conta);
                    return new
                    {
                        id = c.Id,
                        nome = c.Nome,
                        telefone = c.Telefone,
                        dividaCentavos = conta?.SaldoDevedorCentavos ?? 0,
                        vencidoCentavos = conta?.Titulos.Where(t => t.VencidoEm(hoje)).Sum(t => t.SaldoCentavos) ?? 0,
                        creditoCentavos = c.CreditoCentavos
                    };
                })
            });
        });

        app.MapGet("/api/clientes/{id:int}", async (int id, HttpContext ctx, ClienteService clientes) =>
        {
            if (AcessoCelular.Exigir(ctx, Permissao.Clientes) is { } negado) return negado;
            var c = await clientes.ObterAtivoAsync(id);
            if (c is null) return Results.NotFound(new { erro = "Cliente não encontrado." });

            var conta = await clientes.ContaAsync(id);
            var pagamentos = await clientes.PagamentosAsync(id);
            var historico = await clientes.HistoricoAsync(id);
            var hoje = DateTime.Today;
            return Results.Ok(new
            {
                id = c.Id,
                nome = c.Nome,
                documento = c.DocumentoFormatado,
                telefone = c.Telefone,
                email = c.Email,
                observacao = c.Observacao,
                limiteCentavos = c.LimiteCreditoCentavos,
                creditoCentavos = c.CreditoCentavos,
                dividaCentavos = conta.SaldoDevedorCentavos,
                vencidoCentavos = conta.Titulos.Where(t => t.VencidoEm(hoje)).Sum(t => t.SaldoCentavos),
                disponivelCentavos = c.LimiteCreditoCentavos > 0 ? c.LimiteCreditoCentavos - conta.SaldoDevedorCentavos : (long?)null,
                titulos = conta.Titulos.Where(t => !t.Quitado).Select(t => new
                {
                    vendaId = t.VendaId,
                    parcela = t.Parcela,
                    totalParcelas = t.TotalParcelas,
                    dataVenda = t.DataVenda,
                    vencimento = t.Vencimento,
                    vencido = t.VencidoEm(hoje),
                    saldoCentavos = t.SaldoCentavos
                }),
                pagamentos = pagamentos.Take(20).Select(p => new
                {
                    id = p.Id,
                    dataHora = p.DataHora,
                    valorCentavos = p.ValorCentavos,
                    forma = NomeForma(p.Forma),
                    observacao = p.Observacao
                }),
                compras = historico.Vendas.Take(10).Select(v => new
                {
                    id = v.Id,
                    dataHora = v.DataHora,
                    totalCentavos = v.TotalCentavos,
                    cancelada = v.Cancelada
                })
            });
        });

        app.MapPost("/api/clientes", async (PedidoCliente pedido, HttpContext ctx, ClienteService clientes) =>
        {
            if (AcessoCelular.Exigir(ctx, Permissao.Clientes) is { } negado) return negado;
            try
            {
                var dados = new DadosCliente(pedido.Nome ?? "", pedido.Documento, pedido.Telefone, pedido.Observacao,
                    LimiteCreditoCentavos: 0, Email: pedido.Email, ExigirDocumento: clientes.ExigirDocumentoNaTela);
                var c = await clientes.CadastrarPeloCelularAsync(dados, AcessoCelular.Sessao(ctx).Pessoa.Nome);
                return Results.Ok(new { id = c.Id, nome = c.Nome });
            }
            catch (RegraDeNegocioException ex)
            {
                return Erro(ex.Message);
            }
        });

        app.MapPut("/api/clientes/{id:int}", async (int id, PedidoCliente pedido, HttpContext ctx, ClienteService clientes) =>
        {
            if (AcessoCelular.Exigir(ctx, Permissao.Clientes) is { } negado) return negado;
            var atual = await clientes.ObterAtivoAsync(id);
            if (atual is null) return Results.NotFound(new { erro = "Cliente não encontrado." });
            try
            {
                // O celular só muda os 5 campos básicos; o resto do cadastro (endereço, limite, atacado...) fica como está.
                var dados = new DadosCliente(pedido.Nome ?? "", pedido.Documento, pedido.Telefone, pedido.Observacao,
                    atual.LimiteCreditoCentavos, atual.RazaoSocial, pedido.Email, clientes.ExigirDocumentoNaTela,
                    atual.Cidade, atual.Estado, atual.Endereco, atual.Numero, atual.Bairro, atual.Complemento, atual.Cep,
                    atual.InscricaoEstadual, atual.DataNascimento, atual.CompraNoAtacado);
                await clientes.EditarPeloCelularAsync(id, dados, AcessoCelular.Sessao(ctx).Pessoa.Nome);
                return Results.Ok(new { id, nome = dados.Nome.Trim() });
            }
            catch (RegraDeNegocioException ex)
            {
                return Erro(ex.Message);
            }
        });

        // Prévia da baixa: quanto quita e quanto sobra como crédito. Não grava.
        app.MapGet("/api/clientes/{id:int}/pagamentos/previa", async (int id, long valorCentavos, HttpContext ctx, ClienteService clientes) =>
        {
            if (AcessoCelular.Exigir(ctx, Permissao.Clientes) is { } negado) return negado;
            if (await clientes.ObterAtivoAsync(id) is null) return Results.NotFound(new { erro = "Cliente não encontrado." });
            if (valorCentavos <= 0) return Erro("Informe um valor maior que zero.");
            var (quita, credito, depois) = await clientes.PreverRecebimentoAsync(id, valorCentavos);
            return Results.Ok(new { quitaCentavos = quita, viraCreditoCentavos = credito, dividaDepoisCentavos = depois });
        });

        app.MapPost("/api/clientes/{id:int}/pagamentos", async (int id, PedidoPagamento pedido, HttpContext ctx,
            ClienteService clientes, RecebimentosFeitos feitos) =>
        {
            if (AcessoCelular.Exigir(ctx, Permissao.Clientes) is { } negado) return negado;
            var sessao = AcessoCelular.Sessao(ctx);
            var chave = string.IsNullOrWhiteSpace(pedido.ChaveRepeticao) ? null : $"{sessao.Id}|{id}|{pedido.ChaveRepeticao}";

            try
            {
                ResultadoRecebimento? r = null;
                var repetido = false;
                await feitos.Trava.WaitAsync();
                try
                {
                    if (chave is not null && feitos.TentarObter(chave, out var anterior))
                    {
                        r = anterior;
                        repetido = true;
                    }
                    else
                    {
                        r = await clientes.ReceberDoClienteAsync(id, pedido.ValorCentavos, pedido.Forma, pedido.Observacao, sessao.Pessoa.Nome);
                        if (chave is not null) feitos.Guardar(chave, r);
                    }
                }
                finally
                {
                    feitos.Trava.Release();
                }

                return Results.Ok(new
                {
                    repetido,
                    pagamentoId = r.Pagamento?.Id,
                    quitadoCentavos = r.QuitadoCentavos,
                    creditoGeradoCentavos = r.CreditoGeradoCentavos,
                    creditoAtualCentavos = r.CreditoAtualCentavos,
                    dividaDepoisCentavos = r.DividaDepoisCentavos
                });
            }
            catch (RegraDeNegocioException ex)
            {
                return Erro(ex.Message);
            }
        });

        app.MapGet("/api/clientes/{id:int}/pagamentos/{pid:int}/recibo.pdf", async (int id, int pid, bool? baixar, HttpContext ctx,
            IDbContextFactory<PdvDbContext> fabrica, ClienteService clientes, ConfiguracaoService configuracao) =>
        {
            if (AcessoCelular.Exigir(ctx, Permissao.Clientes) is { } negado) return negado;
            await using var db = await fabrica.CreateDbContextAsync();
            var pagamento = await db.PagamentosCliente.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid && p.ClienteId == id);
            var cliente = await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
            if (pagamento is null || cliente is null) return Results.NotFound(new { erro = "Pagamento não encontrado." });

            var conta = await clientes.ContaAsync(id);
            var loja = await configuracao.ObterAsync();
            var pdf = DocumentosPdf.ReciboDoPagamentoDoCliente(cliente, pagamento, conta.SaldoDevedorCentavos, cliente.CreditoCentavos, loja);
            ctx.Response.Headers["Content-Disposition"] =
                (baixar == true ? "attachment" : "inline") + $"; filename=\"{DocumentosPdf.NomeReciboDoPagamento(pagamento)}\"";
            return Results.File(pdf, "application/pdf");
        });
    }

    private static IResult Erro(string mensagem) =>
        Results.Json(new { erro = mensagem }, statusCode: StatusCodes.Status400BadRequest);

    private static string NomeForma(FormaPagamento forma) => forma switch
    {
        FormaPagamento.Dinheiro => "Dinheiro",
        FormaPagamento.Pix => "Pix",
        FormaPagamento.CartaoDebito => "Cartão de débito",
        FormaPagamento.CartaoCredito => "Cartão de crédito",
        FormaPagamento.Cheque => "Cheque",
        _ => forma.ToString()
    };
}
