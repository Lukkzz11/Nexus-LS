using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class CapturaComprasNovo : IDisposable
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

    [Fact]
    public async Task Gera_compras()
    {
        var saida = Saida();
        if (saida is null) return;

        var hoje = new DateTime(2026, 12, 7, 10, 0, 0);
        var fornecedores = new FornecedorService(_banco.Fabrica, () => hoje);
        var produtos = new ProdutoService(_banco.Fabrica);
        var compras = new CompraService(_banco.Fabrica, () => hoje);

        var malhas = await fornecedores.CadastrarAsync(new DadosFornecedor("Malhas Sul", "98.765.432/0001-10", "(47) 3333-1000"));
        var prod = await produtos.CadastrarAsync(new DadosProduto("Camiseta Surf Azul", null, 8990, 3000, 2), 20);
        await compras.RegistrarAsync(new DadosCompra(new[] { new ItemCompraDados(prod.Id, 50, 4300) }, malhas.Id, "NF 4412"));

        ComprasViewModel? vm = null;
        Capturador.Rodar(() => vm = new ComprasViewModel(compras, produtos, fornecedores, () => hoje));
        await vm!.Carregamento;

        ComprasView Tela() => new() { DataContext = vm };
        Capturador.Desenhar(Tela, Path.Combine(saida, "compras-lista.png"), 1500, 820);

        Capturador.Rodar(() => vm!.AbrirNovaCompraCommand.Execute(null));
        Capturador.Desenhar(Tela, Path.Combine(saida, "compras-nova.png"), 1500, 820);

        Capturador.Rodar(() =>
        {
            vm!.FecharNovaCompraCommand.Execute(null);
            NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true);
        });
        try
        {
            Capturador.Desenhar(Tela, Path.Combine(saida, "compras-escuro.png"), 1500, 820);
        }
        finally
        {
            Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false));
        }
    }
}
