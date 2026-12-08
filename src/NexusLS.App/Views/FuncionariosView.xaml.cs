using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

public partial class FuncionariosView : UserControl
{
    public FuncionariosView()
    {
        InitializeComponent();

        // O PasswordBox não aceita binding (de propósito, por segurança): o PIN passa para o ViewModel por aqui,
        // e as caixas se esvaziam quando o ViewModel zera os PINs (depois de salvar).
        CaixaPin.PasswordChanged += (_, _) => { if (DataContext is FuncionariosViewModel vm && vm.PinNovo != CaixaPin.Password) vm.PinNovo = CaixaPin.Password; };
        CaixaPinConfirmacao.PasswordChanged += (_, _) => { if (DataContext is FuncionariosViewModel vm && vm.PinConfirmacao != CaixaPinConfirmacao.Password) vm.PinConfirmacao = CaixaPinConfirmacao.Password; };
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is INotifyPropertyChanged antigo) antigo.PropertyChanged -= AoMudar;
            if (e.NewValue is FuncionariosViewModel vm)
            {
                vm.PropertyChanged += AoMudar;
                vm.EscolherArquivoParaSalvar = nome =>
                {
                    var dialogo = new Microsoft.Win32.SaveFileDialog { FileName = nome, DefaultExt = ".csv", Filter = "Planilha CSV (Excel)|*.csv|Relatório em PDF (padrão Nexus)|*.pdf" };
                    return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
                };
                vm.ObterLoja = () => App.Servicos.Configuracao.ObterAsync();
                vm.CalcularComissoes = (de, ate) => App.Servicos.Comissoes.CalcularAsync(de, ate, App.Servicos.Seguranca.Carregar());
                vm.EscolherPdfParaSalvar = nome =>
                {
                    var dialogo = new Microsoft.Win32.SaveFileDialog { FileName = nome, DefaultExt = ".pdf", Filter = "Documento PDF|*.pdf" };
                    return dialogo.ShowDialog(Window.GetWindow(this)) == true ? dialogo.FileName : null;
                };
                vm.Avisar = (titulo, texto) => CaixaDeMensagem.Mostrar(Window.GetWindow(this), texto, titulo, MessageBoxButton.OK, MessageBoxImage.Information);
            }
        };
    }

    private void AoMudar(object? remetente, PropertyChangedEventArgs e)
    {
        if (remetente is not FuncionariosViewModel vm) return;
        if (e.PropertyName == nameof(FuncionariosViewModel.PinNovo) && CaixaPin.Password != vm.PinNovo) CaixaPin.Password = vm.PinNovo;
        if (e.PropertyName == nameof(FuncionariosViewModel.PinConfirmacao) && CaixaPinConfirmacao.Password != vm.PinConfirmacao) CaixaPinConfirmacao.Password = vm.PinConfirmacao;
    }

    private void PdfDoFuncionario_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } botao) return;
        menu.PlacementTarget = botao;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
