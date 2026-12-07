using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class CapturaFornecedoresNovo : IDisposable
{
    private readonly BancoDeTeste _banco = new();

    public void Dispose() => _banco.Dispose();

    private static string? Saida()
    {
        var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(dir)) return null;
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static async Task AteAsync(Func<bool> condicao)
    {
        for (var i = 0; i < 60 && !condicao(); i++) await Task.Delay(50);
    }

    [Fact]
    public async Task Gera_fornecedores()
    {
        var saida = Saida();
        if (saida is null) return;

        var hoje = new DateTime(2026, 12, 7, 10, 0, 0);
        var fornecedores = new FornecedorService(_banco.Fabrica, () => hoje);
        var produtos = new ProdutoService(_banco.Fabrica);
        var compras = new CompraService(_banco.Fabrica, () => hoje);

        var malhas = await fornecedores.CadastrarAsync(new DadosFornecedor("Malhas Sul", "98.765.432/0001-10", "(47) 3333-1000", "vendas@malhassul.com"));
        var textil = await fornecedores.CadastrarAsync(new DadosFornecedor("Têxtil Praia", "11.222.333/0001-44", "(13) 3222-8000", null));
        await fornecedores.CadastrarAsync(new DadosFornecedor("Armarinho Central", null, "(13) 3219-5050", null));

        var prod = await produtos.CadastrarAsync(new DadosProduto("Camiseta Surf Azul", null, 8990, 3000, 2), 20);
        await compras.RegistrarAsync(new DadosCompra(new[] { new ItemCompraDados(prod.Id, 50, 4300) }, malhas.Id, "NF 4412"));
        await compras.RegistrarAsync(new DadosCompra(new[] { new ItemCompraDados(prod.Id, 30, 3200) }, textil.Id, "NF 1208"));

        FornecedoresViewModel? vm = null;
        Capturador.Rodar(() => vm = new FornecedoresViewModel(fornecedores, compras));
        await AteAsync(() => vm!.Linhas.Count == 3);

        FornecedoresView Tela() => new() { DataContext = vm };

        Capturador.Desenhar(Tela, Path.Combine(saida, "fornecedores-lista.png"), 1500, 820);

        Capturador.Rodar(() => vm!.AbrirNovoCommand.Execute(null));
        Capturador.Desenhar(Tela, Path.Combine(saida, "fornecedores-modal-novo.png"), 1500, 820);

        Capturador.Rodar(() => vm!.AbrirEditarCommand.Execute(vm.Linhas.First(l => l.Nome == "Malhas Sul")));
        Capturador.Desenhar(Tela, Path.Combine(saida, "fornecedores-modal-editar.png"), 1500, 820);

        Capturador.Rodar(() =>
        {
            vm!.FecharModalCommand.Execute(null);
            NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true);
        });
        try
        {
            Capturador.Desenhar(Tela, Path.Combine(saida, "fornecedores-escuro.png"), 1500, 820);
        }
        finally
        {
            Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false));
        }
    }
}
