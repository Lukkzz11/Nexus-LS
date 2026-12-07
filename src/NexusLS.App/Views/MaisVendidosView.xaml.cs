using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class MaisVendidosView : UserControl
{
    public MaisVendidosView()
    {
        InitializeComponent();
        Rolagem.SizeChanged += (_, _) => Arranjar();
        Loaded += (_, _) =>
        {
            if (DataContext is MaisVendidosViewModel vm) vm.EscolherArquivoParaSalvar = SalvarComo;
        };
    }

    /// <summary>Largura da área abaixo da qual as roscas descem para baixo do ranking (a web faz isso abaixo de 1250 px).</summary>
    private const double LarguraLado = 1000;
    private bool? _ladoAplicado;

    /// <summary>Só arranjo visual: roscas na coluna de 400 px à direita (larga) ou embaixo do ranking (estreita).</summary>
    private void Arranjar()
    {
        if (Rolagem.ActualWidth <= 0) return;
        var lado = Rolagem.ActualWidth >= LarguraLado;
        if (_ladoAplicado == lado) return;
        _ladoAplicado = lado;
        ColEspaco.Width = new GridLength(lado ? 16 : 0);
        ColRoscas.Width = lado ? new GridLength(400) : new GridLength(0);
        Grid.SetRow(Roscas, lado ? 0 : 1);
        Grid.SetColumn(Roscas, lado ? 2 : 0);
        Grid.SetColumnSpan(Roscas, lado ? 1 : 3);
        Roscas.Margin = lado ? new Thickness(0) : new Thickness(0, 16, 0, 0);
    }

    /// <summary>A caixa "Salvar como" do Windows. Devolve o caminho escolhido ou nulo se cancelou.</summary>
    private string? SalvarComo(string nomeSugerido)
    {
        var dialogo = new Microsoft.Win32.SaveFileDialog
        {
            FileName = nomeSugerido,
            DefaultExt = ".csv",
            Filter = "Planilha CSV (Excel)|*.csv|Relatório em PDF (padrão Nexus)|*.pdf"
        };
        return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
    }
}
