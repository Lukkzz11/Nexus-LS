using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using NexusLS.Core.Diagnostico;
using NexusLS.Core.Documentos;

namespace NexusLS.Movel;

/// <summary>
/// Recebe os documentos escaneados pelo celular (PDF + páginas + texto lido) e guarda na pasta
/// <c>documentos-celular</c>. Não mexe no banco do Nexus: quem mostra e organiza é a tela
/// "Documentos do celular" do Nexus no computador.
/// </summary>
public static class DocumentosMovel
{
    private const long LimiteDoEnvio = 120L * 1024 * 1024;

    public static void Mapear(WebApplication app)
    {
        app.MapPost("/api/documentos", async (HttpContext contexto, ArmazemDocumentosCelular armazem) =>
        {
            contexto.Features.Get<IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize = LimiteDoEnvio;

            if (!contexto.Request.HasFormContentType)
            {
                return Results.BadRequest(new { erro = "O envio do documento veio num formato que o Nexus não entende." });
            }

            IFormCollection form;
            try
            {
                form = await contexto.Request.ReadFormAsync(contexto.RequestAborted);
            }
            catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException or IOException)
            {
                return Results.BadRequest(new { erro = "O documento chegou incompleto. Tente enviar de novo." });
            }

            var arquivoPdf = form.Files.GetFile("pdf");
            if (arquivoPdf is null || arquivoPdf.Length == 0)
            {
                return Results.BadRequest(new { erro = "Não veio o PDF do documento." });
            }

            if (arquivoPdf.Length > ArmazemDocumentosCelular.MaxPdfBytes)
            {
                return Results.BadRequest(new { erro = "O documento é grande demais (limite de 40 MB)." });
            }

            var pdf = await Ler(arquivoPdf, contexto.RequestAborted);
            var paginas = new List<byte[]>();
            foreach (var pagina in form.Files.Where(f => f.Name == "pagina").Take(ArmazemDocumentosCelular.MaxPaginas + 1))
            {
                paginas.Add(await Ler(pagina, contexto.RequestAborted));
            }

            var erro = armazem.Salvar(
                form["titulo"], form["tipo"], form["observacao"], form["texto"], form["aparelho"],
                pdf, paginas, out var salvo);

            if (erro is not null)
            {
                return Results.BadRequest(new { erro });
            }

            RegistroDeLog.Info($"Nexus Movel: documento recebido do celular ({salvo!.Paginas} pagina(s), {salvo.TamanhoBytes / 1024} KB).");
            return Results.Ok(new { ok = true, id = salvo.Id, titulo = salvo.Titulo });
        });
    }

    private static async Task<byte[]> Ler(IFormFile arquivo, CancellationToken ct)
    {
        await using var fluxo = arquivo.OpenReadStream();
        using var memoria = new MemoryStream();
        await fluxo.CopyToAsync(memoria, ct);
        return memoria.ToArray();
    }
}
