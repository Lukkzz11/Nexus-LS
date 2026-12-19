using System.Net.Sockets;
using System.Text;
using NexusLS.Core.Escaneamento;
using NexusLS.Core.Models;
using NexusLS.Core.Pdf;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>Escanear com o celular (servidor na rede local, PDF de fotos) e a pasta Comprovantes.</summary>
public class EscanearComCelularTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    public void Dispose() => _banco.Dispose();

    /// <summary>Cabeçalho mínimo de um JPEG colorido de 40x60 (basta para o PDF achar o tamanho).</summary>
    private static byte[] Jpeg() => new byte[] { 0xFF, 0xD8, 0xFF, 0xC0, 0, 17, 8, 0, 60, 0, 40, 3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1, 0xFF, 0xD9 };

    [Fact]
    public void Pagina_so_abre_com_o_codigo_certo_e_fotos_viram_resposta_ok()
    {
        using var s = new ServidorEscaneamento("Contrato", token: "abc12345");
        Assert.Equal(404, s.Processar("GET", "/escanear/errado", Array.Empty<byte>()).Status);
        var pag = s.Processar("GET", "/escanear/abc12345", Array.Empty<byte>());
        Assert.Equal(200, pag.Status);
        Assert.Contains("Contrato", Encoding.UTF8.GetString(pag.Corpo));
        var foto = s.Processar("POST", "/escanear/abc12345/foto", Jpeg());
        Assert.Equal(200, foto.Status);
        Assert.Equal(1, s.Quantidade);
        Assert.Equal(400, s.Processar("POST", "/escanear/abc12345/foto", new byte[] { 1, 2, 3, 4, 5 }).Status);   // não é JPEG
    }

    [Fact]
    public void Enviar_sem_foto_nao_deixa_e_com_foto_entrega_e_trava()
    {
        using var s = new ServidorEscaneamento("x", token: "t0ken123");
        Assert.Equal(400, s.Processar("POST", "/escanear/t0ken123/fim", Array.Empty<byte>()).Status);
        IReadOnlyList<byte[]>? recebidas = null; s.Concluido += f => recebidas = f;
        s.Processar("POST", "/escanear/t0ken123/foto", Jpeg());
        s.Processar("POST", "/escanear/t0ken123/foto", Jpeg());
        s.Processar("POST", "/escanear/t0ken123/remover", Array.Empty<byte>());
        Assert.Equal(200, s.Processar("POST", "/escanear/t0ken123/fim", Array.Empty<byte>()).Status);
        Assert.Single(recebidas!);
        Assert.Equal(410, s.Processar("POST", "/escanear/t0ken123/foto", Jpeg()).Status);   // depois de enviar, o link fecha
    }

    [Fact]
    public void Link_vence_em_dez_minutos()
    {
        var agora = new DateTime(2026, 12, 18, 10, 0, 0);
        using var s = new ServidorEscaneamento("x", () => agora, "t0ken123");
        Assert.Equal(200, s.Processar("GET", "/escanear/t0ken123", Array.Empty<byte>()).Status);
        agora = agora.AddMinutes(11);
        Assert.Equal(410, s.Processar("GET", "/escanear/t0ken123", Array.Empty<byte>()).Status);
    }

    [Fact]
    public async Task Pela_rede_de_verdade_o_celular_envia_uma_foto()
    {
        using var s = new ServidorEscaneamento("x", token: "t0ken123");
        var erro = s.Iniciar();
        if (erro is not null) return; // máquina sem rede: nada a testar
        var corpo = Jpeg();
        using var c = new TcpClient();
        await c.ConnectAsync("127.0.0.1", s.Porta);
        var net = c.GetStream();
        var pedido = Encoding.ASCII.GetBytes($"POST /escanear/t0ken123/foto HTTP/1.1\r\nHost: x\r\nContent-Length: {corpo.Length}\r\n\r\n");
        await net.WriteAsync(pedido); await net.WriteAsync(corpo);
        var resp = new byte[512]; var n = await net.ReadAsync(resp);
        Assert.Contains("200 OK", Encoding.ASCII.GetString(resp, 0, n));
        Assert.Equal(1, s.Quantidade);
    }

    [Fact]
    public void Pdf_de_fotos_tem_uma_pagina_por_foto_e_recusa_lixo()
    {
        var pdf = PdfDocumento.DeFotos(new[] { Jpeg(), Jpeg(), new byte[] { 1, 2, 3 } }, "Teste");
        var texto = Encoding.Latin1.GetString(pdf);
        Assert.StartsWith("%PDF", texto);
        Assert.Contains("/Count 2", texto);
        Assert.Throws<InvalidOperationException>(() => PdfDocumento.DeFotos(new[] { new byte[] { 1, 2, 3 } }, "Teste"));
    }

    [Fact]
    public async Task Comprovantes_guardam_buscam_por_pasta_e_removem()
    {
        var svc = new ComprovanteService(_banco.Fabrica, () => new DateTime(2026, 12, 18));
        await svc.CriarPastaAsync("Aluguel");
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => svc.CriarPastaAsync("aluguel"));
        Assert.Contains("Aluguel", await svc.ListarPastasAsync());
        var a = await svc.AdicionarAsync("Conta de luz", "Boletos", null, 18990, "luz.pdf", new byte[] { 1, 2, 3 }, "Conta a pagar", "Luz dezembro");
        await svc.AdicionarAsync("NF fornecedor", "Notas fiscais", null, null, "nf.pdf", new byte[] { 9 });
        Assert.Equal(2, (await svc.ListarAsync()).Count);
        Assert.Single(await svc.ListarAsync("Boletos"));
        Assert.Single(await svc.ListarAsync(null, "luz"));
        Assert.Equal(1, (await svc.ContarPorPastaAsync())["Boletos"]);
        Assert.Equal(new byte[] { 1, 2, 3 }, (await svc.LerAsync(a.Id))!.Conteudo);
        await svc.AtualizarAsync(a.Id, "Luz", "Pagamentos", new DateTime(2026, 12, 1), 20000, null, null, "paga");
        Assert.Equal("Pagamentos", (await svc.LerAsync(a.Id))!.Categoria);
        await svc.RemoverAsync(a.Id);
        Assert.Single(await svc.ListarAsync());
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => svc.AdicionarAsync("x", "Outros", null, null, "a.pdf", Array.Empty<byte>()));
    }
}
