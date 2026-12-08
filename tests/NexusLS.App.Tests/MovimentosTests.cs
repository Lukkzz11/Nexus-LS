using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using NexusLS.App.Aparencia;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>Os movimentos da 8.3: placar do total, leitor de código, tremer, piscar, item novo e modais.</summary>
public sealed class MovimentosTests
{
    [Theory]
    [InlineData("R$ 150", "R$ 120", "R$ 120", "R$ 150")]
    [InlineData("R$ 1.299", "R$ 980", "R$ 980", "R$ 1.299")]
    [InlineData("R$ 0", "R$ 45", "R$ 45", "R$ 0")]
    public void Placar_rola_do_valor_antigo_ao_novo(string novo, string antigo, string primeiro, string ultimo)
    {
        var (a, z) = Capturador.Rodar(() =>
        {
            var q = Painel.Quadros(novo, antigo, Painel.DuracaoPlacar)!;
            return (((System.Windows.Media.Animation.DiscreteStringKeyFrame)q.KeyFrames[0]).Value,
                    ((System.Windows.Media.Animation.DiscreteStringKeyFrame)q.KeyFrames[^1]).Value);
        });
        Assert.Equal(primeiro, a);
        Assert.Equal(ultimo, z);
    }

    [Fact]
    public void Placar_com_o_mesmo_valor_nao_rola() =>
        Assert.Null(Capturador.Rodar(() => Painel.Quadros("R$ 80", "R$ 80", Painel.DuracaoPlacar)));

    [Fact]
    public void Leitor_e_digitacao_rapida_terminando_em_Enter()
    {
        Capturador.Rodar(() =>
        {
            var caixa = new TextBox();
            long t = 1000;
            for (var i = 0; i < 13; i++) Movimentos.Tecla(caixa, t += 15); // EAN-13 pelo leitor
            Assert.True(Movimentos.Enter(caixa, t + 20));

            for (var i = 0; i < 13; i++) Movimentos.Tecla(caixa, t += 180); // gente digitando
            Assert.False(Movimentos.Enter(caixa, t + 200));

            for (var i = 0; i < 3; i++) Movimentos.Tecla(caixa, t += 10); // rápido, mas curto
            Assert.False(Movimentos.Enter(caixa, t + 10));
        });
    }

    [Fact]
    public async Task Tremer_piscar_item_novo_e_modal_numa_janela_de_verdade()
    {
        Window? janela = null;
        TextBox? caixa = null;
        ListBox? lista = null;
        Grid? sobreposicao = null;
        Border? modal = null;
        var itens = new ObservableCollection<string> { "Boné" };
        Capturador.Rodar(() =>
        {
            caixa = new TextBox { Width = 300, Height = 40 };
            lista = new ListBox { ItemsSource = itens, Height = 200 };
            Movimentos.SetEntradaDeItens(lista, true);
            modal = new Border { Width = 200, Height = 100, Visibility = Visibility.Collapsed };
            sobreposicao = new Grid { Children = { modal } };
            Movimentos.SetSurgirFilhos(sobreposicao, true);
            var raiz = new StackPanel { Children = { caixa, lista, sobreposicao } };
            janela = new Window { Width = 500, Height = 500, Left = -20000, Top = 0, ShowActivated = false, ShowInTaskbar = false, Content = raiz };
            janela.Show();
        });
        if (!Capturador.Rodar(() => GerenciadorDeDesempenho.AnimacoesAtivas)) { Capturador.Rodar(() => janela!.Close()); return; }

        int Brilhos(UIElement e) => Capturador.Rodar(() => AdornerLayer.GetAdornerLayer(e)?.GetAdorners(e)?.Length ?? 0);

        Capturador.Rodar(() => Movimentos.Tremer(caixa!));
        Assert.Equal(1, Brilhos(caixa!));
        Assert.True(Capturador.Rodar(() => caixa!.RenderTransform is System.Windows.Media.TranslateTransform));
        Capturador.Rodar(() => Movimentos.Tremer(caixa!)); // de novo: troca o brilho, não empilha
        Assert.Equal(1, Brilhos(caixa!));
        await Task.Delay(900);
        Assert.Equal(0, Brilhos(caixa!)); // apagou sozinho

        Capturador.Rodar(() => itens.Add("Camisa"));
        await Task.Delay(150);
        var linha = Capturador.Rodar(() => (UIElement)lista!.ItemContainerGenerator.ContainerFromIndex(1));
        Assert.Equal(1, Brilhos(linha));

        Capturador.Rodar(() => modal!.Visibility = Visibility.Visible);
        await Task.Delay(30);
        Assert.True(Capturador.Rodar(() => modal!.RenderTransform is System.Windows.Media.ScaleTransform));
        await Task.Delay(400);
        Assert.Equal(1.0, Capturador.Rodar(() => modal!.Opacity)); // terminou inteira
        Capturador.Rodar(() => janela!.Close());
    }

    [Fact]
    public async Task Trilha_so_anima_quando_a_etapa_avanca_e_cascata_entra_os_primeiros()
    {
        Window? janela = null;
        ItemsControl? trilha = null;
        ListBox? busca = null;
        var etapas = new ObservableCollection<string> { "feita", "atual", "", "", "" };
        var resultados = new ObservableCollection<string>();
        Capturador.Rodar(() =>
        {
            trilha = new ItemsControl { ItemsSource = etapas, ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(StackPanel))) };
            Movimentos.SetTrilhaChave(trilha, "teste-" + Guid.NewGuid());
            busca = new ListBox { ItemsSource = resultados, Height = 700 };
            janela = new Window { Width = 400, Height = 900, Left = -20000, Top = 0, ShowActivated = false, ShowInTaskbar = false,
                Content = new StackPanel { Children = { trilha, busca } } };
            janela.Show();
        });
        if (!Capturador.Rodar(() => GerenciadorDeDesempenho.AnimacoesAtivas)) { Capturador.Rodar(() => janela!.Close()); return; }
        await Task.Delay(100);

        Assert.Equal(0, Capturador.Rodar(() => Movimentos.ConferirTrilha(trilha!))); // a mesma: nada
        Capturador.Rodar(() => { etapas[1] = "feita"; etapas[2] = "atual"; });
        await Task.Delay(100); // a própria lista confere sozinha depois da mudança
        Capturador.Rodar(() => { etapas[2] = "feita"; etapas[3] = "atual"; });
        Assert.Equal(2, Capturador.Rodar(() => Movimentos.ConferirTrilha(trilha!))); // a que virou feita e a nova atual

        Capturador.Rodar(() => { for (var i = 0; i < 15; i++) resultados.Add("Produto " + i); });
        await Task.Delay(100);
        Assert.Equal(10, Capturador.Rodar(() => Movimentos.Cascata(busca!))); // só os 10 primeiros
        Capturador.Rodar(() => janela!.Close());
    }

    [Fact]
    public void Pontos_do_pin_enchem_com_minimo_de_quatro()
    {
        Capturador.Rodar(() =>
        {
            var p = new NexusLS.App.Views.PontosDoPin();
            Assert.Equal(4, p.Children.Count);
            p.Mostrar(2);
            Assert.Equal(2, p.Cheios);
            Assert.Equal(4, p.Children.Count);
            p.Mostrar(6);
            Assert.Equal(6, p.Children.Count);
            p.Mostrar(0);
            Assert.Equal(4, p.Children.Count);
        });
    }

    [Fact]
    public async Task Dialogo_escurece_a_janela_de_tras_e_limpa_ao_fechar()
    {
        Window? dono = null;
        Grid? fundo = null;
        Capturador.Rodar(() =>
        {
            Movimentos.LigarJanelasDeDialogo();
            fundo = new Grid();
            dono = new Window { Width = 500, Height = 400, Left = -20000, Top = 0, ShowActivated = false, ShowInTaskbar = false, Content = fundo };
            dono.Show();
        });
        if (!Capturador.Rodar(() => GerenciadorDeDesempenho.AnimacoesAtivas)) { Capturador.Rodar(() => dono!.Close()); return; }
        int Escuros() => Capturador.Rodar(() => AdornerLayer.GetAdornerLayer(fundo!)?.GetAdorners(fundo!)?.Length ?? 0);

        var durante = -1;
        var _ = Capturador.RodarAsync(async () =>
        {
            var dialogo = new Window { Width = 200, Height = 100, Left = -20000, Top = 0, ShowInTaskbar = false, Owner = dono, Content = new Grid() };
            dialogo.Loaded += async (_, _) =>
            {
                await Task.Delay(250);
                durante = AdornerLayer.GetAdornerLayer(fundo!)?.GetAdorners(fundo!)?.Length ?? 0;
                dialogo.Close();
            };
            dialogo.ShowDialog();
            await Task.CompletedTask;
        });
        for (var i = 0; i < 100 && durante < 0; i++) await Task.Delay(20);
        Assert.Equal(1, durante);
        await Task.Delay(400);
        Assert.Equal(0, Escuros());
        Capturador.Rodar(() => dono!.Close());
    }

    [Fact]
    public async Task Dialogo_com_saida_animada_devolve_a_mesma_resposta()
    {
        Window? dono = null;
        Capturador.Rodar(() =>
        {
            Movimentos.LigarJanelasDeDialogo();
            dono = new Window { Width = 300, Height = 200, Left = -20000, Top = 0, ShowActivated = false, ShowInTaskbar = false, Content = new Grid() };
            dono.Show();
        });
        bool? resposta = null;
        await Capturador.RodarAsync(async () =>
        {
            var dialogo = new Window { Width = 200, Height = 100, Left = -20000, Top = 0, ShowInTaskbar = false, Owner = dono, Content = new Grid() };
            dialogo.Loaded += async (_, _) => { await Task.Delay(200); dialogo.DialogResult = true; };
            resposta = dialogo.ShowDialog();
            await Task.CompletedTask;
        });
        Assert.True(resposta);
        Capturador.Rodar(() => dono!.Close());
    }
}
