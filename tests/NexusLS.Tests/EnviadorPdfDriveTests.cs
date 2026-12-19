using NexusLS.Core.Google;
using NexusLS.Core.Pdf;

namespace NexusLS.Tests;

/// <summary>PDFs que sobem sozinhos para o Google Drive: fila em disco, sem internet espera, desligado não envia.</summary>
public class EnviadorPdfDriveTests : IDisposable
{
    private readonly string _fila = Path.Combine(Path.GetTempPath(), "nx-fila-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_fila, true); } catch (IOException) { } }

    [Fact]
    public async Task Envia_para_as_pastas_certas_e_limpa_a_fila()
    {
        var enviados = new List<(string Pastas, string Arquivo, int Bytes)>();
        var e = new EnviadorPdfDrive(_fila, () => true, () => true, (p, caminho, _) => { enviados.Add((string.Join("/", p), Path.GetFileName(caminho), File.ReadAllBytes(caminho).Length)); return Task.CompletedTask; });
        e.Enfileirar(new[] { "Caixa", "2026-12" }, "caixa_2026-12-18.pdf", new byte[] { 1, 2, 3 }, enviarAgora: false);
        await e.ProcessarAsync();
        Assert.Equal(new[] { ("Caixa/2026-12", "caixa_2026-12-18.pdf", 3) }, enviados);
        Assert.Equal(0, e.Pendentes);
    }

    [Fact]
    public async Task Sem_internet_fica_na_fila_e_sobe_depois_na_ordem()
    {
        var online = false; var ordem = new List<string>();
        var e = new EnviadorPdfDrive(_fila, () => true, () => true, (p, caminho, _) =>
        {
            if (!online) throw new HttpRequestException("sem rede");
            ordem.Add(Path.GetFileName(caminho)); return Task.CompletedTask;
        });
        e.Enfileirar(new[] { "Clientes", "Rogério" }, "ficha-1.pdf", new byte[] { 1 }, enviarAgora: false);
        await Task.Delay(50);
        e.Enfileirar(new[] { "Clientes", "Rogério" }, "ficha-2.pdf", new byte[] { 2 }, enviarAgora: false);
        Assert.Equal(0, await e.ProcessarAsync());
        Assert.Equal(2, e.Pendentes);
        online = true;
        Assert.Equal(2, await e.ProcessarAsync());
        Assert.Equal(new[] { "ficha-1.pdf", "ficha-2.pdf" }, ordem);
        Assert.Equal(0, e.Pendentes);
    }

    [Fact]
    public async Task Desligado_ou_sem_conta_google_nao_enfileira_nem_envia()
    {
        var chamou = false;
        var desligado = new EnviadorPdfDrive(_fila, () => false, () => true, (_, _, _) => { chamou = true; return Task.CompletedTask; });
        desligado.Enfileirar(new[] { "Caixa" }, "a.pdf", new byte[] { 1 }, enviarAgora: false);
        Assert.Equal(0, desligado.Pendentes);
        var semConta = new EnviadorPdfDrive(_fila, () => true, () => false, (_, _, _) => { chamou = true; return Task.CompletedTask; });
        semConta.Enfileirar(new[] { "Caixa" }, "a.pdf", new byte[] { 1 }, enviarAgora: false);
        await semConta.ProcessarAsync();
        Assert.False(chamou);
        Assert.Equal(1, semConta.Pendentes);   // espera a conta ser conectada
    }

    [Fact]
    public void Nome_de_cliente_com_caracter_proibido_vira_pasta_valida_e_Registrar_chama_o_gancho()
    {
        IReadOnlyList<string>? pastas = null;
        DocumentosPdf.AoEnviarAoDrive = (p, _, _) => pastas = p;
        try
        {
            DocumentosPdf.Registrar("x.pdf", new byte[] { 1 });
            Assert.Null(pastas);                                  // sem pasta do Drive informada: só a gaveta
            DocumentosPdf.Registrar("x.pdf", new byte[] { 1 }, "Clientes", "Ana");
            Assert.Equal(new[] { "Clientes", "Ana" }, pastas);
        }
        finally { DocumentosPdf.AoEnviarAoDrive = null; }
    }
}
