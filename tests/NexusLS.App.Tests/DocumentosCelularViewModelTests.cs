using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.Core.Documentos;

namespace NexusLS.App.Tests;

public sealed class DocumentosCelularViewModelTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("nexus-docs-vm").FullName;
    private static readonly byte[] Pdf = "%PDF-1.4\n1 0 obj<<>>endobj\n%%EOF"u8.ToArray();

    public void Dispose()
    {
        try { Directory.Delete(_pasta, recursive: true); } catch (IOException) { }
    }

    private DocumentoDoCelular Guardar(ArmazemDocumentosCelular a, string titulo, string texto)
    {
        Assert.Null(a.Salvar(titulo, "Nota fiscal", "", texto, "Celular", Pdf, [], out var doc));
        return doc!;
    }

    [Fact]
    public void Lista_o_que_chegou_e_a_busca_acha_pelo_texto_lido()
    {
        var armazem = new ArmazemDocumentosCelular(_pasta);
        Guardar(armazem, "Nota A", "Tecidos Silva CNPJ 12.345");
        Guardar(armazem, "Nota B", "Aviamentos Souza");

        var vm = new DocumentosCelularViewModel(armazem, _ => true);
        Assert.Equal(2, vm.Linhas.Count);

        vm.Busca = "silva";
        var achada = Assert.Single(vm.Linhas);
        Assert.Equal("Nota A", achada.Titulo);

        vm.Busca = "inexistente";
        Assert.True(vm.ListaVazia);
    }

    [Fact]
    public void Salvar_muda_o_nome_e_apagar_pede_confirmacao()
    {
        var armazem = new ArmazemDocumentosCelular(_pasta);
        Guardar(armazem, "Nota A", "texto");
        var perguntas = new List<string>();
        var vm = new DocumentosCelularViewModel(armazem, p => { perguntas.Add(p); return false; });

        vm.Selecionada = vm.Linhas[0];
        vm.TituloEdit = "Nota do fornecedor Silva";
        vm.SalvarCommand.Execute(null);
        Assert.Equal("Nota do fornecedor Silva", armazem.Listar()[0].Titulo);

        vm.ExcluirCommand.Execute(null);
        Assert.Single(perguntas);
        Assert.Single(armazem.Listar()); // disse "não": continua lá

        var vm2 = new DocumentosCelularViewModel(armazem, _ => true);
        vm2.Selecionada = vm2.Linhas[0];
        vm2.ExcluirCommand.Execute(null);
        Assert.Empty(armazem.Listar());
        Assert.True(vm2.ListaVazia);
    }
}
