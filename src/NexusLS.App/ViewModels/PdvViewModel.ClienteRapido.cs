using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Services;

namespace NexusLS.App.ViewModels;

// Cadastro rápido de cliente dentro do painel "Cliente" do PDV de balcão (só nome e telefone).
public partial class PdvViewModel
{
    [ObservableProperty] private bool _cadastroRapidoAberto;
    [ObservableProperty] private string _rapidoNome = "";
    [ObservableProperty] private string _rapidoTelefone = "";

    [RelayCommand]
    private void AbrirCadastroRapido()
    {
        // se digitou um nome na busca, já vem preenchido
        var busca = (BuscaClientePainel ?? "").Trim();
        RapidoNome = busca.Any(char.IsLetter) ? busca : "";
        RapidoTelefone = busca.Length > 0 && !busca.Any(char.IsLetter) ? busca : "";
        CadastroRapidoAberto = true;
    }

    [RelayCommand]
    private void FecharCadastroRapido() => CadastroRapidoAberto = false;

    [RelayCommand]
    private async Task CadastrarClienteRapidoAsync()
    {
        if (string.IsNullOrWhiteSpace(RapidoNome)) return;
        try
        {
            var cliente = await _clientes.CadastrarAsync(new DadosCliente(RapidoNome.Trim(),
                Telefone: string.IsNullOrWhiteSpace(RapidoTelefone) ? null : RapidoTelefone.Trim()));
            CadastroRapidoAberto = false;
            RapidoNome = "";
            RapidoTelefone = "";
            UsarCliente(cliente);
        }
        catch (Exception ex)
        {
            MostrarErro("Não deu para cadastrar: " + ex.Message);
        }
    }
}
