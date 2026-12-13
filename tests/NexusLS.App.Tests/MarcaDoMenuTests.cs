using System.IO;
using NexusLS.App.Aparencia;
using NexusLS.Core.Services;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>Marca editável do menu (8.12): só aceita imagem de verdade e volta ao padrão sem nada escolhido.</summary>
public sealed class MarcaDoMenuTests
{
    [Fact]
    public void Arquivo_que_nao_e_imagem_ou_nao_existe_e_recusado()
    {
        var txt = Path.Combine(Path.GetTempPath(), "marca-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(txt, "oi");
        try
        {
            Assert.Throws<RegraDeNegocioException>(() => MarcaDoMenu.GuardarLogo(txt));
            Assert.Throws<RegraDeNegocioException>(() => MarcaDoMenu.GuardarLogo(txt + ".nao-existe"));
            var falsa = Path.ChangeExtension(txt, ".png"); // extensão de imagem, conteúdo que não é
            File.WriteAllText(falsa, "isto não é um PNG");
            try { Assert.Throws<RegraDeNegocioException>(() => Capturador.Rodar(() => MarcaDoMenu.GuardarLogo(falsa))); }
            finally { File.Delete(falsa); }
        }
        finally { File.Delete(txt); }
    }

    [Fact]
    public void Sem_nada_escolhido_vale_o_padrao_do_nexus()
    {
        Capturador.Rodar(() => MarcaDoMenu.Aplicar(new Preferencias()));
        Assert.Equal("Nexus LS", MarcaDoMenu.Nome);
        Assert.Equal("", MarcaDoMenu.Subtitulo);
        Assert.False(MarcaDoMenu.TemLogoPropria);
    }

    [Fact]
    public void Nome_e_subtitulo_escolhidos_valem_e_logo_que_sumiu_volta_ao_padrao()
    {
        Capturador.Rodar(() => MarcaDoMenu.Aplicar(new Preferencias { MarcaNome = "  Life Surf ", MarcaSubtitulo = "Loja Centro", MarcaLogo = "logo-que-nao-existe.png" }));
        Assert.Equal("Life Surf", MarcaDoMenu.Nome);
        Assert.Equal("Loja Centro", MarcaDoMenu.Subtitulo);
        Assert.False(MarcaDoMenu.TemLogoPropria);
        Capturador.Rodar(() => MarcaDoMenu.Aplicar(new Preferencias()));
    }

    // ---- ajuste automático da logo: não importa o tamanho, ela cabe inteira na caixa do menu ----

    private static System.Windows.Media.Imaging.BitmapSource Desenho(int w, int h, int margem, bool fundoBranco)
    {
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                var dentro = x >= margem && x < w - margem && y >= margem && y < h - margem;
                if (dentro) { px[i] = 40; px[i + 1] = 40; px[i + 2] = 200; px[i + 3] = 255; }          // desenho vermelho opaco
                else if (fundoBranco) { px[i] = px[i + 1] = px[i + 2] = px[i + 3] = 255; }             // margem branca
            }
        var b = System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, px, w * 4);
        b.Freeze();
        return b;
    }

    [Theory]
    [InlineData(4000, 3000, 0, false)]   // enorme
    [InlineData(5000, 400, 0, false)]    // muito larga
    [InlineData(300, 4000, 0, false)]    // muito alta
    [InlineData(1000, 1000, 300, false)] // margem transparente grande
    [InlineData(1000, 1000, 300, true)]  // margem branca (logo em fundo branco)
    public void Logo_de_qualquer_tamanho_vira_no_maximo_256_sem_cortar_o_desenho(int w, int h, int margem, bool branco)
    {
        Capturador.Rodar(() =>
        {
            var r = MarcaDoMenu.Ajustar(Desenho(w, h, margem, branco));
            Assert.True(Math.Max(r.PixelWidth, r.PixelHeight) <= MarcaDoMenu.LadoMaximo);
            // proporção do desenho (sem a margem) preservada, com pequena folga
            var esperado = (double)(w - 2 * margem) / (h - 2 * margem);
            var obtido = (double)r.PixelWidth / r.PixelHeight;
            Assert.InRange(obtido / esperado, 0.85, 1.15);
            if (margem > 0) Assert.True(Math.Max(r.PixelWidth, r.PixelHeight) >= 200, "a margem vazia foi tirada e o desenho ocupa a caixa");
        });
    }

    [Fact]
    public void Logo_grande_escolhida_e_guardada_leve_e_aplicada_no_menu()
    {
        Capturador.Rodar(() =>
        {
            var origem = Path.Combine(Path.GetTempPath(), "marca-" + Guid.NewGuid().ToString("N") + ".png");
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(Desenho(3000, 2000, 200, false)));
            using (var f = File.Create(origem)) enc.Save(f);
            string? nome = null;
            try
            {
                nome = MarcaDoMenu.GuardarLogo(origem);
                var guardado = Path.Combine(MarcaDoMenu.Pasta, nome);
                Assert.True(new FileInfo(guardado).Length < 200_000);
                MarcaDoMenu.Aplicar(new Preferencias { MarcaLogo = nome });
                Assert.True(MarcaDoMenu.TemLogoPropria);
                Assert.True(((System.Windows.Media.Imaging.BitmapSource)MarcaDoMenu.Logo).PixelWidth <= MarcaDoMenu.LadoMaximo);
            }
            finally
            {
                File.Delete(origem);
                if (nome is not null) File.Delete(Path.Combine(MarcaDoMenu.Pasta, nome));
                MarcaDoMenu.Aplicar(new Preferencias());
            }
        });
    }
}
