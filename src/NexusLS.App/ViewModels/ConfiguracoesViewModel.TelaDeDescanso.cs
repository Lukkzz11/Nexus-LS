using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.Core.Vitrine;

namespace NexusLS.App.ViewModels;

/// <summary>
/// Configurações › Vendas › Tela de descanso (seção 8.2, nº 4 do VISUAL_NOVO): ligar/desligar, quantos minutos sem venda
/// até a tela do cliente virar vitrine e os avisos da faixa (um por linha). Fica neste computador.
/// </summary>
public partial class ConfiguracoesViewModel
{
    private ConfiguracaoTelaDeDescansoStore? _descanso;

    [ObservableProperty] private bool _descansoLigado = true;
    [ObservableProperty] private string _descansoMinutos = ConfiguracaoTelaDeDescanso.MinutosPadrao.ToString();
    [ObservableProperty] private string _descansoAvisos = ConfiguracaoTelaDeDescanso.AvisosPadrao;
    [ObservableProperty] private string _mensagemDescanso = "";
    [ObservableProperty] private bool _mensagemDescansoEhErro;

    public bool TemTelaDeDescanso => _descanso is not null;

    public void UsarTelaDeDescanso(ConfiguracaoTelaDeDescansoStore store)
    {
        _descanso = store;
        var c = store.Ler();
        DescansoLigado = c.Ligada;
        DescansoMinutos = c.MinutosValidos.ToString();
        DescansoAvisos = string.Join(Environment.NewLine, c.ListaDeAvisos());
        OnPropertyChanged(nameof(TemTelaDeDescanso));
    }

    [RelayCommand]
    private void SalvarTelaDeDescanso()
    {
        if (_descanso is null) return;
        if (!int.TryParse(DescansoMinutos.Trim(), out var minutos) || minutos < 1 || minutos > ConfiguracaoTelaDeDescanso.MinutosMaximo)
        {
            MensagemDescanso = $"Informe de 1 a {ConfiguracaoTelaDeDescanso.MinutosMaximo} minutos.";
            MensagemDescansoEhErro = true;
            return;
        }
        var avisos = string.Join("\n", (DescansoAvisos ?? "").Replace("\r", "").Split('\n')
            .Select(l => l.Trim()).Where(l => l.Length > 0));
        try
        {
            _descanso.Salvar(new ConfiguracaoTelaDeDescanso(DescansoLigado, minutos, avisos.Length > 0 ? avisos : null));
            MensagemDescanso = DescansoLigado
                ? $"Salvo. Depois de {minutos} min sem venda, a tela do cliente vira vitrine."
                : "Salvo. A tela de descanso está desligada.";
            MensagemDescansoEhErro = false;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            MensagemDescanso = "Não deu para salvar: " + ex.Message;
            MensagemDescansoEhErro = true;
        }
    }
}
