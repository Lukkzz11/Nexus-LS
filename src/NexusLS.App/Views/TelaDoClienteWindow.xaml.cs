using System.Collections.Specialized;
using System.Windows;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

/// <summary>
/// A tela virada para o cliente: espelha o carrinho do PDV (itens e total), sem nada que dê para clicar. Abre no segundo
/// monitor, se houver. Só mostra o que é da compra: nada de custo, cliente, dívida ou caixa.
/// </summary>
public partial class TelaDoClienteWindow : Window
{
    private static TelaDoClienteWindow? _aberta;

    public TelaDoClienteWindow(PdvViewModel pdv, string nomeDaLoja)
    {
        InitializeComponent();
        DataContext = pdv;
        Loja.Text = nomeDaLoja;

        void Rolar(object? s, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems is { Count: > 0 }) Lista.ScrollIntoView(e.NewItems[^1]);
        }
        pdv.Itens.CollectionChanged += Rolar;
        Closed += (_, _) =>
        {
            pdv.Itens.CollectionChanged -= Rolar;
            if (ReferenceEquals(_aberta, this)) _aberta = null;
        };
    }

    /// <summary>Abre, ou fecha se já estiver aberta.</summary>
    public static void Alternar(PdvViewModel pdv, string nomeDaLoja, Window? dono)
    {
        if (_aberta is not null) { _aberta.Close(); return; }

        _aberta = new TelaDoClienteWindow(pdv, nomeDaLoja) { Owner = dono };
        _aberta.ContentRendered += (s, _) =>
        {
            var janela = (Window)s!;
            var antes = (janela.Left, janela.Top);
            TelasPix.MoverParaOutroMonitor(janela);
            // Só ocupa a tela toda quando foi mesmo para o outro monitor; com um monitor só, fica numa janela comum.
            if ((janela.Left, janela.Top) != antes) janela.WindowState = WindowState.Maximized;
        };
        _aberta.Show();
        dono?.Activate();
    }
}
