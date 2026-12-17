using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Documentos;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class CapturaDocumentosCelular : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("nexus-docs-captura").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_pasta, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Gera_documentos_do_celular()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);

        var armazem = new ArmazemDocumentosCelular(_pasta);
        var pdf = "%PDF-1.4\n1 0 obj<<>>endobj\n%%EOF"u8.ToArray();
        armazem.Salvar("Nota do fornecedor Silva", "Nota fiscal", "Pagar até dia 20", "NOTA FISCAL 1234\nTecidos Silva Ltda\nCNPJ 12.345.678/0001-90\nTotal R$ 980,00", "Celular da loja", pdf, [], out _);
        armazem.Salvar("Comprovante Pix", "Comprovante", "", "Pix enviado\nR$ 150,00\n16/12/2026", "Celular da loja", pdf, [], out _);

        DocumentosCelularViewModel? vm = null;
        Capturador.Rodar(() =>
        {
            vm = new DocumentosCelularViewModel(armazem, _ => true);
            vm.Selecionada = vm.Linhas[0];
        });

        Capturador.Desenhar(() => new DocumentosCelularView { DataContext = vm }, Path.Combine(saida, "documentos-celular-claro.png"), 1500, 760);
    }
}
