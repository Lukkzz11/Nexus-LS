using System.IO;
using System.Windows;
using NexusLS.App.ViewModels;
using NexusLS.App.Views;
using NexusLS.Core.Pagamentos;
using NexusLS.Core.Seguranca;
using NexusLS.Core.Services;
using NexusLS.Core.Sincronizacao.Firebase;
using NexusLS.Tests.Infra;
using Xunit;

namespace NexusLS.App.Tests;

public sealed class CapturaConfig814Novo : IDisposable
{
    private sealed class ProtetorFalso : IProtetorSegredo
    {
        public string Proteger(string t) => t;
        public string? Desproteger(string t) => t;
    }
    private readonly BancoDeTeste _banco = new();
    private readonly string _pastaTmp = Path.Combine(Path.GetTempPath(), "cfg-814-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _banco.Dispose();
        if (Directory.Exists(_pastaTmp)) Directory.Delete(_pastaTmp, true);
    }

    private static string? Saida()
    {
        var dir = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(dir)) return null;
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void Gera_configuracoes_814_fiscal_seguranca()
    {
        var saida = Saida();
        if (saida is null) return;

        Directory.CreateDirectory(_pastaTmp);
        var config = new ConfiguracaoService(_banco.Fabrica);
        var cupons = new CupomService(_banco.Fabrica, config, new ImpressoraDeMentira());
        var vm = new ConfiguracoesViewModel(config, cupons);

        var segStore = new ConfiguracaoSegurancaStore(Path.Combine(_pastaTmp, "seg.json"));
        vm.UsarSeguranca(segStore);
        vm.UsarFiscal();

        void Capturar(string sufixo)
        {
            foreach (var p in new[] { "seguranca", "fiscal" })
            {
                Capturador.Desenhar(() =>
                {
                    var v = new ConfiguracoesView { DataContext = vm };
                    v.Ir(p);
                    return v;
                }, Path.Combine(saida, $"cfg-814-{p}-{sufixo}.png"), 1440, 860);
            }
        }

        Capturar("claro");
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { Capturar("escuro"); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
    }

    [Fact]
    public void Gera_configuracoes_814_pagamentos()
    {
        var saida = Saida();
        if (saida is null) return;

        Directory.CreateDirectory(_pastaTmp);
        var store = new ConfiguracaoPagamentosStore(Path.Combine(_pastaTmp, "pag.json"), new ProtetorFalso());
        var repo = new RepositorioPixSqlite(_banco.Fabrica);
        var pix = new ServicoPix(Array.Empty<IGatewayPix>(), repo);

        void CapturarJanela(string nome)
        {
            Capturador.Desenhar(() =>
            {
                var w = new ConfiguracaoPagamentosWindow(store, repo, pix);
                var conteudo = (FrameworkElement)w.Content;
                w.Content = null;
                return conteudo;
            }, Path.Combine(saida, nome), 660, 740);
        }

        CapturarJanela("cfg-814-pagamentos-claro.png");
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { CapturarJanela("cfg-814-pagamentos-escuro.png"); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
    }
}
