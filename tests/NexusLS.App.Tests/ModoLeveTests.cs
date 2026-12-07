using System.IO;
using System.Windows;
using NexusLS.App.Aparencia;
using NexusLS.App.ViewModels;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>Modo leve (C7): regras do automático, preferência guardada e o Leve.xaml zerando animações e efeitos.</summary>
public sealed class ModoLeveTests : IDisposable
{
    private readonly string _arquivo = Path.Combine(Path.GetTempPath(), "pref-leve-" + Guid.NewGuid().ToString("N") + ".json");

    public void Dispose()
    {
        Capturador.Rodar(() => GerenciadorDeDesempenho.Aplicar(ModoDesempenho.Completo));
        if (File.Exists(_arquivo)) File.Delete(_arquivo);
    }

    [Theory]
    [InlineData(4, 8.0, true, false)]   // máquina boa: completo
    [InlineData(2, 16.0, true, true)]   // até 2 núcleos: leve
    [InlineData(8, 4.0, true, true)]    // menos de 6 GB: leve
    [InlineData(8, 16.0, false, true)]  // sem aceleração de vídeo: leve
    [InlineData(3, 6.0, true, false)]   // limite: 3 núcleos e 6 GB ainda é completo
    public void Automatico_decide_pelo_computador(int nucleos, double gb, bool video, bool leve) =>
        Assert.Equal(leve, RegrasDeDesempenho.UsarLeve(ModoDesempenho.Automatico, new InfoComputador(nucleos, gb, video)));

    [Fact]
    public void Leve_e_Completo_ignoram_o_computador()
    {
        var fraco = new InfoComputador(1, 2, false);
        var forte = new InfoComputador(16, 32, true);
        Assert.True(RegrasDeDesempenho.UsarLeve(ModoDesempenho.Leve, forte));
        Assert.False(RegrasDeDesempenho.UsarLeve(ModoDesempenho.Completo, fraco));
    }

    [Fact]
    public void Descricao_mostra_o_que_achou()
    {
        Assert.Equal("Computador: 4 núcleos, 8 GB, vídeo com aceleração → completo",
            RegrasDeDesempenho.Descrever(new InfoComputador(4, 8, true)));
        Assert.EndsWith("→ leve", RegrasDeDesempenho.Descrever(new InfoComputador(2, 8, true)));
    }

    [Theory]
    [InlineData(null, ModoDesempenho.Automatico)]
    [InlineData("", ModoDesempenho.Automatico)]
    [InlineData("coisa", ModoDesempenho.Automatico)]
    [InlineData("leve", ModoDesempenho.Leve)]
    [InlineData("Completo", ModoDesempenho.Completo)]
    public void Ler_aceita_so_valores_conhecidos(string? texto, ModoDesempenho esperado) =>
        Assert.Equal(esperado, RegrasDeDesempenho.Ler(texto));

    [Fact]
    public void Preferencia_fica_guardada_e_valor_estranho_volta_ao_automatico()
    {
        var store = new PreferenciasStore(_arquivo);
        Assert.Equal("Automatico", store.Carregar().Desempenho);
        var p = store.Carregar();
        p.Desempenho = "Leve";
        store.Salvar(p);
        Assert.Equal("Leve", new PreferenciasStore(_arquivo).Carregar().Desempenho);

        File.WriteAllText(_arquivo, "{\"Desempenho\":\"xyz\"}");
        Assert.Equal("Automatico", store.Carregar().Desempenho);
    }

    [Fact]
    public void Leve_zera_duracoes_e_efeitos_e_Completo_devolve()
    {
        Capturador.Rodar(() =>
        {
            var app = Application.Current;
            Assert.NotNull(app);
            if (!app.Resources.Contains("DuracaoRapida"))
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Resources/Animacoes.xaml") });

            GerenciadorDeDesempenho.Aplicar(ModoDesempenho.Completo);
            Assert.False(GerenciadorDeDesempenho.Leve);
            Assert.Equal(TimeSpan.FromMilliseconds(150), ((Duration)app.Resources["DuracaoRapida"]).TimeSpan);
            var caixa = new System.Windows.Controls.Border();
            NexusLS.App.Aparencia.Efeitos.SetTipo(caixa, "Foco");
            // Na árvore de uma janela de verdade (fora da tela), como nas telas do programa: só assim a troca de recurso chega.
            var janela = new Window { Content = caixa, ShowActivated = false, ShowInTaskbar = false, Left = -10000, Top = -10000, Width = 60, Height = 60 };
            janela.Show();
            Assert.IsType<System.Windows.Media.Effects.DropShadowEffect>(caixa.Effect);

            GerenciadorDeDesempenho.Aplicar(ModoDesempenho.Leve);
            Assert.True(GerenciadorDeDesempenho.Leve);
            Assert.False(GerenciadorDeDesempenho.AnimacoesAtivas);
            Assert.Equal(TimeSpan.Zero, ((Duration)app.Resources["DuracaoRapida"]).TimeSpan);
            Assert.Null(caixa.Effect); // a tela que usa DynamicResource perde a sombra na hora

            GerenciadorDeDesempenho.Aplicar(ModoDesempenho.Completo);
            Assert.Equal(TimeSpan.FromMilliseconds(150), ((Duration)app.Resources["DuracaoRapida"]).TimeSpan);
            Assert.IsType<System.Windows.Media.Effects.DropShadowEffect>(caixa.Effect);
            janela.Close();
        });
    }
}
