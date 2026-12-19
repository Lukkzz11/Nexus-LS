using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Views;

/// <summary>Janela do funcionário (novo ou editar): foto no topo e abas Dados, Acesso, Pagamento e Arquivos.</summary>
public partial class FuncionarioFormWindow : Window
{
    private readonly FuncionariosViewModel _vm;

    public FuncionarioFormWindow(FuncionariosViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;

        // O PasswordBox não aceita binding (de propósito, por segurança): o PIN passa para o ViewModel por aqui,
        // e as caixas se esvaziam quando o ViewModel zera os PINs (depois de salvar).
        Ligar(CaixaPin, CaixaPinConfirmacao);
        Ligar(CaixaPinPrimeiro, CaixaPinPrimeiroConfirmacao);
        vm.PropertyChanged += AoMudar;
        vm.PedirFecharFormulario += FecharAoSalvar;
        vm.PedirEscanear += Escanear;
        vm.EscolherArquivosParaAnexar = () =>
        {
            var dialogo = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Escolha os arquivos do funcionário" };
            return dialogo.ShowDialog(this) == true ? dialogo.FileNames : null;
        };
        vm.AbrirArquivoExterno = caminho =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(caminho) { UseShellExecute = true }); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            { CaixaDeMensagem.Mostrar(this, "O Windows não achou um programa para abrir este arquivo.", "Abrir arquivo", MessageBoxButton.OK, MessageBoxImage.Information); }
        };
        Closed += (_, _) =>
        {
            vm.PropertyChanged -= AoMudar;
            vm.PedirFecharFormulario -= FecharAoSalvar;
            vm.PedirEscanear -= Escanear;
            vm.EscolherArquivosParaAnexar = () => null;
            vm.AbrirArquivoExterno = _ => { };
        };
        Loaded += (_, _) => { CaixaNome.Focus(); CaixaNome.SelectAll(); };
    }

    private void Ligar(PasswordBox pin, PasswordBox confirmacao)
    {
        pin.PasswordChanged += (_, _) => { if (_vm.PinNovo != pin.Password) _vm.PinNovo = pin.Password; };
        confirmacao.PasswordChanged += (_, _) => { if (_vm.PinConfirmacao != confirmacao.Password) _vm.PinConfirmacao = confirmacao.Password; };
    }

    private void AoMudar(object? remetente, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FuncionariosViewModel.PinNovo))
            foreach (var c in new[] { CaixaPin, CaixaPinPrimeiro }) if (c.Password != _vm.PinNovo) c.Password = _vm.PinNovo;
        if (e.PropertyName == nameof(FuncionariosViewModel.PinConfirmacao))
            foreach (var c in new[] { CaixaPinConfirmacao, CaixaPinPrimeiroConfirmacao }) if (c.Password != _vm.PinConfirmacao) c.Password = _vm.PinConfirmacao;
    }

    private void FecharAoSalvar()
    {
        if (IsVisible) Close();
    }

    private async void Escanear()
    {
        var w = new EscanearCelularWindow($"Arquivo do funcionário · {_vm.Nome}") { Owner = this };
        if (w.ShowDialog() == true && w.Pdf is { Length: > 0 } pdf) await _vm.GuardarEscaneadoAsync(pdf);
    }

    private void Cancelar_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>Abre a janela como modal por cima da tela de Funcionários.</summary>
    public static void Abrir(Window? dono, FuncionariosViewModel vm)
    {
        var janela = new FuncionarioFormWindow(vm) { Owner = dono };
        janela.ShowDialog();
    }
}
