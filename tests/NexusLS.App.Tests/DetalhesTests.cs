using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using NexusLS.App.Aparencia;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>Os detalhes de canto da 8.7: abas, selos das teclas, botões, "✓ Salvo" e campo com erro.</summary>
public sealed class DetalhesTests
{
    [Theory]
    [InlineData("Salvar", "✓ Salvo")]
    [InlineData("Salvar pedido", "✓ Salvo")]
    [InlineData("Copiar código", "✓ Copiado")]
    [InlineData("Copiar preço", "✓ Copiado")]
    [InlineData("Salvar XML de conferência", null)]
    [InlineData("Salvar os dados do cliente (LGPD)", null)]
    [InlineData("Copiar da base", null)]
    [InlineData("Excluir", null)]
    [InlineData("", null)]
    public void Confirmacao_so_para_salvar_e_copiar(string rotulo, string? esperado) =>
        Assert.Equal(esperado, Detalhes.Confirmacao(rotulo));

    [Fact]
    public void Palavras_sem_acento_e_minusculas() =>
        Assert.Equal(new[] { "hora", "invalida", "escreva" }, Detalhes.Palavras("Hora inválida. Escreva: 14"));

    [Fact]
    public async Task Janela_de_verdade_abas_teclas_botao_e_campo_com_erro()
    {
        Window? janela = null;
        TabControl? abas = null;
        TextBox? hora = null, titulo = null;
        Border? selo = null;
        Button? salvar = null;
        Capturador.Rodar(() =>
        {
            abas = new TabControl { Height = 120 };
            abas.SetResourceReference(FrameworkElement.StyleProperty, "AbasSublinhadas");
            abas.Items.Add(new TabItem { Header = "Dados" });
            abas.Items.Add(new TabItem { Header = "Compras" });
            selo = new Border { Child = new TextBlock { Text = "F8 / Espaço" } };
            titulo = new TextBox { Width = 200 };
            hora = new TextBox { Width = 120 };
            salvar = new Button { Content = "Salvar", Width = 120 };
            var form = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = "Título" }, titulo,
                    new TextBlock { Text = "Hora" }, hora,
                    salvar
                }
            };
            janela = new Window
            {
                Width = 600, Height = 500, Left = -20000, Top = 0, ShowActivated = false, ShowInTaskbar = false,
                Content = new StackPanel { Children = { abas, selo, form } }
            };
            janela.Show();
        });
        if (!Capturador.Rodar(() => GerenciadorDeDesempenho.AnimacoesAtivas)) { Capturador.Rodar(() => janela!.Close()); return; }
        await Task.Delay(100);

        // Abas: a linha corre por cima enquanto troca e some no fim.
        int CamadaDas(UIElement e) => Capturador.Rodar(() => AdornerLayer.GetAdornerLayer(e)?.GetAdorners(e)?.Length ?? 0);
        Capturador.Rodar(() => abas!.SelectedIndex = 1);
        Assert.Equal(1, CamadaDas(abas!));
        await Task.Delay(400);
        Assert.Equal(0, CamadaDas(abas!));

        // Selo da tecla.
        Assert.Equal(1, Capturador.Rodar(() => Detalhes.PiscarSeloDaTecla(janela!, "F8")));
        Assert.Equal(0, Capturador.Rodar(() => Detalhes.PiscarSeloDaTecla(janela!, "F2")));

        // Botão apertado encolhe e volta.
        Assert.True(Capturador.Rodar(() => Detalhes.Apertar(salvar, true)));
        await Task.Delay(150);
        Assert.Equal(Detalhes.EscalaApertado, Capturador.Rodar(() => ((System.Windows.Media.ScaleTransform)salvar!.RenderTransform).ScaleX), 2);
        Capturador.Rodar(() => Detalhes.Apertar(salvar, false));
        await Task.Delay(200);
        Assert.Equal(1.0, Capturador.Rodar(() => ((System.Windows.Media.ScaleTransform)salvar!.RenderTransform).ScaleX), 2);

        // Campo com erro: o que a mensagem cita.
        Assert.Same(hora, Capturador.Rodar(() => Detalhes.MarcarCampoComErro(janela!, "Hora inválida. Escreva assim: 14:30")));
        Assert.Null(Capturador.Rodar(() => Detalhes.MarcarCampoComErro(janela!, "Não deu para conectar.")));

        // "✓ Salvo" por um tempo e volta ao rótulo.
        var conf = Capturador.RodarAsync(async () => { await Detalhes.ConfirmarAsync(salvar!); });
        await Task.Delay(300);
        Assert.Equal("✓ Salvo", Capturador.Rodar(() => salvar!.Content as string));
        await conf;
        Assert.Equal("Salvar", Capturador.Rodar(() => salvar!.Content as string));
        Capturador.Rodar(() => janela!.Close());
    }

    [Fact]
    public async Task Tabela_sombra_ao_rolar_seta_gira_e_menu_cresce()
    {
        Window? janela = null;
        DataGrid? grade = null;
        var itens = Enumerable.Range(1, 60).Select(i => new Linha("Produto " + i, i)).ToList();
        Capturador.Rodar(() =>
        {
            grade = new DataGrid { ItemsSource = itens, Height = 300, AutoGenerateColumns = true, CanUserSortColumns = true };
            Detalhes.LigarTabela(grade);
            janela = new Window { Width = 500, Height = 400, Left = -20000, Top = 0, ShowActivated = false, ShowInTaskbar = false, Content = grade };
            janela.Show();
        });
        if (!Capturador.Rodar(() => GerenciadorDeDesempenho.AnimacoesAtivas)) { Capturador.Rodar(() => janela!.Close()); return; }
        await Task.Delay(150);

        Assert.True(Capturador.Rodar(() => Detalhes.SombraNoCabecalho(grade!, true)));
        Assert.False(Capturador.Rodar(() => Detalhes.SombraNoCabecalho(grade!, false)));

        // Ordenar: a seta da coluna gira (precisa achar a setinha no modelo do cabeçalho).
        var nomes = Capturador.Rodar(() =>
        {
            var col = grade!.Columns[0];
            col.SortDirection = System.ComponentModel.ListSortDirection.Ascending;
            grade.UpdateLayout();
            var cab = Detalhes.Descendentes<System.Windows.Controls.Primitives.DataGridColumnHeader>(grade).First(h => h.Column == col);
            return string.Join(",", Detalhes.Descendentes<FrameworkElement>(cab).Select(f => f.GetType().Name + ":" + f.Name + ":" + f.IsVisible));
        });
        Assert.True(Capturador.Rodar(() => Detalhes.GirarSeta(grade!, grade!.Columns[0])), "nomes no cabeçalho: " + nomes);

        // Menu suspenso cresce a partir do botão.
        var menu = Capturador.Rodar(() => new Border { Width = 100, Height = 50 });
        Assert.True(Capturador.Rodar(() => Detalhes.Crescer(menu)));
        Assert.True(Capturador.Rodar(() => menu.RenderTransform is System.Windows.Media.ScaleTransform));
        Capturador.Rodar(() => janela!.Close());
    }

    public sealed record Linha(string Nome, int Quantidade);

    [Fact]
    public async Task Valor_voando_na_gaveta_some_sozinho()
    {
        Window? janela = null;
        TextBlock? valor = null;
        Capturador.Rodar(() =>
        {
            valor = new TextBlock { Text = "R$ 200,00", HorizontalAlignment = HorizontalAlignment.Right };
            janela = new Window { Width = 300, Height = 200, Left = -20000, Top = 0, ShowActivated = false, ShowInTaskbar = false, Content = new Grid { Children = { valor } } };
            janela.Show();
        });
        if (!Capturador.Rodar(() => GerenciadorDeDesempenho.AnimacoesAtivas)) { Capturador.Rodar(() => janela!.Close()); return; }
        int Voos() => Capturador.Rodar(() => AdornerLayer.GetAdornerLayer(valor!)?.GetAdorners(valor!)?.Length ?? 0);
        Assert.True(Capturador.Rodar(() => Detalhes.ValorVoando(valor!, "− R$ 50,00", Movimentos.Vermelho, entrando: false)));
        Assert.Equal(1, Voos());
        await Task.Delay(1500);
        Assert.Equal(0, Voos());
        Capturador.Rodar(() => janela!.Close());
    }

    [Fact]
    public async Task Cadeado_abre_a_alca()
    {
        var cadeado = Capturador.Rodar(() => new NexusLS.App.Views.Cadeado());
        Capturador.Rodar(() => cadeado.Abrir());
        await Task.Delay(450);
        Assert.Equal(-4, Capturador.Rodar(() => cadeado.Alca), 1);
    }
}
