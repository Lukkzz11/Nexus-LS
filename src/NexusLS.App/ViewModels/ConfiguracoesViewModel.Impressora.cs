using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NexusLS.App.Impressao;
using NexusLS.Core.Etiquetas;

namespace NexusLS.App.ViewModels;

/// <summary>Página "Impressora": escolher, ver se está pronta e testar.</summary>
public partial class ConfiguracoesViewModel
{
    [ObservableProperty] private string _situacaoImpressoraTexto = "";
    [ObservableProperty] private bool _impressoraComAlerta;

    partial void OnImpressoraSelecionadaChanged(string value) => VerificarImpressora();

    [RelayCommand]
    private void VerificarImpressora()
    {
        if (string.IsNullOrWhiteSpace(ImpressoraSelecionada)) return;
        if (ImpressoraSelecionada == NexusLS.Core.Models.ConfiguracaoLoja.SemImpressora)
        {
            ImpressoraComAlerta = false;
            SituacaoImpressoraTexto = "Nenhum comprovante será impresso (nem ao finalizar a venda, nem ao reimprimir). O PDF do cupom continua sendo guardado, se estiver ligado. Salve para valer.";
            return;
        }
        var s = ImpressoraWindows.Consultar(ImpressoraSelecionada);

        if (ImpressoraVirtual.EhVirtual(s.Nome))
        {
            ImpressoraComAlerta = true;
            SituacaoImpressoraTexto = $"\"{s.Nome}\" não imprime no papel: ela só gera arquivo (PDF). Escolha a impressora de cupom na lista e salve.";
        }
        else if (s.Problema is not null)
        {
            ImpressoraComAlerta = true;
            SituacaoImpressoraTexto = $"A impressora {(s.Nome is null ? "escolhida" : $"\"{s.Nome}\"")} {s.Problema}.";
        }
        else
        {
            ImpressoraComAlerta = false;
            SituacaoImpressoraTexto = $"\"{s.Nome}\" está pronta." +
                (s.TrabalhosNaFila > 0 ? $" Há {s.TrabalhosNaFila} impressão(ões) esperando na fila." : "");
        }
    }

    /// <summary>Relê as impressoras do Windows (para quando acabou de ligar ou instalar uma).</summary>
    [RelayCommand]
    private void ProcurarImpressoras()
    {
        var atual = ImpressoraSelecionada;
        var nomes = ImpressoraWindows.ListarImpressoras();

        // Tira e põe só o que mudou: limpar a lista inteira apagaria a escolha na caixa.
        foreach (var sumiu in Impressoras.Where(n => n != NexusLS.Core.Models.ConfiguracaoLoja.SemImpressora && n != ImpressoraWindows.ImpressoraPadrao && n != atual && !nomes.Contains(n)).ToList())
            Impressoras.Remove(sumiu);
        foreach (var nova in nomes.Where(n => !Impressoras.Contains(n)).ToList())
            Impressoras.Add(nova);

        VerificarImpressora();
        MostrarSucesso($"{nomes.Count} impressora(s) encontrada(s) no Windows.");
    }

    /// <summary>A instalação (cabo, rede, Bluetooth) é feita na tela de impressoras do próprio Windows.</summary>
    [RelayCommand]
    private Task ConectarImpressoraAsync() => ExecutarAsync(() =>
    {
        Process.Start(new ProcessStartInfo("ms-settings:printers") { UseShellExecute = true });
        MostrarSucesso("Adicione a impressora no Windows e depois clique em Procurar impressoras.");
        return Task.CompletedTask;
    });
}
