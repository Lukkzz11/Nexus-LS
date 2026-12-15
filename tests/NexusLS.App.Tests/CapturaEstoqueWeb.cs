using System.IO;
using NexusLS.App.Aparencia;
using NexusLS.App.ViewModels;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>
/// Estoque da loja no layout da web aprovada: a lista com grade, margem e vendas de 30 dias, a faixa de atenção
/// que filtra e o painel do produto. Confere os números e, com NEXUSLS_PRINTS, desenha as telas (claro e escuro).
/// </summary>
[Collection("Sessao")]
public sealed class CapturaEstoqueWeb : IDisposable
{
    private readonly BancoDeTeste _banco = new();

    public void Dispose() => _banco.Dispose();

    private static async Task AteAsync(Func<bool> condicao)
    {
        for (var i = 0; i < 400 && !condicao(); i++) await Task.Delay(10);
    }

    private async Task<EstoqueLojaViewModel> TelaAsync()
    {
        var p = new ProdutoService(_banco.Fabrica);
        var est = new EstoqueService(_banco.Fabrica);
        var vendas = new VendaService(_banco.Fabrica);
        var trocas = new TrocaService(_banco.Fabrica);
        var n = 0;
        async Task<int> Novo(string nome, string cat, long preco, long custo, int min, string? grade, int[] qtds, bool comCodigo = true, bool sobra = false, bool semBaixa = false)
        {
            n++;
            var cod = comCodigo ? "78900000" + n.ToString("00000") : null;
            var prod = await p.CadastrarAsync(new DadosProduto(nome, cod, preco, custo, min, "10" + n.ToString("00"), 0, cat, VenderSemBaixa: semBaixa, Sobra: sobra, Cores: "Preto, Branco"), grade is null ? qtds.FirstOrDefault() : 0);
            if (grade is not null)
            {
                var tams = grade.Split(',');
                await p.AdicionarGradeAsync(prod.Id, tams);
                for (var i = 0; i < tams.Length; i++)
                    if (qtds[i] > 0) await est.AjustarAsync(prod.Id, TipoMovimentacao.Entrada, qtds[i], "chegou do fornecedor", tams[i]);
            }
            return prod.Id;
        }
        var camiseta = await Novo("Camiseta Onda Classic", "Camisetas", 7990, 3000, 6, "P,M,G,GG", new[] { 5, 8, 0, 3 });
        await Novo("Camiseta Estampada Verão", "Camisetas", 6990, 0, 5, "P,M,G", new[] { 1, 2, 1 });
        var bermuda = await Novo("Bermuda Maré Alta", "Bermudas", 8990, 3500, 4, "38,40,42,44", new[] { 3, 0, 0, 2 });
        await Novo("Boné Aba Reta", "Acessórios", 2990, 800, 3, null, new[] { 25 }, comCodigo: false);
        await Novo("Meia Esportiva (par)", "Acessórios", 1500, 400, 6, null, new[] { 0 });
        await Novo("Jaqueta Corta-Vento", "Jaquetas", 17990, 6000, 0, "M,G", new[] { 2, 1 }, sobra: true);
        await Novo("Bordado personalizado", "Serviços", 2500, 0, 0, null, new[] { 0 }, semBaixa: true);

        for (var i = 0; i < 3; i++)
            await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(camiseta, 2, "M"), new ItemCarrinho(bermuda, 1, "38") }, 0, FormaPagamento.Pix));
        var v = await vendas.FinalizarAsync(new PedidoVenda(new[] { new ItemCarrinho(camiseta, 1, "P") }, 0, FormaPagamento.Pix));
        await trocas.DevolverAsync(v.Id, new[] { new ItemADevolver(v.Itens.Single().Id, 1, Defeito: "Costura aberta") }, "Defeito: Costura aberta");

        var vm = new EstoqueLojaViewModel(p, est, trocas: trocas, vendas: vendas);
        await AteAsync(() => vm.Linhas.Count == 7);
        return vm;
    }

    [Fact]
    public async Task Filtros_de_valor_preco_estoque_margem_e_sem_venda_e_a_barrinha_do_estoque()
    {
        var vm = await TelaAsync();
        // Preço de venda de R$ 60,00 até R$ 90,00: Onda (79,90), Estampada (69,90) e Bermuda (89,90).
        vm.PrecoDe = "60"; vm.PrecoAte = "90";
        await AteAsync(() => vm.Linhas.Count == 3);
        Assert.Equal(3, vm.Linhas.Count);
        Assert.Equal(2, vm.FiltrosDeValorAtivos);
        Assert.Equal("Filtros (2)", vm.TextoBotaoFiltros);
        // Só quem não vendeu em 30 dias: a Estampada (a Onda e a Bermuda venderam).
        vm.SemVendaEm30Dias = true;
        await AteAsync(() => vm.Linhas.Count == 1);
        Assert.Equal("Camiseta Estampada Verão", vm.Linhas.Single().Nome);
        // Margem mínima de 50%: a Estampada não tem custo, então sai.
        vm.MargemMinima = "50";
        await AteAsync(() => vm.Linhas.Count == 0);
        Assert.Empty(vm.Linhas);
        vm.LimparFiltrosDeValorCommand.Execute(null);
        await AteAsync(() => vm.Linhas.Count == 7);
        Assert.Equal(7, vm.Linhas.Count);
        Assert.Equal(0, vm.FiltrosDeValorAtivos);
        // Quantidade em estoque: só 0 a 0 mostra o esgotado (a meia).
        vm.EstoqueDe = "0"; vm.EstoqueAte = "0";
        await AteAsync(() => vm.Linhas.Count <= 3);
        Assert.Contains(vm.Linhas, l => l.Nome == "Meia Esportiva (par)");
        Assert.All(vm.Linhas.Where(l => !l.SemBaixa), l => Assert.Equal(0, l.Estoque));
        // Barrinha: esgotado vazia, sem baixa escondida, boné com 25 peças e mínimo 3 enche o que dá (25/20 → cheia).
        vm.LimparFiltrosDeValorCommand.Execute(null);
        await AteAsync(() => vm.Linhas.Count == 7);
        Assert.Equal(0, vm.Linhas.Single(l => l.Nome == "Meia Esportiva (par)").BarraNivel);
        Assert.False(vm.Linhas.Single(l => l.SemBaixa).MostraBarra);
        Assert.Equal(1.0, vm.Linhas.Single(l => l.Nome == "Boné Aba Reta").BarraNivel);
    }

    [Fact]
    public async Task Lista_conta_atencao_filtra_e_abre_o_painel()
    {
        var vm = await TelaAsync();
        var cam = vm.Linhas.Single(l => l.Nome == "Camiseta Onda Classic");
        Assert.Equal(7, cam.Vendeu30d);                        // 3x2 M + 1 P (a devolução não apaga a venda)
        Assert.Contains(cam.Problemas, x => x.Texto == "Sem G");
        Assert.Contains(cam.Problemas, x => x.Texto == "1 com defeito");
        var estampada = vm.Linhas.Single(l => l.Nome == "Camiseta Estampada Verão");
        Assert.Equal("Abaixo do mínimo", estampada.SituacaoTexto);   // 4 peças, mínimo 5
        Assert.Equal("+1", estampada.SituacaoMais);                    // e sem preço de custo
        Assert.Equal("Esgotado", vm.Linhas.Single(l => l.Nome == "Meia Esportiva (par)").SituacaoTexto);
        Assert.Equal("Sem código de barras", vm.Linhas.Single(l => l.Nome == "Boné Aba Reta").SituacaoTexto);
        Assert.Equal("—", vm.Linhas.Single(l => l.SemBaixa).EstoqueTexto);
        Assert.Equal(2, vm.ContagemTamanhoZerado);
        Assert.Equal(1, vm.ContagemComDefeito);

        vm.FiltrarAtencaoCommand.Execute("semtam");
        await AteAsync(() => vm.Linhas.Count == 2);
        Assert.Equal(2, vm.Linhas.Count);
        vm.TirarFiltroCommand.Execute(null);
        await AteAsync(() => vm.Linhas.Count == 7);

        vm.CategoriaFiltro = "Acessórios";
        await AteAsync(() => vm.Linhas.Count == 2);
        Assert.All(vm.Linhas, l => Assert.Equal("Acessórios", l.Categoria));
        vm.CategoriaFiltro = EstoqueLojaViewModel.TodasAsCategorias;
        await AteAsync(() => vm.Linhas.Count == 7);

        cam = vm.Linhas.Single(l => l.Nome == "Camiseta Onda Classic");
        vm.AbrirTamanho(cam, "G");
        await AteAsync(() => vm.TamanhoSelecionado?.Tamanho == "G");
        Assert.True(vm.PainelAberto);
        Assert.Equal("G", vm.TamanhoSelecionado!.Tamanho);
        Assert.Equal(6, vm.GradeFicha.Single(t => t.Nome == "M").Vendeu30d);
        Assert.Equal("Ajuste de estoque · tamanho G", vm.TituloAjuste);
        vm.AjustePerda = true;
        Assert.Equal(TipoMovimentacao.Perda, vm.TipoSelecionado.Tipo);
        vm.AjusteEntrada = true;
        vm.QuantidadeTexto = "4";
        Assert.Equal("Vai ficar com 4 peças.", vm.PreviaAjuste);

        vm.FecharPainelCommand.Execute(null);
        Assert.False(vm.PainelAberto);
    }

    [Fact]
    public async Task Enter_com_codigo_lido_abre_o_produto_no_tamanho()
    {
        var vm = await TelaAsync();
        var bermuda = vm.Linhas.Single(l => l.Nome == "Bermuda Maré Alta");
        var cod44 = (await new ProdutoService(_banco.Fabrica).ListarTamanhosAsync(bermuda.Id)).Single(t => t.Tamanho == "44").CodigoBarras!;

        vm.Busca = cod44;
        await vm.AbrirPeloCodigoCommand.ExecuteAsync(null);
        await AteAsync(() => vm.TamanhoSelecionado?.Tamanho == "44");

        Assert.Equal(bermuda.Id, vm.IdEditando);
        Assert.Equal("44", vm.TamanhoSelecionado!.Tamanho);
        Assert.Equal("", vm.Busca);
    }

    [Fact]
    public async Task Desenha_o_estoque_igual_a_web()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);
        var vm = await TelaAsync();

        Capturador.SalvarEstoque(vm, Path.Combine(saida, "estoque-web-lista.png"), 1, largura: 1500, altura: 860);

        var cam = vm.Linhas.Single(l => l.Nome == "Camiseta Onda Classic");
        Capturador.Rodar(() => vm.AbrirTamanho(cam, "G"));
        await AteAsync(() => vm.TamanhoSelecionado?.Tamanho == "G" && vm.Ficha is not null);
        Capturador.Rodar(() => vm.QuantidadeTexto = "4");
        Capturador.SalvarEstoque(vm, Path.Combine(saida, "estoque-web-tamanhos.png"), 1, largura: 1500, altura: 860);
        Capturador.SalvarEstoque(vm, Path.Combine(saida, "estoque-web-produto.png"), 0, largura: 1500, altura: 860);
        Capturador.SalvarEstoque(vm, Path.Combine(saida, "estoque-web-historico.png"), 2, largura: 1500, altura: 860);

        Capturador.Rodar(() => vm.FiltrarAtencaoCommand.Execute("semtam"));
        await AteAsync(() => vm.Linhas.Count == 2);
        try
        {
            Capturador.Rodar(() => GerenciadorDeTema.Aplicar(true));
            Capturador.SalvarEstoque(vm, Path.Combine(saida, "estoque-web-escuro.png"), 1, largura: 1500, altura: 860);
        }
        finally { Capturador.Rodar(() => GerenciadorDeTema.Aplicar(false)); }
    }

    /// <summary>Todas as visões do Estoque (lista com categorias em pílulas, produto aberto, adicionar sobra, peças com defeito, Mais, Filtros) para o Lucas ver.</summary>
    [Fact]
    public async Task Desenha_as_visoes_do_estoque()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);
        var vm = await TelaAsync();
        var produtos = new ProdutoService(_banco.Fabrica);
        var estoque = new EstoqueService(_banco.Fabrica);
        var trocas = new TrocaService(_banco.Fabrica);

        Capturador.SalvarEstoque(vm, Path.Combine(saida, "1-lista.png"), 1, largura: 1500, altura: 700);

        // Escolheu uma categoria (a pílula fica marcada)
        Capturador.Rodar(() => vm.CategoriaFiltro = "Acessórios");
        await AteAsync(() => vm.Linhas.Count == 2);
        Capturador.SalvarEstoque(vm, Path.Combine(saida, "2-categoria-acessorios.png"), 1, largura: 1500, altura: 700);
        Capturador.Rodar(() => vm.CategoriaFiltro = EstoqueLojaViewModel.TodasAsCategorias);
        await AteAsync(() => vm.Linhas.Count == 7);

        // Clicou no Boné Aba Reta: abre o painel
        var bone = vm.Linhas.Single(l => l.Nome == "Boné Aba Reta");
        Capturador.Rodar(() => vm.AbrirTamanho(bone, "Único"));
        await AteAsync(() => vm.Ficha is not null && vm.Ficha.Nome == "Boné Aba Reta");
        Capturador.SalvarEstoque(vm, Path.Combine(saida, "3-bone-tamanhos.png"), 1, largura: 1500, altura: 860);
        Capturador.SalvarEstoque(vm, Path.Combine(saida, "4-bone-produto.png"), 0, largura: 1500, altura: 860);
        Capturador.SalvarEstoque(vm, Path.Combine(saida, "5-bone-historico.png"), 2, largura: 1500, altura: 860);
        Capturador.Rodar(() => vm.FecharPainelCommand.Execute(null));

        // Adicionar sobra / Peças com defeito (janelas)
        Capturador.DesenharJanela(() => new NexusLS.App.Views.NovoProdutoWindow(produtos, estoque, 100, 3, true), Path.Combine(saida, "6-adicionar-sobra.png"), 760, 820);
        Capturador.DesenharJanela(() => new NexusLS.App.Views.DefeitosEstoqueWindow(trocas, produtos, null), Path.Combine(saida, "7-pecas-com-defeito.png"), 1100, 640);

        // Mais (menu) e Filtros (painel): o menu e o painel são popups, então desenho o conteúdo deles sozinho
        Capturador.Desenhar(() =>
        {
            var v = new NexusLS.App.Views.EstoqueLojaView { DataContext = vm };
            var menu = new System.Windows.Controls.StackPanel { Margin = new System.Windows.Thickness(6) };
            var cm = ((System.Windows.Controls.Button)v.FindName("BotaoMais")).ContextMenu!;
            cm.DataContext = vm;
            foreach (var item in cm.Items)
            {
                if (item is System.Windows.Controls.Separator) menu.Children.Add(new System.Windows.Controls.Border { Height = 1, Margin = new System.Windows.Thickness(0, 4, 0, 4), Background = (System.Windows.Media.Brush)System.Windows.Application.Current.Resources["CorBorda"] });
                else if (item is System.Windows.Controls.MenuItem mi) menu.Children.Add(new System.Windows.Controls.TextBlock { Text = mi.Header?.ToString(), Margin = new System.Windows.Thickness(10, 6, 10, 6), Opacity = mi.IsEnabled ? 1 : .45 });
            }
            return new System.Windows.Controls.Border
            {
                Width = 300, Background = (System.Windows.Media.Brush)System.Windows.Application.Current.Resources["CorPainel"],
                BorderBrush = (System.Windows.Media.Brush)System.Windows.Application.Current.Resources["CorBordaCampo"], BorderThickness = new System.Windows.Thickness(1),
                CornerRadius = new System.Windows.CornerRadius(8), HorizontalAlignment = System.Windows.HorizontalAlignment.Left, VerticalAlignment = System.Windows.VerticalAlignment.Top, Child = menu
            };
        }, Path.Combine(saida, "8-menu-mais.png"), 360, 420);
        Capturador.Desenhar(() =>
        {
            var v = new NexusLS.App.Views.EstoqueLojaView { DataContext = vm };
            var b = (System.Windows.Controls.Border)((System.Windows.Controls.Primitives.Popup)v.FindName("PopFiltrosDeValor")).Child;
            ((System.Windows.Controls.Primitives.Popup)v.FindName("PopFiltrosDeValor")).Child = null;
            b.DataContext = vm; b.HorizontalAlignment = System.Windows.HorizontalAlignment.Left; b.VerticalAlignment = System.Windows.VerticalAlignment.Top;
            return b;
        }, Path.Combine(saida, "9-filtros.png"), 400, 460);
    }
}
