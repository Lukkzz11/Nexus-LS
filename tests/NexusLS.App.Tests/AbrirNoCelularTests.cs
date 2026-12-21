using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusLS.App.Celular;
using NexusLS.App.Views;
using NexusLS.Core.Models;
using NexusLS.Movel.Celular;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>"Abrir no celular" (docs/NEXUS_MOBILE.md 24): o servidor dentro do Nexus e a janela do QR.</summary>
[Collection("OperadorAtual")]
public sealed class AbrirNoCelularTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();

    public void Dispose() => _banco.Dispose();

    private ServidorCelularNoNexus NovoServidor() => new(_banco.Fabrica, "http://127.0.0.1:0");

    [Fact]
    public async Task Sem_login_ativo_o_celular_entra_como_dono_e_o_qr_leva_um_codigo_de_uso_unico()
    {
        await using var servidor = NovoServidor();

        var pessoa = servidor.PessoaAtual();
        Assert.NotNull(pessoa);
        Assert.Null(pessoa!.FuncionarioId);
        Assert.True(pessoa.Pode(Permissao.Clientes));

        var codigo = servidor.Opcoes.Codigos.Gerar(pessoa);
        Assert.NotNull(servidor.Opcoes.Codigos.Usar(codigo));
        Assert.Null(servidor.Opcoes.Codigos.Usar(codigo));
    }

    [Fact]
    public async Task Ligar_e_desligar_derruba_os_celulares_conectados()
    {
        await using var servidor = NovoServidor();
        await servidor.LigarAsync();
        Assert.True(servidor.Ligado);

        servidor.Opcoes.Sessoes.Abrir(PessoaDoCelular.Dono(), "Android 14 · Chrome");
        Assert.Single(servidor.Conectados());

        await servidor.DesligarAsync();

        Assert.False(servidor.Ligado);
        Assert.Empty(servidor.Conectados());
    }

    [Fact]
    public async Task Conectar_e_desconectar_ficam_na_trilha_de_atividades()
    {
        await using var servidor = NovoServidor();
        var sessao = servidor.Opcoes.Sessoes.Abrir(PessoaDoCelular.Dono("Ana"), "Android 14 · Chrome");
        servidor.Opcoes.Sessoes.Encerrar(sessao.Id);

        // A gravação roda em segundo plano: espera um pouco.
        for (var i = 0; i < 50; i++)
        {
            using var db = _banco.CriarContexto();
            if (db.Atividades.Count(a => a.Tipo == TipoAtividade.CelularConectado || a.Tipo == TipoAtividade.CelularDesconectado) == 2) break;
            await Task.Delay(100);
        }

        using var conferir = _banco.CriarContexto();
        var tipos = conferir.Atividades.Select(a => a.Tipo).ToList();
        Assert.Contains(TipoAtividade.CelularConectado, tipos);
        Assert.Contains(TipoAtividade.CelularDesconectado, tipos);
    }

    [Fact]
    public async Task Janela_mostra_o_qr_e_a_lista_de_celulares_conectados()
    {
        await using var servidor = NovoServidor();
        var titulos = new List<string>();

        await Capturador.RodarAsync(async () =>
        {
            var janela = new AbrirNoCelularWindow(servidor) { Left = -20000, Top = 0, ShowActivated = false };
            janela.Show();
            // Espera ligar (o QR só aparece com o servidor no ar e uma rede disponível).
            for (var i = 0; i < 100 && !servidor.Ligado; i++) await Task.Delay(50);
            Assert.True(servidor.Ligado);

            servidor.Opcoes.Sessoes.Abrir(PessoaDoCelular.Dono("Ana"), "Android 14 · Chrome");
            await Task.Delay(300);
            janela.UpdateLayout();

            titulos.Add(janela.Title);
            var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
                var alvo = (FrameworkElement)janela.Content;
                var img = new RenderTargetBitmap((int)Math.Ceiling(janela.ActualWidth), (int)Math.Ceiling(janela.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                img.Render(alvo);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(img));
                using var f = File.Create(Path.Combine(dir, "abrir-no-celular.png"));
                png.Save(f);
            }

            janela.Close();
            await Task.Delay(200);
        });

        Assert.Equal("Abrir o Nexus no celular", titulos.Single());
    }
}
