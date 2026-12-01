using System.IO;

namespace NexusLS.App.Tests;

/// <summary>A Gestão é um app à parte: tem cartão no Hub e atalho no menu do Nexus, e os dois abrem com --gestao.</summary>
public class GestaoPeloHubTests
{
    private static string Ler(params string[] caminho)
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(raiz.FullName, "NexusLS.slnx"))) raiz = raiz.Parent!;
        return File.ReadAllText(Path.Combine([raiz.FullName, "src", .. caminho]));
    }

    [Fact]
    public void O_hub_tem_o_cartao_da_gestao_e_abre_o_nexus_pedindo_ela()
    {
        Assert.Contains("x:Name=\"CardAppGestao\"", Ler("NexusLS.Atualizador", "MainWindow.xaml"));
        Assert.Contains("Click=\"BtnIniciarGestao_Click\"", Ler("NexusLS.Atualizador", "MainWindow.xaml"));
        Assert.Contains("IniciarNexus(\"--gestao\"", Ler("NexusLS.Atualizador", "MainWindow.xaml.cs"));
    }

    [Fact]
    public void O_atalho_do_nexus_abre_o_app_a_parte()
    {
        Assert.Contains("vm.AbrirGestaoComoApp = App.IniciarAppDaGestao", Ler("NexusLS.App", "MainWindow.xaml.cs"));
        Assert.Contains("new ProcessStartInfo(exe, \"--gestao\")", Ler("NexusLS.App", "App.Gestao.cs"));
    }
}
