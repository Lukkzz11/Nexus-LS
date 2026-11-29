using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>Monta a tela do cliente e os primeiros passos; com NEXUSLS_PRINTS apontando para uma pasta, salva as imagens.</summary>
public sealed class CapturaTelaDoCliente : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "nexusls-print-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _banco.Dispose();
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, recursive: true);
    }

    private static void Desenhar(Window janela, double largura, double altura, string nome)
    {
        var conteudo = (FrameworkElement)janela.Content;
        janela.Content = null;
        var moldura = new System.Windows.Controls.Border { Background = janela.Background, Child = conteudo, DataContext = janela.DataContext };
        System.Windows.Documents.TextElement.SetForeground(moldura, janela.Foreground);
        System.Windows.Documents.TextElement.SetFontFamily(moldura, janela.FontFamily);
        moldura.Resources.MergedDictionaries.Add(janela.Resources);
        moldura.Measure(new Size(largura, altura));
        moldura.Arrange(new Rect(0, 0, largura, moldura.DesiredSize.Height > altura ? moldura.DesiredSize.Height : altura));
        moldura.UpdateLayout();
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);
        var imagem = new RenderTargetBitmap((int)largura, (int)moldura.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        imagem.Render(moldura);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(imagem));
        using var arquivo = File.Create(Path.Combine(saida, nome));
        png.Save(arquivo);
    }

    [Fact]
    public async Task As_duas_janelas_montam()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        await produtos.CadastrarAsync(new DadosProduto("Boné Aba Reta", null, 2990, 800, 1, "2000"), 10);
        var configuracao = new ConfiguracaoService(_banco.Fabrica);
        var vm = new PdvViewModel(produtos, new VendaService(_banco.Fabrica),
            new RascunhoService(new RascunhoStore(Path.Combine(_pasta, "r.json")), _banco.Fabrica),
            new ClienteService(_banco.Fabrica), new CupomService(_banco.Fabrica, configuracao, new ImpressoraDeMentira()),
            TimeSpan.Zero, configuracao);
        Capturador.Rodar(() => { vm.Busca = "2000"; vm.ProcessarTecla(ComandoTecla.Enter); });
        for (var i = 0; i < 400 && vm.Etapa == EtapaPdv.Busca; i++) await Task.Delay(10);
        if (vm.Etapa == EtapaPdv.Tamanho) Capturador.Rodar(() => vm.ProcessarTecla(ComandoTecla.Enter));
        for (var i = 0; i < 400 && vm.Etapa != EtapaPdv.Quantidade; i++) await Task.Delay(10);
        Capturador.Rodar(() => vm.ProcessarTecla(ComandoTecla.Enter));
        for (var i = 0; i < 400 && vm.Itens.Count == 0; i++) await Task.Delay(10);
        Assert.Single(vm.Itens);

        Capturador.Rodar(() =>
        {
            Desenhar(new TelaDoClienteWindow(vm, "Minha Loja"), 900, 620, "tela-do-cliente.png");
            Desenhar(new PrimeiroUsoWindow(configuracao), 520, 640, "primeiros-passos.png");
        });
    }
}
