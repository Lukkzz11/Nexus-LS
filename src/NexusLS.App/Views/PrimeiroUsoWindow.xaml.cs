using System.Windows;
using NexusLS.Core.Services;

namespace NexusLS.App.Views;

/// <summary>Pergunta os dados da loja na primeira vez. Só aparece com o banco vazio (ver <see cref="PrimeiroUso"/>).</summary>
public partial class PrimeiroUsoWindow : Window
{
    private readonly ConfiguracaoService _configuracao;

    public PrimeiroUsoWindow(ConfiguracaoService configuracao)
    {
        InitializeComponent();
        _configuracao = configuracao;
        Loaded += (_, _) => Nome.Focus();
    }

    private async void Salvar_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Nome.Text)) { Aviso.Text = "Informe o nome da loja."; return; }
        try
        {
            await _configuracao.SalvarAsync(new DadosLoja(Nome.Text.Trim(), Documento.Text, Endereco.Text, Telefone.Text, CidadeUf: Cidade.Text));
            DialogResult = true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Aviso.Text = ex.Message;
        }
    }
}
