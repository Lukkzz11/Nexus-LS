using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NexusLS.Core.Models;

namespace NexusLS.Movel.Celular;

/// <summary>
/// Entrar pelo QR, sair e "quem sou eu". Também o porteiro das rotas /api quando o modo celular está ligado
/// (chamado pelo middleware do ServidorMovel).
/// </summary>
public static class AcessoCelular
{
    /// <summary>Rotas que respondem sem sessão (só a troca do código do QR).</summary>
    public const string RotaEntrar = "/api/entrar";

    private const string ChaveSessao = "nexus.sessao-celular";

    public sealed record PedidoEntrar(string? Codigo);

    /// <summary>
    /// Confere o cookie. Devolve true e guarda a sessão no HttpContext quando está tudo certo.
    /// </summary>
    public static bool Autorizar(HttpContext contexto, SessoesCelular sessoes)
    {
        var sessao = sessoes.Conferir(contexto.Request.Cookies[SessoesCelular.NomeDoCookie]);
        if (sessao is null)
            return false;
        contexto.Items[ChaveSessao] = sessao;
        return true;
    }

    /// <summary>Sessão do pedido atual (sempre existe nas rotas atrás do porteiro).</summary>
    public static SessaoCelular Sessao(HttpContext contexto) =>
        (SessaoCelular)(contexto.Items[ChaveSessao] ?? throw new InvalidOperationException("Rota sem sessão do celular."));

    /// <summary>403 quando a pessoa do celular não tem a permissão; null quando pode seguir.</summary>
    public static IResult? Exigir(HttpContext contexto, Permissao permissao) =>
        Sessao(contexto).Pessoa.Pode(permissao)
            ? null
            : Results.Json(new { erro = "Seu usuário não tem permissão para isso." }, statusCode: StatusCodes.Status403Forbidden);

    /// <summary>403 quando a pessoa não tem NENHUMA das permissões; null quando pode seguir.</summary>
    public static IResult? ExigirAlguma(HttpContext contexto, Permissao permissoes) =>
        Sessao(contexto).Pessoa.PodeAlguma(permissoes)
            ? null
            : Results.Json(new { erro = "Seu usuário não tem permissão para isso." }, statusCode: StatusCodes.Status403Forbidden);

    /// <summary>Quem pode ver as vendas: quem vende, mexe no caixa ou vê relatórios.</summary>
    public const Permissao VerVendas = Permissao.Vender | Permissao.Caixa | Permissao.Relatorios;

    /// <summary>
    /// O que cada rota que já existia no Nexus Móvel exige no modo celular (a pessoa precisa ter pelo menos UMA destas).
    /// Null = qualquer pessoa conectada (consulta de preço e produto). As rotas novas conferem sozinhas.
    /// </summary>
    public static Permissao? ExigidaPelaRota(PathString caminho)
    {
        if (caminho.StartsWithSegments("/api/painel"))
            return Permissao.Relatorios | Permissao.Financeiro;
        if (caminho.StartsWithSegments("/api/vendas/resumo") || caminho.StartsWithSegments("/api/vendas/busca"))
            return VerVendas;
        if (caminho.StartsWithSegments("/api/contagem"))
            return Permissao.Estoque;
        if (caminho.StartsWithSegments("/api/documentos"))
            return Permissao.Estoque | Permissao.Relatorios;
        return null;
    }

    public static void Mapear(WebApplication app)
    {
        app.MapPost(RotaEntrar, (PedidoEntrar pedido, HttpContext contexto, OpcoesCelular celular) =>
        {
            var pessoa = celular.Codigos.Usar(pedido.Codigo);
            if (pessoa is null)
                return Results.Json(new { erro = "Este QR já foi usado ou venceu. Gere outro no Nexus." }, statusCode: StatusCodes.Status401Unauthorized);

            var sessao = celular.Sessoes.Abrir(pessoa, contexto.Request.Headers.UserAgent.ToString());
            contexto.Response.Cookies.Append(SessoesCelular.NomeDoCookie, sessao.Id, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Strict,
                Path = "/",
                // HTTP na rede local: Secure não dá (ver 24.3 item 7). Sem Expires: some ao fechar o navegador;
                // a validade real (15 min sem contato) é controlada no PC.
                IsEssential = true
            });
            return Results.Ok(new { nome = pessoa.Nome });
        });

        app.MapPost("/api/sair", (HttpContext contexto, OpcoesCelular celular) =>
        {
            celular.Sessoes.Encerrar(Sessao(contexto).Id);
            contexto.Response.Cookies.Delete(SessoesCelular.NomeDoCookie, new CookieOptions { Path = "/" });
            return Results.Ok(new { ok = true });
        });

        app.MapGet("/api/eu", (HttpContext contexto) =>
        {
            var p = Sessao(contexto).Pessoa;
            return Results.Ok(new
            {
                nome = p.Nome,
                // A tela usa isto só para esconder botões; quem decide é o servidor (Exigir).
                pode = new
                {
                    vendas = p.PodeAlguma(VerVendas),
                    clientes = p.Pode(Permissao.Clientes),
                    financeiro = p.Pode(Permissao.Financeiro),
                    relatorios = p.Pode(Permissao.Relatorios),
                    estoque = p.Pode(Permissao.Estoque),
                    caixa = p.Pode(Permissao.Caixa),
                    relatorio = p.PodeAlguma(RelatorioCelular.VerRelatorio),
                    desligar = p.Pode(Permissao.Configuracoes)
                }
            });
        });
    }
}
