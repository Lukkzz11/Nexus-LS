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

    [Theory]
    [InlineData(8, 16.0, true, false)]   // máquina boa: não é muito leve
    [InlineData(8, 8.0, false, false)]   // sem vídeo, mas 8 núcleos e 8 GB: só leve
    [InlineData(4, 4.0, true, true)]     // 4 GB: muito leve
    [InlineData(2, 8.0, false, true)]    // sem vídeo e 2 núcleos: muito leve
    [InlineData(2, 8.0, true, false)]    // 2 núcleos com vídeo e 8 GB: só leve
    public void Automatico_escolhe_muito_leve_em_pc_bem_fraco(int nucleos, double gb, bool video, bool muitoLeve)
    {
        var pc = new InfoComputador(nucleos, gb, video);
        Assert.Equal(muitoLeve, RegrasDeDesempenho.UsarMuitoLeve(ModoDesempenho.Automatico, pc));
        if (muitoLeve) Assert.EndsWith("→ muito leve", RegrasDeDesempenho.Descrever(pc));
    }

    [Fact]
    public void Muito_leve_manual_vale_em_qualquer_pc_e_tambem_e_leve()
    {
        var forte = new InfoComputador(16, 32, true);
        Assert.True(RegrasDeDesempenho.UsarMuitoLeve(ModoDesempenho.MuitoLeve, forte));
        Assert.True(RegrasDeDesempenho.UsarLeve(ModoDesempenho.MuitoLeve, forte));
        Assert.False(RegrasDeDesempenho.UsarMuitoLeve(ModoDesempenho.Leve, new InfoComputador(1, 2, false)));
        Assert.False(RegrasDeDesempenho.UsarMuitoLeve(ModoDesempenho.Completo, new InfoComputador(1, 2, false)));
        Assert.Equal(ModoDesempenho.MuitoLeve, RegrasDeDesempenho.Ler("MuitoLeve"));
    }

    [Fact]
    public void Hub_grava_so_o_desempenho_e_nao_perde_o_resto()
    {
        var store = new PreferenciasStore(_arquivo);
        var p = store.Carregar();
        p.ZoomPercentual = 125;
        p.Tema = "Escuro";
        p.MarcaNome = "Minha Loja";
        store.Salvar(p);

        new PreferenciasStore(_arquivo).SalvarDesempenho(ModoDesempenho.MuitoLeve);

        var depois = new PreferenciasStore(_arquivo).Carregar();
        Assert.Equal("MuitoLeve", depois.Desempenho);
        Assert.Equal(125, depois.ZoomPercentual);
        Assert.Equal("Escuro", depois.Tema);
        Assert.Equal("Minha Loja", depois.MarcaNome);
    }

    [Fact]
    public void Muito_leve_deixa_a_busca_do_PDV_mais_calma_e_o_Completo_volta_ao_normal()
    {
        Capturador.Rodar(() => GerenciadorDeDesempenho.Aplicar(ModoDesempenho.MuitoLeve));
        Assert.True(GerenciadorDeDesempenho.MuitoLeve);
        Assert.True(GerenciadorDeDesempenho.Leve);
        Assert.Equal(600, GerenciadorDeDesempenho.AtrasoDaBuscaMs);
        Assert.Equal(40, GerenciadorDeDesempenho.LimiteDaBusca);

        Capturador.Rodar(() => GerenciadorDeDesempenho.Aplicar(ModoDesempenho.Completo));
        Assert.False(GerenciadorDeDesempenho.MuitoLeve);
        Assert.Equal(120, GerenciadorDeDesempenho.AtrasoDaBuscaMs);
        Assert.Equal(200, GerenciadorDeDesempenho.LimiteDaBusca);
    }

    [Fact]
    public void Muito_leve_usa_foto_pequena_e_sem_descanso_e_o_Completo_volta_ao_normal()
    {
        Capturador.Rodar(() => GerenciadorDeDesempenho.Aplicar(ModoDesempenho.MuitoLeve));
        Assert.Equal(180, GerenciadorDeDesempenho.LarguraDeFoto(600));
        Assert.Equal(180, GerenciadorDeDesempenho.LarguraDeFoto(400));
        Assert.Equal(100, GerenciadorDeDesempenho.LarguraDeFoto(100));   // nunca aumenta
        Assert.False(GerenciadorDeDesempenho.DescansoPermitido);

        Capturador.Rodar(() => GerenciadorDeDesempenho.Aplicar(ModoDesempenho.Leve));
        Assert.Equal(600, GerenciadorDeDesempenho.LarguraDeFoto(600));
        Assert.True(GerenciadorDeDesempenho.DescansoPermitido);
    }

    [Fact]
    public void Tarefa_de_fundo_espera_a_venda_so_no_muito_leve_e_por_no_maximo_30_minutos()
    {
        var t0 = new DateTime(2026, 12, 11, 10, 0, 0);
        try
        {
            Capturador.Rodar(() => GerenciadorDeDesempenho.Aplicar(ModoDesempenho.MuitoLeve));
            GerenciadorDeDesempenho.VendaEmAndamento = false;
            Assert.False(GerenciadorDeDesempenho.AdiarTarefaDeFundo("backup", t0));          // sem venda: roda

            GerenciadorDeDesempenho.VendaEmAndamento = true;
            Assert.True(GerenciadorDeDesempenho.AdiarTarefaDeFundo("backup", t0));           // com venda: espera
            Assert.True(GerenciadorDeDesempenho.AdiarTarefaDeFundo("backup", t0.AddMinutes(29)));
            Assert.False(GerenciadorDeDesempenho.AdiarTarefaDeFundo("backup", t0.AddMinutes(31)));   // passou do limite: roda
            Assert.True(GerenciadorDeDesempenho.AdiarTarefaDeFundo("backup", t0.AddMinutes(32)));    // e recomeça a contar

            Capturador.Rodar(() => GerenciadorDeDesempenho.Aplicar(ModoDesempenho.Completo));
            GerenciadorDeDesempenho.VendaEmAndamento = true;
            Assert.False(GerenciadorDeDesempenho.AdiarTarefaDeFundo("backup", t0));          // completo: nunca espera
        }
        finally { GerenciadorDeDesempenho.VendaEmAndamento = false; }
    }

    [Fact]
    public void Aviso_de_PC_fraco_fica_marcado_e_o_resto_das_preferencias_continua()
    {
        var store = new PreferenciasStore(_arquivo);
        var p = store.Carregar();
        Assert.False(p.PcFracoAvisado);
        p.PcFracoAvisado = true;
        p.ZoomPercentual = 110;
        store.Salvar(p);
        store.SalvarDesempenho(ModoDesempenho.Completo);
        var depois = new PreferenciasStore(_arquivo).Carregar();
        Assert.True(depois.PcFracoAvisado);
        Assert.Equal(110, depois.ZoomPercentual);
        Assert.Equal("Completo", depois.Desempenho);
    }

    [Fact]
    public async Task Mudar_o_arquivo_de_fora_aplica_o_modo_novo_sem_reabrir()
    {
        var store = new PreferenciasStore(_arquivo);
        store.Salvar(new Preferencias { Desempenho = "Completo" });
        Capturador.Rodar(() => GerenciadorDeDesempenho.Aplicar(ModoDesempenho.Completo));
        Capturador.Rodar(() => GerenciadorDeDesempenho.Vigiar(_arquivo, () => RegrasDeDesempenho.Ler(new PreferenciasStore(_arquivo).Carregar().Desempenho)));

        store.SalvarDesempenho(ModoDesempenho.MuitoLeve);   // é o que o Hub faz

        for (var i = 0; i < 100 && !GerenciadorDeDesempenho.MuitoLeve; i++) await Task.Delay(50);
        Assert.True(GerenciadorDeDesempenho.MuitoLeve);
    }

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
