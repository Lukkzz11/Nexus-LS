using System.IO;
using NexusLS.BarTender.Models.Designer;
using NexusLS.BarTender.Services;
using NexusLS.BarTender.ViewModels;
using NexusLS.Core.Etiquetas;
using NexusLS.Core.Models;

namespace NexusLS.App.Tests;

/// <summary>"Salvar como padrão" tem de devolver papel, ajuste, desenho, tipo e quantidades, mesmo depois de imprimir outra coisa.</summary>
public sealed class PadraoDeImpressaoTests : IDisposable
{
    private readonly string _prefs = Path.Combine(Path.GetTempPath(), $"bt_padrao_{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        if (File.Exists(_prefs)) File.Delete(_prefs);
    }

    private static Produto Short() => new()
    {
        Id = 987_001,
        Nome = "SHORT",
        PrecoVendaCentavos = 4000,
        Tamanhos = new List<ProdutoTamanho>
        {
            new() { Tamanho = "M", Estoque = 5 },
            new() { Tamanho = "G", Estoque = 5 }
        }
    };

    private static ModeloEtiquetaDesign Modelo(string nome) => new() { Nome = nome, LarguraMm = 50, AlturaMm = 75 };

    private PreparacaoImpressaoViewModel Tela()
    {
        var vm = new PreparacaoImpressaoViewModel(new Mudo(), new Nula());
        vm.UsarPreferencias(_prefs);
        vm.DefinirImpressoras(new[] { "TECLABEL T-3000 Plus" }, "TECLABEL T-3000 Plus");
        return vm;
    }

    [Fact]
    public void Padrao_devolve_quantidades_desenho_e_papel_na_proxima_vez()
    {
        var primeira = Tela();
        var selecao = new SelecaoImpressaoViewModel(Short());
        selecao.DefinirQuantidade("M", 4);
        selecao.DefinirQuantidade("G", 7);
        primeira.Carregar(selecao, Modelo("Meu desenho"), "LOJA");
        primeira.MidiaSelecionada = PerfisMidia.RoloTagRoupas2Colunas50x75;
        primeira.DescerMaisCommand.Execute(null);
        primeira.SalvarPredefinicaoCommand.Execute(null);

        var segunda = Tela();
        var nova = new SelecaoImpressaoViewModel(Short());
        segunda.AplicarPadraoNaSelecao(nova, comQuantidades: true);
        segunda.Carregar(nova, segunda.ModeloPadrao()!, "LOJA");

        Assert.Equal(4, nova.Linhas.Single(l => l.Tamanho == "M").Quantidade);
        Assert.Equal(7, nova.Linhas.Single(l => l.Tamanho == "G").Quantidade);
        Assert.Equal("Meu desenho", segunda.ModeloPadrao()!.Nome);
        Assert.Equal(2, segunda.Colunas);
        Assert.Equal(1, segunda.DescerMm);
    }

    [Fact]
    public void Imprimir_com_outro_papel_nao_troca_o_padrao_salvo()
    {
        var vm = Tela();
        var selecao = new SelecaoImpressaoViewModel(Short());
        selecao.DefinirQuantidade("M", 1);
        vm.Carregar(selecao, Modelo("Meu desenho"), "LOJA");
        vm.MidiaSelecionada = PerfisMidia.RoloTagRoupas2Colunas50x75;
        vm.SalvarPredefinicaoCommand.Execute(null);

        vm.MidiaSelecionada = PerfisMidia.Rolo50x30Gap;
        vm.DescerMaisCommand.Execute(null);
        Assert.True(vm.EnviarParaImpressora());

        var salvo = PreferenciasBarTender.Carregar(_prefs).Impressao!;
        Assert.Equal(75, salvo.Midia!.AlturaEtiquetaMm);
        Assert.Equal(0, salvo.DescerMm);
    }

    [Fact]
    public void Tipo_de_etiqueta_salvo_volta_escolhido()
    {
        var vm = Tela();
        var selecao = new SelecaoImpressaoViewModel(Short()) { TipoEtiquetaSelecionado = OpcaoTipoEtiqueta.TagVestuario };
        selecao.DefinirQuantidade("M", 2);
        vm.Carregar(selecao, OpcaoTipoEtiqueta.TagVestuario.Fabrica!(), "LOJA");
        vm.SalvarPredefinicaoCommand.Execute(null);

        var nova = new SelecaoImpressaoViewModel(Short());
        Tela().AplicarPadraoNaSelecao(nova, comQuantidades: false);

        Assert.Equal(OpcaoTipoEtiqueta.TagVestuario, nova.TipoEtiquetaSelecionado);
        Assert.Equal(0, nova.Total);
    }

    private sealed class Mudo : IDialogoService
    {
        public bool Confirmar(string mensagem, string titulo = "Confirmação", string textoConfirmar = "Confirmar", string textoCancelar = "Cancelar") => true;
        public void Informar(string mensagem, string titulo = "Informação") { }
        public void Erro(string mensagem, string titulo = "Erro") { }
        public void Sucesso(string mensagem, string titulo = "Sucesso") { }
    }

    private sealed class Nula : IImpressoraEtiquetas
    {
        public bool ImprimirPreparacao(
            IEnumerable<NexusLS.BarTender.Models.ItemFila> itens, ModeloEtiquetaDesign modelo, string nomeLoja,
            PerfilMidia midia, string? nomeImpressora, int primeiraPosicao = 1) => true;
    }
}
