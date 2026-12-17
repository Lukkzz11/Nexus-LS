using System.Net;
using System.Net.Http.Headers;
using NexusLS.Core.Documentos;
using NexusLS.Tests.Infra;

namespace NexusLS.Movel.Tests;

/// <summary>Documento escaneado no celular chega ao PC pelo Nexus Móvel e fica guardado como PDF com o texto lido.</summary>
public sealed class DocumentosMovelTests : IDisposable
{
    private const string Pin = "123456";
    private readonly string _pasta = Directory.CreateTempSubdirectory("nexus-docs-movel").FullName;

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_pasta, recursive: true); } catch (IOException) { }
    }

    private Task<ServidorEmExecucao> Iniciar(BancoDeTeste banco) =>
        ServidorMovel.IniciarAsync(banco.Fabrica, Pin, porta: 0, url: "http://127.0.0.1:0", pastaDosDados: _pasta);

    private static HttpClient Cliente(ServidorEmExecucao servidor, string? pin = Pin)
    {
        var c = new HttpClient { BaseAddress = new Uri(servidor.Endereco), Timeout = TimeSpan.FromSeconds(15) };
        if (pin is not null) c.DefaultRequestHeaders.Add("X-Pin", pin);
        return c;
    }

    private static readonly byte[] PdfDeTeste = "%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF"u8.ToArray();
    private static readonly byte[] JpegDeTeste = [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0x4A, 0x46, 0x49, 0x46, 0xFF, 0xD9];

    private static MultipartFormDataContent Envio(byte[]? pdf, params byte[][] paginas)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent("Nota do fornecedor"), "titulo" },
            { new StringContent("Nota fiscal"), "tipo" },
            { new StringContent("NF 1234 - Tecidos Silva - R$ 980,00"), "texto" },
            { new StringContent("Celular da loja"), "aparelho" }
        };
        if (pdf is not null)
        {
            var parte = new ByteArrayContent(pdf);
            parte.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(parte, "pdf", "documento.pdf");
        }

        foreach (var p in paginas)
        {
            var parte = new ByteArrayContent(p);
            parte.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(parte, "pagina", "pagina.jpg");
        }

        return form;
    }

    private ArmazemDocumentosCelular Armazem() => new(Path.Combine(_pasta, "documentos-celular"));

    [Fact]
    public async Task Sem_pin_nao_recebe_documento()
    {
        using var banco = new BancoDeTeste();
        await using var servidor = await Iniciar(banco);
        using var sem = Cliente(servidor, pin: null);

        Assert.Equal(HttpStatusCode.Unauthorized, (await sem.PostAsync("/api/documentos", Envio(PdfDeTeste, JpegDeTeste))).StatusCode);
        Assert.Empty(Armazem().Listar());
    }

    [Fact]
    public async Task Documento_enviado_fica_guardado_com_pdf_paginas_e_texto()
    {
        using var banco = new BancoDeTeste();
        await using var servidor = await Iniciar(banco);
        using var c = Cliente(servidor);

        var resposta = await c.PostAsync("/api/documentos", Envio(PdfDeTeste, JpegDeTeste, JpegDeTeste));

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var armazem = Armazem();
        var doc = Assert.Single(armazem.Listar());
        Assert.Equal("Nota do fornecedor", doc.Titulo);
        Assert.Equal("Nota fiscal", doc.Tipo);
        Assert.Equal(2, doc.Paginas);
        Assert.Contains("Tecidos Silva", doc.Texto);
        Assert.Equal(PdfDeTeste, File.ReadAllBytes(armazem.CaminhoPdf(doc.Id)!));
        Assert.NotNull(armazem.CaminhoPagina(doc.Id, 2));
        Assert.True(ArmazemDocumentosCelular.Combina(doc, "silva nota"));
        Assert.False(ArmazemDocumentosCelular.Combina(doc, "outro fornecedor"));
    }

    [Fact]
    public async Task Arquivo_que_nao_e_pdf_ou_sem_pdf_e_recusado()
    {
        using var banco = new BancoDeTeste();
        await using var servidor = await Iniciar(banco);
        using var c = Cliente(servidor);

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync("/api/documentos", Envio("isto nao e pdf"u8.ToArray()))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync("/api/documentos", Envio(null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync("/api/documentos", Envio(PdfDeTeste, "nao e imagem"u8.ToArray()))).StatusCode);
        Assert.Empty(Armazem().Listar());
    }

    [Fact]
    public void Excluir_e_ids_estranhos_nao_saem_da_pasta()
    {
        var armazem = Armazem();
        Assert.Null(armazem.Salvar("A", "Outro", "", "texto", "x", PdfDeTeste, [JpegDeTeste], out var doc));

        Assert.Null(armazem.CaminhoPdf("..\\..\\windows\\system32"));
        Assert.False(armazem.Excluir("../x"));
        Assert.True(armazem.Excluir(doc!.Id));
        Assert.Empty(armazem.Listar());
        Assert.Empty(Directory.GetFiles(armazem.Pasta));
    }
}
