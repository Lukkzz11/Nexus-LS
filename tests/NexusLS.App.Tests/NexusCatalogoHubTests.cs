using System.IO;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Tests;

/// <summary>Tarefa 5b (etapas 1 e 2): cartão Nexus Catálogo no Hub, instalador e atalho na Gestão.</summary>
[Collection("Sessao")]
public class NexusCatalogoHubTests
{
    private static string Ler(params string[] caminho)
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(raiz.FullName, "NexusLS.slnx"))) raiz = raiz.Parent!;
        return File.ReadAllText(Path.Combine([raiz.FullName, "src", .. caminho]));
    }

    [Fact]
    public void O_hub_tem_o_cartao_do_nexus_catalogo_com_abrir_instalar_e_atualizar()
    {
        var xaml = Ler("NexusLS.Atualizador", "MainWindow.xaml");
        var cs = Ler("NexusLS.Atualizador", "MainWindow.LojaOnline.cs");

        Assert.Contains("x:Name=\"CardAppCatalogo\"", xaml);
        Assert.Contains("Click=\"BtnIniciarCatalogo_Click\"", xaml);
        Assert.Contains("x:Name=\"TxtBadgeCatalogo\"", xaml);
        Assert.Contains("x:Name=\"PrgCatalogo\"", xaml);
        Assert.Contains("NexusLojaOnline.exe", cs);
        Assert.Contains("EstadoLojaOnline.Instalar => (\"Instalar\"", cs);
        Assert.Contains("EstadoLojaOnline.Atualizar => (\"Atualizar\"", cs);
        Assert.Contains("_ => (\"Abrir\"", cs);
    }

    [Fact]
    public void Candidatos_do_hub_incluem_pasta_do_hub_e_programs_nexus()
    {
        var cs = Ler("NexusLS.Atualizador", "MainWindow.LojaOnline.cs");
        Assert.Contains("CandidatosLojaOnline", cs);
        Assert.Contains("Path.Combine(pastaLocalAppData, \"Programs\", \"Nexus\")", cs);
        Assert.Contains("CriarAtalhosLojaOnline", cs);
        Assert.Contains("Nexus Catálogo.lnk", cs);
    }

    [Fact]
    public void LocalizarNexusCatalogo_encontra_exe_quando_presente()
    {
        var temp = Path.Combine(Path.GetTempPath(), "catalogo-teste-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(temp);
            var exe = Path.Combine(temp, "NexusLojaOnline.exe");
            File.WriteAllText(exe, "stub");

            var encontrado = GestaoViewModel.LocalizarNexusCatalogo(pastaBase: temp, localAppData: temp);
            Assert.Equal(exe, encontrado);
        }
        finally { try { Directory.Delete(temp, true); } catch { } }
    }

    [Fact]
    public void Gestao_abre_nexus_catalogo_quando_instalado()
    {
        var temp = Path.Combine(Path.GetTempPath(), "catalogo-abrir-" + Guid.NewGuid().ToString("N"));
        GestaoViewModel? vm = null;
        try
        {
            Directory.CreateDirectory(temp);
            var exe = Path.Combine(temp, "NexusLojaOnline.exe");
            File.WriteAllText(exe, "stub");

            string? iniciado = null;
            string? aviso = null;
            vm = new GestaoViewModel(null!, 1.0, _ => { }, () => "ok")
            {
                LocalizarAppCatalogo = () => exe,
                IniciarProcesso = p => iniciado = p,
                AvisarUsuario = (_, m) => aviso = m
            };

            vm.AbrirNexusCatalogoCommand.Execute(null);

            Assert.Equal(exe, iniciado);
            Assert.Null(aviso);
            // A tela "Catálogo online" continua intacta (não foi apagada).
            Assert.True(GestaoViewModel.EhDaGestao(ItemMenu.CatalogoOnline));
        }
        finally
        {
            vm?.Encerrar();
            try { Directory.Delete(temp, true); } catch { }
        }
    }

    [Fact]
    public void Gestao_avisa_para_abrir_o_hub_quando_nexus_catalogo_nao_esta_instalado()
    {
        string? iniciado = null;
        string? tituloAviso = null;
        string? msgAviso = null;
        var vm = new GestaoViewModel(null!, 1.0, _ => { }, () => "ok")
        {
            LocalizarAppCatalogo = () => null,
            IniciarProcesso = p => iniciado = p,
            AvisarUsuario = (t, m) => { tituloAviso = t; msgAviso = m; }
        };

        try
        {
            vm.AbrirNexusCatalogoCommand.Execute(null);

            Assert.Null(iniciado);
            Assert.Equal("Nexus Catálogo", tituloAviso);
            Assert.Contains("Nexus Hub", msgAviso);
        }
        finally
        {
            vm.Encerrar();
        }
    }
}
