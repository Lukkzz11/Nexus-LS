using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.Movel.Celular;

/// <summary>
/// Etapas E3 e E4 (docs/NEXUS_MOBILE.md 24.4 item 3 e 24.5): clientes, conta e dar baixa.
/// As ÚNICAS gravações do site são aqui, e todas passam pelo ClienteService (mesmas regras do PC).
/// Tudo exige Permissao.Clientes. ESQUELETO: as rotas existem e respondem 501 até serem feitas.
/// </summary>
public static class ClientesCelular
{
    public sealed record PedidoPagamento(long ValorCentavos, FormaPagamento Forma, string? Observacao, string? ChaveRepeticao);

    public static void Mapear(WebApplication app)
    {
        // TODO(Sonnet, E3): busca por nome, CPF ou telefone (ClienteService já tem busca? usar a mesma da tela Clientes).
        //  Resposta: id, nome, telefone, saldoDevedorCentavos, vencidoCentavos. Máx. 50.
        app.MapGet("/api/clientes", (string? texto, HttpContext ctx) =>
            AcessoCelular.Exigir(ctx, Permissao.Clientes) ?? VendasCelular.AindaNaoFeito("busca de clientes"));

        // TODO(Sonnet, E3): ficha + conta: dados do cadastro, limite, ContaCorrente.Calcular (títulos em aberto,
        //  pagamentos feitos), e o crédito do cliente quando a E4b existir.
        app.MapGet("/api/clientes/{id:int}", (int id, HttpContext ctx) =>
            AcessoCelular.Exigir(ctx, Permissao.Clientes) ?? VendasCelular.AindaNaoFeito("ficha do cliente"));

        // TODO(Sonnet, E4): cadastrar com ClienteService.CadastrarAsync(DadosCliente). RegraDeNegocioException -> 400 {erro}.
        //  Registrar em Atividades com "(pelo celular)" e o nome da sessão.
        app.MapPost("/api/clientes", (HttpContext ctx) =>
            AcessoCelular.Exigir(ctx, Permissao.Clientes) ?? VendasCelular.AindaNaoFeito("cadastrar cliente"));

        // TODO(Sonnet, E4): editar com o mesmo método que a tela Clientes do PC usa.
        app.MapPut("/api/clientes/{id:int}", (int id, HttpContext ctx) =>
            AcessoCelular.Exigir(ctx, Permissao.Clientes) ?? VendasCelular.AindaNaoFeito("editar cliente"));

        // TODO(Sonnet, E4): dar baixa com ClienteService.RegistrarPagamentoAsync.
        //  - ChaveRepeticao: se já veio essa chave nos últimos 10 min, devolver o mesmo pagamento (celular reenviou).
        //  - Operador = AcessoCelular.Sessao(ctx).Pessoa.Nome (hoje o serviço usa OperadorAtual.Nome: passar por parâmetro).
        //  - Valor maior que a dívida: hoje o serviço RECUSA. Decisão do Lucas: vira crédito (E4b, ver 24.9). Até lá, 400.
        app.MapPost("/api/clientes/{id:int}/pagamentos", (int id, PedidoPagamento pedido, HttpContext ctx) =>
            AcessoCelular.Exigir(ctx, Permissao.Clientes) ?? VendasCelular.AindaNaoFeito("dar baixa"));

        // TODO(Sonnet, E4): recibo do pagamento em PDF (há recibo no PC? procurar em DocumentosPdf/PdfsDoNexus; senão criar).
        app.MapGet("/api/clientes/{id:int}/pagamentos/{pid:int}/recibo.pdf", (int id, int pid, HttpContext ctx) =>
            AcessoCelular.Exigir(ctx, Permissao.Clientes) ?? VendasCelular.AindaNaoFeito("recibo do pagamento"));
    }
}
