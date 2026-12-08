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
