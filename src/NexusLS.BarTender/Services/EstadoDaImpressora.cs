namespace NexusLS.BarTender.Services;

/// <summary>Pergunta ao Windows se a impressora escolhida está desligada ou sem conexão (para avisar antes de imprimir).</summary>
public static class EstadoDaImpressora
{
    /// <summary>
    /// Verdadeiro quando o Windows diz que a fila está offline, sem papel, com porta com problema ou desligada.
    /// Qualquer falha ao consultar vale como "não sei" (falso): nunca bloqueia a impressão.
    /// </summary>
    public static bool EstaDesligada(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome == ImpressaoService.ImpressoraPadraoDoWindows) return false;
        try
        {
            var fila = ImpressaoService.LocalizarFila(nome);
            fila.Refresh();
            return fila.IsOffline || fila.IsNotAvailable || !NexusLS.Core.Impressao.PortaUsb.Conectada(fila.QueuePort?.Name);
        }
        catch (Exception) { return false; }
    }
}
