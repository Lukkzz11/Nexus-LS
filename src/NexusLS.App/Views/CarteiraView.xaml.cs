using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class CarteiraView : UserControl
{
    public CarteiraView() => InitializeComponent();

    private CarteiraViewModel? Vm => DataContext as CarteiraViewModel;
    private Window? Janela => Window.GetWindow(this);

    private async void Entrada_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.MovimentoAsync(Janela, v, "entrada"); }
    private async void Saida_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.MovimentoAsync(Janela, v, "saida"); }
    private async void Transferir_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.MovimentoAsync(Janela, v, "transferir"); }
    private async void Retirada_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.MovimentoAsync(Janela, v, "retirada"); }
    private async void Salario_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.MovimentoAsync(Janela, v, "salario"); }
    private async void NovoCartao_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.NovoCartaoOuContaAsync(Janela, v); }
    private async void NovaFixa_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.FixaAsync(Janela, v); }
    private async void MetaLoja_Click(object s, RoutedEventArgs e) { if (Vm is { } v) await CarteiraDialogos.MetaAsync(Janela, v, "Loja", "Meta da loja"); }
    private async void MetaVendedor_Click(object s, RoutedEventArgs e) { if (Vm is { } v && s is FrameworkElement { Tag: string nome }) await CarteiraDialogos.MetaAsync(Janela, v, nome, $"Meta de {nome}"); }
    private async void RemoverFixa_Click(object s, RoutedEventArgs e) { if (Vm is { } v && s is FrameworkElement { Tag: int id }) await v.RemoverFixaAsync(id); }

    private static int? IdDoCartao(object s) => s is FrameworkElement { Tag: string chave } && chave.StartsWith('k') && int.TryParse(chave[1..], out var id) ? id : null;
    private async void CompraCartao_Click(object s, RoutedEventArgs e) { if (Vm is { } v && IdDoCartao(s) is int id) await CarteiraDialogos.CompraNoCartaoAsync(Janela, v, id); }
    private async void PagarFatura_Click(object s, RoutedEventArgs e) { if (Vm is { } v && IdDoCartao(s) is int id) await CarteiraDialogos.PagarFaturaAsync(Janela, v, id); }
}
