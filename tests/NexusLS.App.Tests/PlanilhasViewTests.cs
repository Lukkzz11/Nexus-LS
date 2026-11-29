using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>Monta a tela Planilhas; com NEXUSLS_PRINTS apontando para uma pasta, salva a imagem.</summary>
public sealed class PlanilhasViewTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();

    public void Dispose() => _banco.Dispose();

    [Fact]
    public async Task A_tela_monta_e_sem_permissao_nada_e_gerado()
    {
        var servico = new PlanilhasService(_banco.Fabrica, new ProdutoService(_banco.Fabrica), new EstoqueService(_banco.Fabrica));
        var semNada = new PlanilhasViewModel(servico, false, false, false, false)
        {
            EscolherArquivoParaSalvar = _ => throw new InvalidOperationException("não devia perguntar")
        };
        await semNada.GerarFluxoCommand.ExecuteAsync(null);
        Assert.True(semNada.MensagemEhErro);

        Capturador.Rodar(() =>
        {
            var tela = new PlanilhasView { DataContext = new PlanilhasViewModel(servico, true, true, true, true) };
            var moldura = new System.Windows.Controls.Border { Padding = new Thickness(20), Child = tela };
            moldura.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "CorFundo");
            moldura.Measure(new Size(820, 900));
            moldura.Arrange(new Rect(0, 0, 820, 900));
            moldura.UpdateLayout();
            var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
            if (string.IsNullOrWhiteSpace(saida)) return;
            Directory.CreateDirectory(saida);
            var imagem = new RenderTargetBitmap(820, 900, 96, 96, PixelFormats.Pbgra32);
            imagem.Render(moldura);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(imagem));
            using var arquivo = File.Create(Path.Combine(saida, "planilhas.png"));
            png.Save(arquivo);
        });
    }
}
