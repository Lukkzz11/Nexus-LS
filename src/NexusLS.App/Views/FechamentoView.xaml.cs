using System.Windows.Controls;

namespace NexusLS.App.Views;

public partial class FechamentoView : UserControl
{
    public FechamentoView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is NexusLS.App.ViewModels.FechamentoViewModel antigo) { antigo.MovimentoRegistrado -= AoMovimentar; antigo.CaixaFechado -= AoFecharOCaixa; }
            if (e.NewValue is NexusLS.App.ViewModels.FechamentoViewModel novo) { novo.MovimentoRegistrado += AoMovimentar; novo.CaixaFechado += AoFecharOCaixa; }
            if (e.NewValue is NexusLS.App.ViewModels.FechamentoViewModel vmFechamento)
                vmFechamento.Confirmar = mensagem => System.Windows.MessageBox.Show(System.Windows.Window.GetWindow(this), mensagem, "Nexus",
                    System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question) == System.Windows.MessageBoxResult.Yes;
            if (e.NewValue is NexusLS.App.ViewModels.FechamentoViewModel vm)
                vm.EscolherArquivoParaSalvar = nome =>
                {
                    var dialogo = new Microsoft.Win32.SaveFileDialog { FileName = nome, DefaultExt = ".pdf", Filter = "Documento PDF|*.pdf" };
                    return dialogo.ShowDialog(System.Windows.Window.GetWindow(this)) == true ? dialogo.FileName : null;
                };
        };
    }

    /// <summary>8.4: ao fechar o caixa, o Resumo do dia aparece em quatro telas curtas (clicar avança, Esc fecha).</summary>
    private async void AoFecharOCaixa()
    {
        if (DataContext is not NexusLS.App.ViewModels.FechamentoViewModel { MontarResumoDoDia: { } montar }) return;
        try
        {
            if (await montar() is { } resumo)
                ResumoDoDiaWindow.Abrir(System.Windows.Window.GetWindow(this), resumo, FotoDoCampeaoAsync);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Falha("resumo do dia", ex);
        }
    }

    private static async Task<System.Windows.Media.ImageSource?> FotoDoCampeaoAsync(int produtoId)
    {
        var p = await App.Servicos.Produtos.ObterAsync(produtoId);
        var caminho = App.Servicos.Fotos.CaminhoDe(p?.FotoArquivo);
        if (caminho is null || !System.IO.File.Exists(caminho)) return null;
        var b = new System.Windows.Media.Imaging.BitmapImage();
        b.BeginInit();
        b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
        b.DecodePixelWidth = 400;
        b.UriSource = new Uri(caminho);
        b.EndInit();
        b.Freeze();
        return b;
    }

    /// <summary>8.7: a gaveta abre; sangria e despesa mostram o valor saindo, reforço e entrada o valor entrando.</summary>
    private void AoMovimentar(NexusLS.Core.Models.TipoMovimentoCaixa tipo, long centavos)
    {
        IconeGaveta.Tocar();
        var sai = tipo is NexusLS.Core.Models.TipoMovimentoCaixa.Sangria or NexusLS.Core.Models.TipoMovimentoCaixa.Despesa;
        NexusLS.App.Aparencia.Detalhes.ValorVoando(ValorGaveta, (sai ? "− " : "+ ") + NexusLS.Core.Services.Dinheiro.Formatar(centavos),
            sai ? NexusLS.App.Aparencia.Movimentos.Vermelho : NexusLS.App.Aparencia.Movimentos.Verde, entrando: !sai);
    }

    /// <summary>Enter no troco abre o caixa, como o "Abrir caixa [Enter]" da web.</summary>
    private void Troco_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter || DataContext is not NexusLS.App.ViewModels.FechamentoViewModel vm) return;
        e.Handled = true;
        if (vm.AbrirCaixaCommand.CanExecute(null)) vm.AbrirCaixaCommand.Execute(null);
    }
}
