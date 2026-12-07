using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace NexusLS.App.Views;

/// <summary>
/// Só arranjo visual (nenhuma regra): a página rola de cima a baixo (visual novo), e os atalhos ganham tantas
/// colunas quantas couberem, em linhas equilibradas; em tela estreita viram ladrilhos compactos (ícone em cima do nome).
/// </summary>
public partial class InicioView : UserControl
{
    /// <summary>Largura mínima de um atalho largo (ícone + nome + dica sem cortar) e de um compacto.</summary>
    private const double LarguraAtalhoLargo = 200;
    private const double LarguraAtalhoCompacto = 112;

    /// <summary>Largura mínima de um cartão do Consultor.</summary>
    private const double LarguraCartaoConsultor = 300;

    private UniformGrid? _gradeAtalhos;
    private UniformGrid? _gradeConsultor;

    public InicioView()
    {
        InitializeComponent();
        Rolagem.SizeChanged += (_, _) => Arranjar();
        PainelConsultor.SizeChanged += (_, _) => Arranjar();
        Atalhos.ItemContainerGenerator.ItemsChanged += (_, _) => AjustarAtalhos();
        Cartoes.ItemContainerGenerator.ItemsChanged += (_, _) => AjustarConsultor();
    }

    private void GradeAtalhos_Loaded(object sender, RoutedEventArgs e)
    {
        _gradeAtalhos = (UniformGrid)sender;
        AjustarAtalhos();
    }

    private void GradeConsultor_Loaded(object sender, RoutedEventArgs e)
    {
        _gradeConsultor = (UniformGrid)sender;
        AjustarConsultor();
    }

    private void Arranjar()
    {
        if (Rolagem.ActualWidth <= 0) return;
        AjustarConsultor();
        AjustarAtalhos();
    }

    /// <summary>Tantas colunas de cartões quantas couberem (no máximo uma por cartão).</summary>
    private void AjustarConsultor()
    {
        var largura = PainelConsultor.ActualWidth;
        if (_gradeConsultor is null || largura <= 0) return;
        var total = Math.Max(1, Cartoes.Items.Count);
        var cabem = Math.Max(1, (int)(largura / LarguraCartaoConsultor));
        var linhas = (int)Math.Ceiling(total / (double)Math.Min(cabem, total));
        var colunas = (int)Math.Ceiling(total / (double)linhas);
        if (_gradeConsultor.Columns != colunas) _gradeConsultor.Columns = colunas;
    }

    /// <summary>Uma linha só sempre que couber; se não couber, linhas com o mesmo número de atalhos.</summary>
    private void AjustarAtalhos()
    {
        var largura = Rolagem.ActualWidth;
        if (_gradeAtalhos is null || largura <= 0) return;
        var total = Math.Max(1, Atalhos.Items.Count);
        // Atalho largo (com a dica) sempre que couberem 4 por linha, como na web: 8 atalhos viram 2 linhas de 4.
        var largo = largura / Math.Min(total, 4) >= LarguraAtalhoLargo;
        var modelo = (DataTemplate)Resources[largo ? "AtalhoLargo" : "AtalhoCompacto"];
        if (!ReferenceEquals(Atalhos.ItemTemplate, modelo)) Atalhos.ItemTemplate = modelo;

        var cabem = Math.Max(1, (int)(largura / (largo ? LarguraAtalhoLargo : LarguraAtalhoCompacto)));
        var linhas = (int)Math.Ceiling(total / (double)Math.Min(cabem, total));
        _gradeAtalhos.Columns = (int)Math.Ceiling(total / (double)linhas);
    }
}
