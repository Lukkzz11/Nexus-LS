using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;
using NexusLS.Core.Models;

namespace NexusLS.App.Views;

public partial class ComprovantesView : UserControl
{
    private ComprovantesViewModel? _vm;
    public ComprovantesView() => InitializeComponent();

    private Window? Janela => Window.GetWindow(this);

    private void AoCarregar(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ComprovantesViewModel vm) return;
        _vm = vm;
        vm.EscolherArquivos = () =>
        {
            var d = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Escolha os documentos" };
            return d.ShowDialog(Janela) == true ? d.FileNames : null;
        };
        vm.PedirNomeDaPasta = () => DialogoMotivo.PedirTexto(Janela, "Nova pasta", "Nome da nova pasta de comprovantes", 2, "Digite o nome da pasta.");
        vm.AbrirArquivoExterno = caminho =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(caminho) { UseShellExecute = true }); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            { CaixaDeMensagem.Mostrar(Janela, "O Windows não achou um programa para abrir este arquivo.", "Comprovantes", MessageBoxButton.OK, MessageBoxImage.Information); }
        };
        vm.PedirFicha += AbrirFicha;
        vm.PedirEscanear += Escanear;
    }

    private void AoDescarregar(object sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        _vm.PedirFicha -= AbrirFicha;
        _vm.PedirEscanear -= Escanear;
        _vm = null;
    }

    private async void Escanear(string pasta)
    {
        if (_vm is null) return;
        var w = new EscanearCelularWindow($"Comprovante · {pasta}") { Owner = Janela };
        if (w.ShowDialog() == true && w.Pdf is { Length: > 0 } pdf)
            await _vm.GuardarEscaneadoAsync(pdf, pasta);
    }

    private async void AbrirFicha(int id)
    {
        if (_vm is null) return;
        var servico = App.Servicos.Comprovantes;
        var c = await servico.LerAsync(id);
        if (c is null) return;
        var pastas = await servico.ListarPastasAsync();
        var vm = _vm;
        var ficha = new ComprovanteFichaWindow(servico, c, pastas, () => vm.AbrirPorIdAsync(id)) { Owner = Janela };
        ficha.ShowDialog();
        if (ficha.Alterou) await vm.RecarregarAsync();
    }
}
