using System.Diagnostics;
using System.IO;
using System.Windows;
using NexusLS.Core.Atualizacao;

namespace NexusLS.App;

/// <summary>Instala a atualização já baixada e conferida: troca o programa, abre o novo e fecha este.</summary>
public static class AplicadorDeAtualizacao
{
    public static Task AplicarEReiniciarAsync(string arquivoNovo)
    {
        var exe = Environment.ProcessPath
                  ?? throw new InvalidOperationException("Não foi possível descobrir onde o programa está instalado.");
        if (!string.Equals(Path.GetFileName(exe), "NexusLS.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("O programa não está rodando como NexusLS.exe (modo de desenvolvimento); a atualização automática só vale no programa instalado.");

        try
        {
            // Troca e confere o instalado com o baixado (tamanho e SHA-256); diferente, copia de novo (seção 7, passo 11).
            if (ArrumarInstalacao.TrocarEConferir(exe, arquivoNovo) == ArrumarInstalacao.Conferencia.NaoDeu)
                throw new InvalidOperationException("O programa instalado ficou diferente da atualização baixada. Feche o Nexus e atualize de novo pelo Nexus Hub.");
        }
        catch (UnauthorizedAccessException)
        {
            throw new InvalidOperationException("Sem permissão para trocar o programa nesta pasta. Instale o Nexus numa pasta sua (por exemplo em Documentos) ou execute como administrador.");
        }

        var argumento = App.EhGestao ? "--gestao" : "";
        if (App.EhGestao) App.LiberarGestao();
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exe)!
        };
        if (!string.IsNullOrEmpty(argumento)) psi.ArgumentList.Add(argumento);
        Process.Start(psi); // se falhar, sobe o erro e este programa continua aberto, sem nada perdido
        App.PrepararSaidaParaAtualizar(); // libera a vez de instância única e impede que o caixa aberto segure o fechamento
        Application.Current.Dispatcher.Invoke(() => Application.Current.Shutdown());
        return Task.CompletedTask;
    }
}
