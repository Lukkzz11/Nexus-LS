using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Services;
using NexusLS.Core.Vitrine;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>Tela de descanso do PDV (8.2, nº 4): entra depois de X minutos sem venda e sai no primeiro item bipado.</summary>
public sealed class TelaDeDescansoTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "nexusls-descanso-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _banco.Dispose();
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, recursive: true);
    }

    private static readonly PromocaoDaVitrine[] Promocoes =
    {
        new("Oferta", "Camisa Polo Piquet", "R$ 89,90", "R$ 69,90", null),
        new("Oferta", "Calça Jeans Slim", "R$ 159,90", "R$ 129,90", null),
        new("Destaque", "Boné Aba Reta", null, "R$ 29,90", null),
    };

    private async Task<PdvViewModel> NovoPdv()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        await produtos.CadastrarAsync(new DadosProduto("Boné Aba Reta", null, 2990, 800, 1, "2000"), 10);
        var configuracao = new ConfiguracaoService(_banco.Fabrica);
        return new PdvViewModel(produtos, new VendaService(_banco.Fabrica),
            new RascunhoService(new RascunhoStore(Path.Combine(_pasta, "r.json")), _banco.Fabrica),
            new ClienteService(_banco.Fabrica), new CupomService(_banco.Fabrica, configuracao, new ImpressoraDeMentira()),
            TimeSpan.Zero, configuracao);
    }

    private static async Task Bipar(PdvViewModel vm)
    {
        Capturador.Rodar(() => { vm.Busca = "2000"; vm.ProcessarTecla(ComandoTecla.Enter); });
        for (var i = 0; i < 400 && vm.Etapa == EtapaPdv.Busca; i++) await Task.Delay(10);
        if (vm.Etapa == EtapaPdv.Tamanho) Capturador.Rodar(() => vm.ProcessarTecla(ComandoTecla.Enter));
        for (var i = 0; i < 400 && vm.Etapa != EtapaPdv.Quantidade; i++) await Task.Delay(10);
        Capturador.Rodar(() => vm.ProcessarTecla(ComandoTecla.Enter));
        for (var i = 0; i < 400 && vm.Itens.Count == 0; i++) await Task.Delay(10);
    }

    [Fact]
    public async Task Entra_depois_dos_minutos_sem_venda_e_sai_no_primeiro_item()
    {
        var vm = await NovoPdv();
        var config = new ConfiguracaoTelaDeDescanso(true, 3, "Aceitamos Pix\nPeça sua nota");
        var agora = new DateTime(2026, 12, 7, 15, 0, 0);
        var tela = Capturador.Rodar(() => new TelaDoClienteWindow(vm, "Loja Bom Preço", () => config,
            () => Task.FromResult(new TelaDoClienteWindow.DadosDoDescanso(null, Promocoes))) { Relogio = () => agora });
        try
        {
            agora = agora.AddMinutes(2);
            await Capturador.RodarAsync(tela.VerificarDescansoAsync);
            Assert.False(Capturador.Rodar(() => tela.Descansando)); // ainda não deu 3 minutos

            agora = agora.AddMinutes(2);
            await Capturador.RodarAsync(tela.VerificarDescansoAsync);
            Assert.True(Capturador.Rodar(() => tela.Descansando));
            Assert.Equal(3, Capturador.Rodar(() => tela.Vitrine.Quantidade));
            Assert.Contains("Aceitamos Pix", Capturador.Rodar(() => tela.Vitrine.TextoDaFaixa));

            Capturador.Rodar(() => tela.Vitrine.Mostrar(1, animar: true)); // passa para a próxima promoção
            Assert.Equal(1, Capturador.Rodar(() => tela.Vitrine.Atual));

            await Bipar(vm);
            Assert.Single(vm.Itens);
            Assert.False(Capturador.Rodar(() => tela.Descansando)); // bipou: volta ao normal

            agora = agora.AddMinutes(10);
            await Capturador.RodarAsync(tela.VerificarDescansoAsync);
            Assert.False(Capturador.Rodar(() => tela.Descansando)); // com item no carrinho não descansa
        }
        finally { Capturador.Rodar(tela.Close); }
    }

    [Fact]
    public async Task Desligada_nao_entra()
    {
        var vm = await NovoPdv();
        var agora = DateTime.Now;
        var tela = Capturador.Rodar(() => new TelaDoClienteWindow(vm, "Loja", () => new ConfiguracaoTelaDeDescanso(Ligada: false),
            () => Task.FromResult(new TelaDoClienteWindow.DadosDoDescanso(null, Promocoes))) { Relogio = () => agora });
        try
        {
            agora = agora.AddHours(1);
            await Capturador.RodarAsync(tela.VerificarDescansoAsync);
            Assert.False(Capturador.Rodar(() => tela.Descansando));
        }
        finally { Capturador.Rodar(tela.Close); }
    }

    [Fact]
    public async Task Captura_da_vitrine_e_da_configuracao()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);
        var vm = await NovoPdv();

        Capturador.Rodar(() =>
        {
            NexusLS.App.Aparencia.GerenciadorDeDesempenho.Pausadas = true;
            try
            {
                foreach (var (nome, lista) in new[] { ("descanso-vitrine.png", Promocoes), ("descanso-sem-promocao.png", Array.Empty<PromocaoDaVitrine>()) })
                {
                    var v = new VitrineDeDescanso { Agora = () => new DateTime(2026, 12, 7, 15, 42, 0) };
                    v.Preencher("Loja Bom Preço", null, lista, new ConfiguracaoTelaDeDescanso().TextoDaFaixa());
                    v.Comecar();
                    Salvar(v, 1280, 720, Path.Combine(saida, nome));
                    v.Parar();
                }
            }
            finally { NexusLS.App.Aparencia.GerenciadorDeDesempenho.Pausadas = false; }
        });

        var config = new ConfiguracaoService(_banco.Fabrica);
        Capturador.Rodar(() =>
        {
            var cfg = new ConfiguracoesViewModel(config, new CupomService(_banco.Fabrica, config, new ImpressoraDeMentira()));
            cfg.UsarTelaDeDescanso(new ConfiguracaoTelaDeDescansoStore(Path.Combine(_pasta, "d.json")));
            cfg.UsarPreferencias(new PreferenciasStore(Path.Combine(_pasta, "p.json")), _ => { });
            Capturador.SalvarConfiguracoesPagina(cfg, "vendas", Path.Combine(saida, "descanso-configuracao.png"), 1400, 1300);
        });
    }

    private static void Salvar(FrameworkElement e, int largura, int altura, string caminho)
    {
        e.Measure(new Size(largura, altura));
        e.Arrange(new Rect(0, 0, largura, altura));
        e.UpdateLayout();
        var imagem = new RenderTargetBitmap(largura, altura, 96, 96, PixelFormats.Pbgra32);
        imagem.Render(e);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(imagem));
        using var arquivo = File.Create(caminho);
        png.Save(arquivo);
    }
}
