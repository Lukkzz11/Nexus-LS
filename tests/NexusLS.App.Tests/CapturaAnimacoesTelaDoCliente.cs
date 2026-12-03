using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>
/// Passa uma venda inteira com a tela do cliente aberta (fora da área visível, sem foco) e confere as animações:
/// item entrando, total contando, ✓ do fim da venda e a volta do "Seja bem-vindo!". Com NEXUSLS_PRINTS apontando
/// para uma pasta, salva os quadros em PNG.
/// </summary>
public sealed class CapturaAnimacoesTelaDoCliente : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "nexusls-anim-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _banco.Dispose();
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, recursive: true);
    }

    private static async Task Ate(Func<bool> condicao, string oQue)
    {
        for (var i = 0; i < 500; i++)
        {
            var ok = false;
            Capturador.Rodar(() => ok = condicao());
            if (ok) return;
            await Task.Delay(10);
        }
        throw new TimeoutException("Não chegou em: " + oQue);
    }

    [Fact]
    public async Task Venda_com_a_tela_do_cliente_animada()
    {
        var produtos = new ProdutoService(_banco.Fabrica);
        await produtos.CadastrarAsync(new DadosProduto("Boné Aba Reta", null, 2990, 800, 1, "2000"), 10);
        var configuracao = new ConfiguracaoService(_banco.Fabrica);
        var vm = new PdvViewModel(produtos, new VendaService(_banco.Fabrica),
            new RascunhoService(new RascunhoStore(Path.Combine(_pasta, "r.json")), _banco.Fabrica),
            new ClienteService(_banco.Fabrica), new CupomService(_banco.Fabrica, configuracao, new ImpressoraDeMentira()),
            TimeSpan.Zero, configuracao);

        TelaDoClienteWindow tela = null!;
        Capturador.Rodar(() =>
        {
            tela = new TelaDoClienteWindow(vm, "Minha Loja")
            {
                Width = 900, Height = 620, Left = -20000, Top = -20000, WindowStartupLocation = WindowStartupLocation.Manual,
                ShowInTaskbar = false, TempoDeTeste = 0,
            };
            tela.Show();
        });
        await Task.Delay(200);

        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        void Quadro(double t, string nome)
        {
            Capturador.Rodar(() =>
            {
                tela.TempoDeTeste = t;
                tela.Redesenhar();
                if (string.IsNullOrWhiteSpace(saida)) return;
                Directory.CreateDirectory(saida);
                var conteudo = (FrameworkElement)tela.Content;
                conteudo.UpdateLayout();
                var imagem = new RenderTargetBitmap((int)conteudo.ActualWidth + 64, (int)conteudo.ActualHeight + 64, 96, 96, PixelFormats.Pbgra32);
                var fundo = new DrawingVisual();
                using (var dc = fundo.RenderOpen())
                {
                    dc.DrawRectangle(tela.Background, null, new Rect(0, 0, imagem.Width, imagem.Height));
                    dc.PushTransform(new TranslateTransform(32, 32));
                    dc.DrawRectangle(new VisualBrush(conteudo), null, new Rect(0, 0, conteudo.ActualWidth, conteudo.ActualHeight));
                }
                imagem.Render(fundo);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(imagem));
                using var arquivo = File.Create(Path.Combine(saida, nome + ".png"));
                png.Save(arquivo);
            });
        }

        Quadro(0, "00-bem-vindo");

        // Item entra: desliza com brilho e o total conta até R$ 29,90.
        Capturador.Rodar(() => { vm.Busca = "2000"; vm.ProcessarTecla(ComandoTecla.Enter); });
        await Ate(() => vm.Etapa != EtapaPdv.Busca, "escolher o produto");
        if (vm.Etapa == EtapaPdv.Tamanho) Capturador.Rodar(() => vm.ProcessarTecla(ComandoTecla.Enter));
        await Ate(() => vm.Etapa == EtapaPdv.Quantidade, "quantidade");
        Capturador.Rodar(() => vm.ProcessarTecla(ComandoTecla.Enter));
        await Ate(() => vm.Itens.Count == 1, "item no carrinho");
        await Task.Delay(150); // a linha carrega
        foreach (var t in new[] { 0.0, 0.1, 0.2, 0.35, 1.0 }) Quadro(t, $"01-item-{(int)(t * 1000):D4}");

        // Pagamento em dinheiro, com troco.
        Capturador.Rodar(() => { tela.TempoDeTeste = 2; vm.ProcessarTecla(ComandoTecla.F10); });
        await Ate(() => vm.Etapa == EtapaPdv.Desconto, "desconto");
        Capturador.Rodar(() => vm.ProcessarTecla(ComandoTecla.Enter));
        await Ate(() => vm.Etapa == EtapaPdv.Pagamento, "pagamento");
        Quadro(2, "02-pagamento");
        Capturador.Rodar(() => { tela.TempoDeTeste = 3; vm.ValorRecebidoTexto = "50"; vm.ProcessarTecla(ComandoTecla.Enter); });
        await Ate(() => vm.Etapa == EtapaPdv.Sucesso, "sucesso");
        foreach (var t in new[] { 0.0, 0.15, 0.3, 0.45, 0.6, 0.8, 1.4 }) Quadro(3 + t, $"03-sucesso-{(int)(t * 1000):D4}");

        Assert.Equal("R$ 29,90", vm.SucessoTotalCliente);
        Assert.Equal("R$ 20,10", vm.SucessoTrocoCliente);

        // Próxima venda: o "Seja bem-vindo!" volta.
        Capturador.Rodar(() => { tela.TempoDeTeste = 6; vm.ProcessarTecla(ComandoTecla.Esc); });
        await Ate(() => vm.Etapa == EtapaPdv.Busca, "nova venda");
        foreach (var t in new[] { 0.0, 0.2, 0.6 }) Quadro(6 + t, $"04-bem-vindo-{(int)(t * 1000):D4}");

        Capturador.Rodar(() => tela.Close());
    }
}
