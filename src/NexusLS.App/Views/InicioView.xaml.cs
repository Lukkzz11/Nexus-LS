using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace NexusLS.App.Views;

/// <summary>
/// Só arranjo visual (nenhuma regra), igual à web aprovada: na tela larga o painel de hoje tem 3 colunas (total,
/// últimos 7 dias e o caixa) e os 8 atalhos ficam numa linha, com o ícone redondo em cima. Na tela estreita
/// (como a web abaixo de 1500 px) o caixa vira uma faixa embaixo do painel e os atalhos ficam 4 por linha, com o ícone ao lado.
/// </summary>
public partial class InicioView : UserControl
{
    /// <summary>Largura da área da tela a partir da qual vale o arranjo largo (1500 px da web menos o menu).</summary>
    private const double LarguraTelaLarga = 1240;

    /// <summary>Largura mínima de um atalho largo (ícone + nome + dica sem cortar).</summary>
    private const double LarguraAtalhoLargo = 200;
    private const double LarguraAtalhoCompacto = 112;

    private UniformGrid? _gradeAtalhos;
    private bool? _largaAplicada;

    public InicioView()
    {
        InitializeComponent();
        Rolagem.SizeChanged += (_, _) => Arranjar();
        Atalhos.ItemContainerGenerator.ItemsChanged += (_, _) => AjustarAtalhos();
    }

    private void GradeAtalhos_Loaded(object sender, RoutedEventArgs e)
    {
        _gradeAtalhos = (UniformGrid)sender;
        AjustarAtalhos();
    }

    private bool TelaLarga => Rolagem.ActualWidth >= LarguraTelaLarga;

    private void Arranjar()
    {
        if (Rolagem.ActualWidth <= 0) return;
        ArranjarPainelDeHoje(TelaLarga);
        AjustarAtalhos();
    }

    /// <summary>Caixa na terceira coluna (larga) ou numa faixa de baixo, com os botões lado a lado (estreita).</summary>
    private void ArranjarPainelDeHoje(bool larga)
    {
        if (_largaAplicada == larga) return;
        _largaAplicada = larga;

        ColTotal.Width = new GridLength(larga ? 1.1 : 1, GridUnitType.Star);
        ColSemana.Width = new GridLength(larga ? 1.4 : 1.2, GridUnitType.Star);
        ColCaixa.Width = larga ? new GridLength(0.8, GridUnitType.Star) : new GridLength(0);

        Grid.SetRow(BlocoCaixa, larga ? 0 : 1);
        Grid.SetColumn(BlocoCaixa, larga ? 2 : 0);
        Grid.SetColumnSpan(BlocoCaixa, larga ? 1 : 3);
        BlocoCaixa.BorderThickness = larga ? new Thickness(1, 0, 0, 0) : new Thickness(0, 1, 0, 0);
        BlocoCaixa.Padding = larga ? new Thickness(22, 20, 22, 20) : new Thickness(22, 12, 22, 12);

        // Larga: rótulo em cima, situação, botões empilhados embaixo. Estreita: tudo numa linha.
        DockPanel.SetDock(CaixaRotulo, larga ? Dock.Top : Dock.Left);
        CaixaRotulo.Margin = larga ? new Thickness(0, 0, 0, 10) : new Thickness(0, 0, 16, 0);
        CaixaRotulo.VerticalAlignment = larga ? VerticalAlignment.Top : VerticalAlignment.Center;
        DockPanel.SetDock(CaixaBotoes, larga ? Dock.Bottom : Dock.Right);
        CaixaBotoes.Orientation = larga ? Orientation.Vertical : Orientation.Horizontal;
        CaixaBotoes.Margin = larga ? new Thickness(0, 10, 0, 0) : new Thickness(12, 0, 0, 0);
        CaixaBotoes.VerticalAlignment = larga ? VerticalAlignment.Bottom : VerticalAlignment.Center;
        BtFecharCaixa.Margin = larga ? new Thickness(0, 8, 0, 0) : new Thickness(8, 0, 0, 0);
        CaixaSituacao.Orientation = larga ? Orientation.Vertical : Orientation.Horizontal;
        CaixaSituacao.VerticalAlignment = larga ? VerticalAlignment.Top : VerticalAlignment.Center;
        CaixaDetalheTexto.Margin = larga ? new Thickness(0, 3, 0, 0) : new Thickness(10, 0, 0, 0);
        CaixaDetalheTexto.VerticalAlignment = VerticalAlignment.Center;
    }

    /// <summary>Larga: os atalhos numa linha só, verticais. Estreita: 4 por linha com o ícone ao lado; bem estreita: compactos.</summary>
    private void AjustarAtalhos()
    {
        var largura = Rolagem.ActualWidth;
        if (_gradeAtalhos is null || largura <= 0) return;
        var total = Math.Max(1, Atalhos.Items.Count);

        string chave;
        int colunas;
        if (largura >= LarguraTelaLarga)
        {
            chave = "AtalhoVertical";
            colunas = total;
        }
        else if (largura / Math.Min(total, 4) >= LarguraAtalhoLargo)
        {
            chave = "AtalhoLargo";
            colunas = Math.Min(total, 4);
        }
        else
        {
            chave = "AtalhoCompacto";
            var cabem = Math.Max(1, (int)(largura / LarguraAtalhoCompacto));
            var linhas = (int)Math.Ceiling(total / (double)Math.Min(cabem, total));
            colunas = (int)Math.Ceiling(total / (double)linhas);
        }
        var modelo = (DataTemplate)Resources[chave];
        if (!ReferenceEquals(Atalhos.ItemTemplate, modelo)) Atalhos.ItemTemplate = modelo;
        if (_gradeAtalhos.Columns != colunas) _gradeAtalhos.Columns = colunas;
    }
}
