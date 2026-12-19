using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusLS.App.Escaneamento;

namespace NexusLS.App.Tests;

/// <summary>Escanear com o celular: a foto vira só o papel, reto e claro; e abrir o PDF de novo não dá mais erro de arquivo em uso.</summary>
public class RecorteDeDocumentoTests
{
    /// <summary>Foto falsa: mesa cinza com ruído e uma folha branca inclinada, com linhas de "texto".</summary>
    private static (byte[] Jpeg, int W, int H) FotoComFolha(int w, int h, double graus, double fw, double fh, byte mesa = 120)
    {
        var px = new byte[w * h * 4];
        var rnd = new Random(7);
        double cx = w / 2.0, cy = h / 2.0, a = graus * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                double dx = x - cx, dy = y - cy;
                double u = dx * c + dy * s, v = -dx * s + dy * c;   // coordenadas dentro da folha
                var dentro = Math.Abs(u) < fw / 2 && Math.Abs(v) < fh / 2;
                int valor;
                if (dentro)
                {
                    valor = 238 + rnd.Next(-6, 6);
                    if (((int)((v + fh / 2) / 9)) % 3 == 0 && Math.Abs(u) < fw / 2 - 14 && Math.Abs(v) < fh / 2 - 14) valor = 40;   // linha de texto
                }
                else valor = mesa + rnd.Next(-12, 12);
                var i = (y * w + x) * 4;
                px[i] = px[i + 1] = px[i + 2] = (byte)Math.Clamp(valor, 0, 255); px[i + 3] = 255;
            }
        var enc = new JpegBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4)));
        using var ms = new MemoryStream(); enc.Save(ms);
        return (ms.ToArray(), w, h);
    }

    private static (int W, int H) Tamanho(byte[] jpeg)
    {
        using var ms = new MemoryStream(jpeg);
        var f = BitmapDecoder.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        return (f.PixelWidth, f.PixelHeight);
    }

    private static double Media(byte[] jpeg, double x0, double y0, double x1, double y1)
    {
        using var ms = new MemoryStream(jpeg);
        var f = new FormatConvertedBitmap(BitmapDecoder.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Gray8, null, 0);
        int w = f.PixelWidth, h = f.PixelHeight; var px = new byte[w * h]; f.CopyPixels(px, w, 0);
        double soma = 0; int n = 0;
        for (var y = (int)(y0 * h); y < (int)(y1 * h); y++) for (var x = (int)(x0 * w); x < (int)(x1 * w); x++) { soma += px[y * w + x]; n++; }
        return soma / n;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(12)]
    [InlineData(-25)]
    [InlineData(80)]
    public void Folha_inclinada_vira_retangulo_so_do_papel(double graus)
    {
        var (jpeg, _, _) = FotoComFolha(900, 1200, graus, 400, 700);
        var saida = RecorteDeDocumento.Recortar(jpeg);

        var (w, h) = Tamanho(saida);
        // a folha é 400x700: sai do tamanho dela (qualquer lado pode ficar para cima), sem a mesa em volta
        var curto = Math.Min(w, h); var longo = Math.Max(w, h);
        Assert.InRange(curto, 370, 430);
        Assert.InRange(longo, 670, 730);
        // a borda do resultado é papel claro, não mesa cinza
        Assert.True(Media(saida, 0.02, 0.002, 0.98, 0.012) > 150, "a faixa de cima ainda tem mesa");
        Assert.True(Media(saida, 0.02, 0.988, 0.98, 0.998) > 150, "a faixa de baixo ainda tem mesa");
        Assert.True(Media(saida, 0.002, 0.02, 0.012, 0.98) > 150, "a faixa da esquerda ainda tem mesa");
        Assert.True(Media(saida, 0.988, 0.02, 0.998, 0.98) > 150, "a faixa da direita ainda tem mesa");
    }

    [Fact]
    public void Mesa_clara_parecida_com_o_papel_tambem_recorta()
    {
        var (jpeg, _, _) = FotoComFolha(900, 1200, 8, 300, 800, mesa: 175);   // como a foto do cupom: mesa cinza-claro
        var (w, h) = Tamanho(RecorteDeDocumento.Recortar(jpeg));
        Assert.InRange(Math.Min(w, h), 270, 330);
        Assert.InRange(Math.Max(w, h), 760, 840);
    }

    [Fact]
    public void Foto_sem_papel_ou_so_com_papel_volta_igual()
    {
        var lisa = FotoComFolha(600, 800, 0, 1, 1).Jpeg;                       // só mesa
        Assert.Same(lisa, RecorteDeDocumento.Recortar(lisa));
        var cheia = FotoComFolha(600, 800, 0, 2000, 2000).Jpeg;                // a folha ocupa tudo
        Assert.Same(cheia, RecorteDeDocumento.Recortar(cheia));
        var estragada = new byte[] { 1, 2, 3, 4, 5 };
        Assert.Same(estragada, RecorteDeDocumento.Recortar(estragada));
    }

    [Fact]
    public void Papel_sai_claro_e_texto_continua_escuro()
    {
        var (jpeg, _, _) = FotoComFolha(900, 1200, 5, 400, 700);
        var saida = RecorteDeDocumento.Recortar(jpeg);
        Assert.True(Media(saida, 0.02, 0.002, 0.98, 0.012) >= 235);
    }

    [Fact]
    public async Task Abrir_de_novo_com_o_arquivo_aberto_nao_da_erro()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "NexusLS-teste-" + Guid.NewGuid().ToString("N"));
        try
        {
            var pdf1 = new byte[] { 1, 2, 3, 4 };
            var caminho = await ArquivoTemporario.GravarAsync(pasta, "1-escaneado.pdf", pdf1);
            using var aberto = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read);   // o leitor de PDF segurando o arquivo

            // mesmo conteúdo: abre o que já está lá
            Assert.Equal(caminho, await ArquivoTemporario.GravarAsync(pasta, "1-escaneado.pdf", pdf1));
            // conteúdo diferente (documento refeito): usa outro nome em vez de dar erro
            var outro = await ArquivoTemporario.GravarAsync(pasta, "1-escaneado.pdf", new byte[] { 9, 9, 9, 9, 9 });
            Assert.NotEqual(caminho, outro);
            Assert.Equal(new byte[] { 9, 9, 9, 9, 9 }, await File.ReadAllBytesAsync(outro));
        }
        finally { try { Directory.Delete(pasta, true); } catch (IOException) { } }
    }

    /// <summary>A foto de verdade do cupom (tira de papel sobre o notebook): tem que sobrar só o cupom, em pé.</summary>
    [Fact]
    public void Foto_real_do_cupom_sobre_o_notebook_fica_so_o_cupom()
    {
        var entrada = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "cupom-sobre-notebook.jpg"));
        var saida = RecorteDeDocumento.Recortar(entrada);
        var guardar = Environment.GetEnvironmentVariable("NEXUS_SAIDA_RECORTE");
        if (!string.IsNullOrEmpty(guardar)) File.WriteAllBytes(guardar, saida);

        Assert.NotSame(entrada, saida);
        var (w0, h0) = Tamanho(entrada); var (w, h) = Tamanho(saida);
        Assert.True(w < w0 * 0.6, $"largura {w} ainda tem o notebook (foto tinha {w0})");
        Assert.True(h > w * 2, $"o cupom é uma tira em pé, mas saiu {w}x{h}");
    }
}
