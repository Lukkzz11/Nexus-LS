using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using NexusLS.App.Impressao;

namespace NexusLS.App.ViewModels;

/// <summary>
/// Rodapé do menu: a impressora do cupom com uma bolinha de status (8.7). Se ela cair, a bolinha fica vermelha
/// e pulsa até voltar. Confere a cada 20 s, fora da tela (consultar a fila do Windows pode demorar).
/// </summary>
public partial class MainViewModel
{
    /// <summary>null = ainda não conferiu ou não há impressora escolhida; true = pronta; false = com problema.</summary>
    [ObservableProperty] private bool? _impressoraOk;
    [ObservableProperty] private string _impressoraTitulo = "Impressora";
    [ObservableProperty] private string _impressoraDetalhe = "Conferindo…";

    public bool ImpressoraComProblema => ImpressoraOk == false;
    partial void OnImpressoraOkChanged(bool? value) => OnPropertyChanged(nameof(ImpressoraComProblema));

    private DispatcherTimer? _timerImpressora;
    private bool _conferindoImpressora;

    private void IniciarImpressora()
    {
        if (System.Windows.Application.Current is not App) return; // nos testes não há impressora para conferir
        _timerImpressora = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _timerImpressora.Tick += async (_, _) => await ConferirImpressoraAsync();
        _timerImpressora.Start();
        _ = ConferirImpressoraAsync();
    }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    public async Task ConferirImpressoraAsync()
    {
        if (_conferindoImpressora) return;
        _conferindoImpressora = true;
        try
        {
            var config = await _servicos.Configuracao.ObterAsync();
            if (config.NaoImprimeComprovantes)
            {
                ImpressoraOk = true;
                ImpressoraTitulo = "Impressora: desligada";
                ImpressoraDetalhe = "Não imprime comprovantes (Configurações › Loja)";
                return;
            }
            var situacao = await Task.Run(() => ImpressoraWindows.Consultar(config.ImpressoraCupom));
            AplicarImpressora(situacao);
        }
        catch (Exception ex)
        {
            NexusLS.Core.Diagnostico.RegistroDeLog.Falha("conferir a impressora do rodapé", ex);
        }
        finally { _conferindoImpressora = false; }
    }

    /// <summary>Mostra a situação no rodapé (separado para os testes).</summary>
    public void AplicarImpressora(SituacaoImpressora s)
    {
        ImpressoraOk = s.Problema is null;
        ImpressoraTitulo = s.Problema is null ? "Impressora: pronta" : "Impressora: com problema";
        var nome = string.IsNullOrWhiteSpace(s.Nome) ? "A impressora do cupom" : s.Nome;
        ImpressoraDetalhe = s.Problema is null
            ? nome + (s.TrabalhosNaFila > 0 ? $" · {s.TrabalhosNaFila} na fila" : "")
            : $"{nome} {s.Problema}";
    }
}
