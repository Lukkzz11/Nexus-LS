using System.IO;
using NexusLS.App.ViewModels;
using NexusLS.Core.Seguranca;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>Só gera os PNGs quando NEXUSLS_PRINTS está definido (conferência visual das páginas novas de Configurações).</summary>
[Collection("Sessao")]
public sealed class CapturaPaginasNovas : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly string _arquivo = Path.Combine(Path.GetTempPath(), "nexus_capnovas_" + Guid.NewGuid().ToString("N") + ".json");

    public void Dispose()
    {
        NexusLS.App.Seguranca.Alcada.Config = () => new();
        _banco.Dispose();
        try { File.Delete(_arquivo); } catch (IOException) { }
    }

    [Fact]
    public async Task Gera_as_paginas_novas()
    {
        var saida = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(saida)) return;
        Directory.CreateDirectory(saida);

        var config = new ConfiguracaoService(_banco.Fabrica);
        await config.SalvarAsync(new DadosLoja("Casa Nexus", "11.222.333/0001-81", "Rua das Flores, 123", "(11) 3333-4444", "Volte sempre."));
        ConfiguracoesViewModel? vm = null;
        Capturador.Rodar(() =>
        {
            vm = new ConfiguracoesViewModel(config, new CupomService(_banco.Fabrica, config, new ImpressoraDeMentira()));
            vm.UsarSeguranca(new ConfiguracaoSegurancaStore(_arquivo));
            vm.UsarNotificacoes(); vm.UsarComunicacao(); vm.UsarFiscal(); vm.UsarResumoCelular(new InicioService(_banco.Fabrica));
            vm.UsarIntegracoes(new PacoteContador(_banco.Fabrica), () => new[] { ("Google Drive", "Conectado"), ("Firebase", "Não configurado") });
        });
        for (var i = 0; i < 300 && vm!.NomeLoja != "Casa Nexus"; i++) await Task.Delay(10);
        vm!.AtualizarChecklistFiscal();

        vm.Aparencia.Instagram = "@casanexus"; vm.Aparencia.Horario = "Seg a Sáb, 9h às 18h";
        vm.Aparencia.NomeTamanho = 2; vm.Aparencia.Separador = 1; vm.Aparencia.CodigoLegenda = "Troca nº {codigo}";
        vm.Aparencia.Rotulos.First(r => r.Chave == "subtotal").Valor = "Soma:";
        vm.Aparencia.LinhasLivres = "Trocas até 30 dias";
        vm.Documentos.First(d => d.Chave == "troca").Rotulos.First(r => r.Chave == "devolvido").Valor = "VOLTOU:";
        foreach (var (chave, alto) in new[] { ("loja", 1000), ("impressora", 1000) })
            Capturador.SalvarConfiguracoesPagina(vm, chave, Path.Combine(saida, $"cfg-{chave}.png"), 1400, alto);
        foreach (var (doc, escala) in new[] { ("venda", 0.75), ("vale", 0.75) })
        {
            vm.DocumentoSelecionado = vm.Documentos.First(d => d.Chave == doc);
            if (doc == "vale") vm.ItensMostrarDoc.First(i => i.Chave == "cnpj").Marcado = true;
            Capturador.SalvarConfiguracoesPagina(vm, "documentos", Path.Combine(saida, $"cfg-doc-{doc}-{escala}.png"), 1500, 1000, escala);
        }
    }
}
