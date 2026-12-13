using NexusLS.Core.Diagnostico;
using System.Diagnostics;
using System.IO;
using System.Windows;
using NexusLS.Core.Atualizacao;

namespace NexusLS.Atualizador;

/// <summary>
/// O próprio Atualizador também se atualiza: compara com o atualizador.exe do release, baixa conferindo o SHA-256,
/// troca o seu executável e reabre. Qualquer falha (sem internet, arquivo inválido) é ignorada: nunca atrapalha o uso.
/// </summary>
public partial class MainWindow
{
    private const string NomeExeAtualizador = "atualizador.exe";

    private async Task AutoAtualizarAtualizadorAsync()
    {
        try
        {
            var meuExe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(meuExe) || !File.Exists(meuExe)) return;
            if (!string.Equals(Path.GetFileName(meuExe), NomeExeAtualizador, StringComparison.OrdinalIgnoreCase)) return; // rodando via dotnet/depuração

            AtualizadorService.LimparRestos(meuExe);   // sobra da troca anterior
            AtualizadorService.LimparDownloadsAntigos(AtualizadorService.PastaPadrao());

            var minha = VersaoPrograma.TryParse((FileVersionInfo.GetVersionInfo(meuExe).ProductVersion ?? "1.0.0").Split('+')[0], out var v) ? v : default;
            var fonte = new FonteGitHub(HttpCompartilhado, ConfiguracaoAtualizacao.Repositorio(), NomeExeAtualizador, NomeExeAtualizador + ".sha256");
            var servico = new AtualizadorService(fonte, AtualizadorService.PastaPadrao(), minha);
            var res = await servico.VerificarAsync(meuExe).ConfigureAwait(false);
            if (res.Estado != EstadoVerificacao.Disponivel || res.Nova is null) return;

            var novo = await servico.BaixarAsync(res.Nova, null, "atualizador", CancellationToken.None).ConfigureAwait(false);
            AtualizadorService.TrocarExecutavel(meuExe, novo);

            await Dispatcher.InvokeAsync(() =>
            {
                // Sem janela que trava no meio: o Hub novo abre e o antigo sai em seguida. A vez de "um Hub só" é
                // liberada ANTES de abrir o novo, assim ele não precisa "chamar" este (o que fazia a janela aparecer de novo).
                App.LiberarInstancia();
                Process.Start(new ProcessStartInfo(meuExe) { UseShellExecute = true });
                SairDeVez();
            });
        }
        catch (Exception erro)
        {
            // Sem internet ou arquivo recusado: o atualizador atual continua funcionando normalmente.
            RegistroDeLog.Falha("atualizar o próprio Hub", erro);
        }
    }
}
