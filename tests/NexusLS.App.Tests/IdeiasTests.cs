using System.IO;
using System.Windows;
using System.Windows.Controls;
using NexusLS.App.Aparencia;
using NexusLS.App.Views;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>As ideias da 8.4 que vivem na tela (item em destaque na tela do cliente...).</summary>
public sealed class IdeiasTests
{
    [Fact]
    public async Task Item_em_destaque_aparece_e_some_sozinho()
    {
        Window? janela = null;
        ItemEmDestaque? destaque = null;
        Capturador.Rodar(() =>
        {
            destaque = new ItemEmDestaque();
            janela = new Window { Width = 900, Height = 700, Left = -20000, Top = 0, ShowActivated = false, ShowInTaskbar = false, Content = new Grid { Children = { destaque } } };
            janela.Show();
        });
        if (!Capturador.Rodar(() => GerenciadorDeDesempenho.AnimacoesAtivas)) { Capturador.Rodar(() => janela!.Close()); return; }

        Assert.True(Capturador.Rodar(() => destaque!.Mostrar("Camiseta Básica", "R$ 59,90", null)));
        Assert.Equal(Visibility.Visible, Capturador.Rodar(() => destaque!.Visibility));
        await Task.Delay(500);
        Assert.True(Capturador.Rodar(() => destaque!.Mostrar("Boné", "R$ 39,90", "C:\nao-existe.jpg"))); // troca o anterior, sem foto
        await Task.Delay(ItemEmDestaque.Entrada + ItemEmDestaque.Parado + ItemEmDestaque.Saida + TimeSpan.FromMilliseconds(400));
        Assert.Equal(Visibility.Collapsed, Capturador.Rodar(() => destaque!.Visibility));
        Assert.Equal(2, Capturador.Rodar(() => destaque!.Mostrados));
        Capturador.Rodar(() => janela!.Close());
    }
}

/// <summary>A busca universal (Ctrl+K): regras e a janela.</summary>
public sealed class BuscaUniversalTests
{
    private static NexusLS.App.Busca.BuscaUniversal Busca(List<string> abertos) => new(
        NexusLS.App.Busca.BuscaUniversal.TelasDoMenu(i => abertos.Add(i.ToString())),
        NexusLS.App.Busca.BuscaUniversal.PaginasDeConfiguracao(c => abertos.Add("cfg:" + c)),
        produtos: t => Task.FromResult<IReadOnlyList<NexusLS.Core.Models.Produto>>(
            new[] { new NexusLS.Core.Models.Produto { Id = 1, Nome = "Bermuda tactel azul", EstoqueAtual = 38, PrecoVendaCentavos = 8990 } }
                .Where(p => p.Nome.Contains(t, StringComparison.OrdinalIgnoreCase)).ToList()),
        abrirProduto: p => abertos.Add("produto:" + p.Nome),
        venda: id => Task.FromResult(id == 1284 ? new NexusLS.Core.Models.Venda { Id = 1284, TotalCentavos = 18480, DataHora = new DateTime(2026, 12, 7, 15, 0, 0) } : null),
        abrirVenda: v => abertos.Add("venda:" + v.Id));

    [Theory]
    [InlineData("1284", 1284)]
    [InlineData("nº 1284", 1284)]
    [InlineData("#1284", 1284)]
    [InlineData("venda 1284", 1284)]
    [InlineData("bermuda 2", null)]
    [InlineData("abc", null)]
    public void Numero_da_venda(string texto, int? esperado) =>
        Assert.Equal(esperado, NexusLS.App.Busca.BuscaUniversal.NumeroDaVenda(texto));

    [Fact]
    public async Task Acha_produto_tela_venda_e_configuracao()
    {
        var abertos = new List<string>();
        var b = Busca(abertos);

        var bermu = await b.BuscarAsync("bermu");
        Assert.Equal(NexusLS.App.Busca.TipoResultado.Produto, bermu[0].Tipo);
        bermu[0].Abrir();
        Assert.Contains("produto:Bermuda tactel azul", abertos);

        var troca = await b.BuscarAsync("troca");
        Assert.Contains(troca, r => r.Tipo == NexusLS.App.Busca.TipoResultado.Tela && r.Titulo.StartsWith("Trocas"));
        Assert.Contains(troca, r => r.Tipo == NexusLS.App.Busca.TipoResultado.Configuracao);
        troca.First(r => r.Tipo == NexusLS.App.Busca.TipoResultado.Tela).Abrir();
        Assert.Contains("Trocas", abertos);

        var venda = await b.BuscarAsync("1284");
        Assert.Single(venda, r => r.Tipo == NexusLS.App.Busca.TipoResultado.Venda);

        var pix = await b.BuscarAsync("pix");
        pix.First(r => r.Tipo == NexusLS.App.Busca.TipoResultado.Configuracao).Abrir();
        Assert.Contains("cfg:pagamentos", abertos);

        Assert.Empty(await b.BuscarAsync("x"));
    }

    [Fact]
    public async Task Janela_mostra_os_resultados_ao_digitar()
    {
        var abertos = new List<string>();
        NexusLS.App.Views.BuscaUniversalWindow? janela = null;
        Capturador.Rodar(() =>
        {
            janela = new NexusLS.App.Views.BuscaUniversalWindow(Busca(abertos)) { Left = -20000, Top = 0, ShowActivated = false };
            janela.Show();
            janela.Texto = "bermu";
        });
        await Capturador.RodarAsync(async () => await janela!.BuscarAsync());
        Assert.True(Capturador.Rodar(() => janela!.Quantidade) >= 1);
        Capturador.Rodar(() => janela!.Close());
    }
}

/// <summary>A Meta do dia no PDV (8.4): barra, texto e confete.</summary>
public sealed class MetaNoPdvTests : IDisposable
{
    private readonly NexusLS.Tests.Infra.BancoDeTeste _banco = new();
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "nexusls-meta-" + Guid.NewGuid().ToString("N"));
    private readonly NexusLS.App.ViewModels.PdvViewModel _vm;

    public MetaNoPdvTests()
    {
        var config = new NexusLS.Core.Services.ConfiguracaoService(_banco.Fabrica);
        _vm = new NexusLS.App.ViewModels.PdvViewModel(new NexusLS.Core.Services.ProdutoService(_banco.Fabrica), new NexusLS.Core.Services.VendaService(_banco.Fabrica),
            new NexusLS.Core.Services.RascunhoService(new NexusLS.Core.Services.RascunhoStore(Path.Combine(_pasta, "r.json")), _banco.Fabrica),
            new NexusLS.Core.Services.ClienteService(_banco.Fabrica),
            new NexusLS.Core.Services.CupomService(_banco.Fabrica, config, new ImpressoraDeMentira()), TimeSpan.Zero);
    }

    public void Dispose()
    {
        _banco.Dispose();
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, true);
    }

    [Fact]
    public async Task Barra_do_PDV_some_quando_o_Lucas_tira_dela_nas_configuracoes()
    {
        _vm.LerConfiguracaoMeta = () => new NexusLS.Core.Metas.ConfiguracaoMeta(true, 120_000, null, MostrarNoPdv: false);
        await _vm.AtualizarMetaAsync();
        Assert.False(_vm.MetaVisivel);
    }

    [Fact]
    public async Task Barra_mostra_quanto_falta_e_some_quando_desligada()
    {
        _vm.LerConfiguracaoMeta = () => new NexusLS.Core.Metas.ConfiguracaoMeta(true, 120_000);
        await _vm.AtualizarMetaAsync();
        Assert.True(_vm.MetaVisivel);
        Assert.False(_vm.MetaBatida);
        Assert.Equal(0, _vm.MetaFracao);
        Assert.Contains("falta", _vm.MetaTexto);

        _vm.LerConfiguracaoMeta = () => new NexusLS.Core.Metas.ConfiguracaoMeta(false);
        await _vm.AtualizarMetaAsync();
        Assert.False(_vm.MetaVisivel);

        // Sem valor fixo e sem histórico de vendas: não há meta para sugerir.
        _vm.LerConfiguracaoMeta = () => new NexusLS.Core.Metas.ConfiguracaoMeta(true, 0);
        await _vm.AtualizarMetaAsync();
        Assert.False(_vm.MetaVisivel);
    }

    [Fact]
    public async Task Confete_solta_e_se_apaga_em_um_segundo()
    {
        System.Windows.Window? janela = null;
        Capturador.Rodar(() =>
        {
            janela = new System.Windows.Window { Width = 400, Height = 300, Left = -20000, Top = 0, ShowActivated = false, ShowInTaskbar = false, Content = new System.Windows.Controls.Grid() };
            janela.Show();
        });
        if (!Capturador.Rodar(() => GerenciadorDeDesempenho.AnimacoesAtivas)) { Capturador.Rodar(() => janela!.Close()); return; }
        var grade = Capturador.Rodar(() => (System.Windows.FrameworkElement)janela!.Content);
        int Camadas() => Capturador.Rodar(() => System.Windows.Documents.AdornerLayer.GetAdornerLayer(grade)?.GetAdorners(grade)?.Length ?? 0);
        Assert.True(Capturador.Rodar(() => Confete.Soltar(grade)));
        Assert.Equal(1, Camadas());
        await Task.Delay(1400);
        Assert.Equal(0, Camadas());
        Capturador.Rodar(() => janela!.Close());
    }
}

/// <summary>O desenho do Pulso da loja (8.4): confere que desenha e, com NEXUSLS_PRINTS, salva a imagem.</summary>
public sealed class PulsoDesenhoTests
{
    [Fact]
    public void Desenha_o_pulso()
    {
        var agora = new DateTime(2026, 12, 8, 15, 0, 0);
        DateTime D(int dias, double h) => agora.Date.AddDays(dias).AddHours(h);
        var vendas = new List<(DateTime, long)>
        {
            (D(0, 9.2), 8_900), (D(0, 10.5), 25_000), (D(0, 11.1), 4_500), (D(0, 13.4), 15_900), (D(0, 14.6), 6_900),
            (D(-7, 9.5), 12_000), (D(-7, 11), 30_000), (D(-7, 14), 20_000), (D(-7, 17), 25_000),
            (D(-14, 10), 18_000), (D(-14, 12), 22_000), (D(-14, 15), 30_000), (D(-14, 18), 10_000),
        };
        var pulso = NexusLS.Core.Metas.PulsoDaLoja.Montar(vendas, agora);
        var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(dir)) return;
        Capturador.Desenhar(() => new System.Windows.Controls.Border
        {
            Padding = new System.Windows.Thickness(20), Background = System.Windows.Media.Brushes.White, Width = 760, Height = 260,
            Child = new PulsoDaLojaControl { Pulso = pulso, Height = 140 },
        }, Path.Combine(dir, "pulso.png"), 760, 260);
    }
}

/// <summary>A janela do Resumo do dia (8.4): avança pelas telas e fecha no fim.</summary>
public sealed class ResumoDoDiaJanelaTests
{
    [Fact]
    public void Avanca_pelas_telas_e_fecha()
    {
        var dia = new DateTime(2026, 12, 8);
        var vendas = new List<(DateTime, long)> { (dia.AddHours(10), 10_000), (dia.AddHours(17), 30_000) };
        var campeao = new NexusLS.Core.Services.ProdutoMaisVendido(1, 7, "Bermuda", null, 5, 20_000, 2);
        var resumo = NexusLS.Core.Metas.ResumoDoDia.Montar(dia, vendas, 20_000, campeao, new NexusLS.Core.Metas.SituacaoMeta(40_000, 30_000));
        ResumoDoDiaWindow? janela = null;
        var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        Capturador.Rodar(() =>
        {
            janela = new ResumoDoDiaWindow(resumo) { Left = -20000, Top = 0, ShowActivated = false };
            janela.Show();
        });
        Assert.Equal(4, Capturador.Rodar(() => janela!.TotalDeTelas));
        Assert.Equal(0, Capturador.Rodar(() => janela!.TelaAtual));
        Capturador.Rodar(() => janela!.Avancar());
        Assert.Equal(1, Capturador.Rodar(() => janela!.TelaAtual));
        Capturador.Rodar(() => { janela!.Avancar(); janela.Avancar(); });
        Assert.Equal(3, Capturador.Rodar(() => janela!.TelaAtual));
        Capturador.Rodar(() => janela!.Avancar()); // depois da última: fecha
        Assert.False(Capturador.Rodar(() => janela!.IsVisible));
    }
}

/// <summary>A janela de Novidades (8.8): páginas, Próximo e fim.</summary>
public sealed class NovidadesJanelaTests
{
    [Fact]
    public void Avanca_pelas_paginas_e_fecha_no_fim()
    {
        var paginas = new[]
        {
            new NexusLS.Core.Novidades.PaginaDeNovidade("", "Um", "Primeira."),
            new NexusLS.Core.Novidades.PaginaDeNovidade("", "Dois", "Segunda.")
        };
        NovidadesWindow? janela = null;
        Capturador.Rodar(() => { janela = new NovidadesWindow(paginas, "1.2.190") { Left = -20000, Top = 0, ShowActivated = false }; janela.Show(); });
        Assert.Equal(2, Capturador.Rodar(() => janela!.TotalDePaginas));
        Assert.Equal(0, Capturador.Rodar(() => janela!.PaginaAtual));
        Capturador.Rodar(() => janela!.Avancar());
        Assert.Equal(1, Capturador.Rodar(() => janela!.PaginaAtual));
        Capturador.Rodar(() => janela!.Avancar());
        Assert.False(Capturador.Rodar(() => janela!.IsVisible));
    }
}
