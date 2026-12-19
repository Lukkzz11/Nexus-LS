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
    public void Gera_aparencia_cores_da_empresa()
    {
        var saida = Saida();
        if (saida is null) return;
        Directory.CreateDirectory(_pastaTmp);
        var config = new ConfiguracaoService(_banco.Fabrica);
        var vm = new ConfiguracoesViewModel(config, new CupomService(_banco.Fabrica, config, new ImpressoraDeMentira()));
        vm.UsarPreferencias(new PreferenciasStore(Path.Combine(_pastaTmp, "pref.json")), _ => { }, null, _pastaTmp);
        Capturador.Desenhar(() => { var v = new ConfiguracoesView { DataContext = vm }; v.Ir("aparencia"); return v; }, Path.Combine(saida, "aparencia-cores.png"), 1300, 1500);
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
            }, Path.Combine(saida, nome), 780, 700);
        }

        CapturarJanela("cfg-814-pagamentos-claro.png");
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { CapturarJanela("cfg-814-pagamentos-escuro.png"); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
    }

    [Fact]
    public void Gera_configuracoes_814_backup_e_nuvem()
    {
        var saida = Saida();
        if (saida is null) return;

        Directory.CreateDirectory(_pastaTmp);
        var bancoArq = Path.Combine(_pastaTmp, "pdv.db");
        File.WriteAllText(bancoArq, "x");
        var store = new NexusLS.Core.Backup.ConfiguracaoBackupStore(Path.Combine(_pastaTmp, "backup.json"));
        store.Salvar(new NexusLS.Core.Backup.ConfiguracaoBackup { Pasta = Path.Combine(_pastaTmp, "bk"), IntervaloHoras = 24, Manter = 20, UltimoBackup = DateTime.Today.AddHours(14) });
        var gestor = new NexusLS.Core.Backup.GestorBackup(new NexusLS.Core.Backup.BackupService(bancoArq), store);
        var config = new ConfiguracaoService(_banco.Fabrica);
        var vm = new ConfiguracoesViewModel(config, new CupomService(_banco.Fabrica, config, new ImpressoraDeMentira()), gestor);
        vm.SenhaBackups = new NexusLS.Core.Backup.SenhaDosBackups(Path.Combine(_pastaTmp, "senha.json"), new ProtetorFalso());
        vm.UsarBuscaDaNuvem(() => true, _ => { });
        vm.UsarPdfsNoDrive(() => true, _ => { });
        var gs = new NexusLS.Core.Google.GoogleStore(Path.Combine(_pastaTmp, "g.json"), new ProtetorFalso());
        var ga = new NexusLS.Core.Google.GoogleOAuth(new System.Net.Http.HttpClient(), gs);
        vm.UsarGoogle(new NexusLS.Core.Google.GoogleDriveBackup(gs, ga, new NexusLS.Core.Google.DriveRest(new System.Net.Http.HttpClient(), ga)), _ => { });

        var firebase = new ConfiguracaoFirebaseStore(Path.Combine(_pastaTmp, "firebase.json"), new ProtetorFalso());
        var operacional = new NexusLS.Core.Sincronizacao.Operacional.ConfiguracaoOperacionalStore(Path.Combine(_pastaTmp, "operacional.json"));
        var erp = new NexusLS.Core.Importacao.Erp.ConfiguracaoErpStore(Path.Combine(_pastaTmp, "erp.json"));

        void Capturar(string sufixo)
        {
            Capturador.Desenhar(() =>
            {
                var v = new ConfiguracoesView { DataContext = vm };
                v.Ir("backup");
                return v;
            }, Path.Combine(saida, $"cfg-814-backup-{sufixo}.png"), 1440, 1800);
            Capturador.Desenhar(() =>
            {
                var w = new ConexaoBancoWindow(firebase, operacional, erp, null);
                var conteudo = (FrameworkElement)w.Content;
                w.Content = null;
                conteudo.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "CorFundo");
                return new System.Windows.Controls.Border { Child = conteudo, Background = (System.Windows.Media.Brush)Application.Current.FindResource("CorFundo") };
            }, Path.Combine(saida, $"cfg-814-nuvem-{sufixo}.png"), 780, 560);
        }

        Capturar("claro");
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { Capturar("escuro"); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
    }

    [Fact]
    public void Gera_nuvem_pagamentos_e_fiscal_com_o_painel_lateral_aberto()
    {
        var saida = Saida();
        if (saida is null) return;
        Directory.CreateDirectory(_pastaTmp);
        var firebase = new ConfiguracaoFirebaseStore(Path.Combine(_pastaTmp, "firebase2.json"), new ProtetorFalso());
        var operacional = new NexusLS.Core.Sincronizacao.Operacional.ConfiguracaoOperacionalStore(Path.Combine(_pastaTmp, "operacional2.json"));
        var erp = new NexusLS.Core.Importacao.Erp.ConfiguracaoErpStore(Path.Combine(_pastaTmp, "erp2.json"));
        erp.Salvar(new NexusLS.Core.Importacao.Erp.ConfiguracaoErp { ProjectId = "pdv-loja", ApiKey = "k", EmpresaId = "loja-principal" });
        var store = new ConfiguracaoPagamentosStore(Path.Combine(_pastaTmp, "pag2.json"), new ProtetorFalso());
        var repo = new RepositorioPixSqlite(_banco.Fabrica);
        var pix = new ServicoPix(Array.Empty<IGatewayPix>(), repo);
        var config = new ConfiguracaoService(_banco.Fabrica);
        ConfiguracoesViewModel? vm = null;
        Capturador.Rodar(() =>
        {
            vm = new ConfiguracoesViewModel(config, new CupomService(_banco.Fabrica, config, new ImpressoraDeMentira()));
            vm.UsarSeguranca(new ConfiguracaoSegurancaStore(Path.Combine(_pastaTmp, "seg2.json")));
            vm.UsarFiscal();
        });

        void Abrir(object janela, string metodo) =>
            janela.GetType().GetMethod(metodo, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(janela, metodo == "AbrirGaveta" ? new object[] { 0 } : null);

        void Capturar(string sufixo)
        {
            foreach (var aberta in new[] { false, true })
            {
                var t = aberta ? "painel" : "tela";
                Capturador.Desenhar(() =>
                {
                    var w = new ConexaoBancoWindow(firebase, operacional, erp, null);
                    if (aberta) Abrir(w, "AbrirGaveta");
                    var c = (FrameworkElement)w.Content; w.Content = null;
                    return c;
                }, Path.Combine(saida, $"nuvem-{t}-{sufixo}.png"), 780, 560);
                Capturador.Desenhar(() =>
                {
                    var w = new ConfiguracaoPagamentosWindow(store, repo, pix);
                    if (aberta) Abrir(w, "AbrirCadastroMp");
                    var c = (FrameworkElement)w.Content; w.Content = null;
                    return c;
                }, Path.Combine(saida, $"pagamentos-{t}-{sufixo}.png"), 780, 700);
                Capturador.Desenhar(() =>
                {
                    var v = new ConfiguracoesView { DataContext = vm };
                    v.Ir("fiscal");
                    if (aberta) vm!.AbrirGavetaFiscalCommand.Execute("csc");
                    return v;
                }, Path.Combine(saida, $"fiscal-{t}-{sufixo}.png"), 1440, 860);
            }
        }

        Capturar("claro");
        Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(true));
        try { Capturar("escuro"); }
        finally { Capturador.Rodar(() => NexusLS.App.Aparencia.GerenciadorDeTema.Aplicar(false)); }
    }
}
