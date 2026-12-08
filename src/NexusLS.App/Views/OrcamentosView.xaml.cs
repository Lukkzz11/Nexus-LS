using System.Windows.Controls;
using System.Windows.Input;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class OrcamentosView : UserControl
{
    public OrcamentosView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is OrcamentosViewModel antigo) antigo.VirouPedido -= AoVirarPedido;
            if (e.NewValue is OrcamentosViewModel vm) vm.VirouPedido += AoVirarPedido;
        };
    }

    private void AoVirarPedido() => NexusLS.App.Aparencia.Movimentos.Trocar(CartaoDetalhe);

    private void AoDarDoisCliques(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is OrcamentosViewModel vm) vm.AdicionarProdutoCommand.Execute(null);
    }

    /// <summary>Setas para cima e para baixo andam pelas sugestões sem sair do campo (como a lista da web).</summary>
    private void CampoProduto_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not OrcamentosViewModel vm || vm.Resultados.Count == 0) return;
        if (e.Key is not (Key.Down or Key.Up)) return;
        var i = vm.ResultadoSelecionado is null ? -1 : vm.Resultados.IndexOf(vm.ResultadoSelecionado);
        i = Math.Clamp(i + (e.Key == Key.Down ? 1 : -1), 0, vm.Resultados.Count - 1);
        vm.ResultadoSelecionado = vm.Resultados[i];
        Sugestoes.ScrollIntoView(vm.ResultadoSelecionado);
        e.Handled = true;
    }
}
