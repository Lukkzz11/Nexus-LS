using NexusLS.Core.Diagnostico;

namespace NexusLS.Tests;

public sealed class RegistroDeFalhaTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "nexusls-falha-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, recursive: true);
    }

    private string Tudo() => string.Concat(Directory.GetFiles(_pasta).Select(File.ReadAllText));

    private static int Vezes(string texto, string trecho) => texto.Split(trecho).Length - 1;

    [Fact]
    public void Grava_o_que_nao_deu_com_o_tipo_e_a_mensagem()
    {
        new RegistroDeLogEmArquivo(_pasta).Falha("apagar foto", new IOException("arquivo preso"));

        Assert.Contains("[AVISO]", Tudo());
        Assert.Contains("Não deu para apagar foto: IOException: arquivo preso", Tudo());
    }

    [Fact]
    public void A_mesma_falha_so_volta_depois_de_uma_hora()
    {
        var agora = new DateTime(2026, 12, 1, 10, 0, 0);
        var log = new RegistroDeLogEmArquivo(_pasta, () => agora);
        var erro = new IOException("arquivo preso");

        log.Falha("apagar foto", erro);
        agora = agora.AddMinutes(59);
        log.Falha("apagar foto", erro);
        log.Falha("apagar anexo", erro);
        Assert.Equal(1, Vezes(Tudo(), "apagar foto"));
        Assert.Equal(1, Vezes(Tudo(), "apagar anexo"));

        agora = agora.AddMinutes(2);
        log.Falha("apagar foto", erro);
        Assert.Equal(2, Vezes(Tudo(), "apagar foto"));
    }
}
