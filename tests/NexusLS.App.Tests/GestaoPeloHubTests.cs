using System.IO;
using NexusLS.App.ViewModels;

namespace NexusLS.App.Tests;

/// <summary>A Gestão passa a ser aberta pelo Hub, mas nunca some do menu sem o Hub ter o botão.</summary>
public class GestaoPeloHubTests
{
    [Fact]
    public void Sem_hub_a_gestao_fica_no_menu()
    {
        Assert.False(MainViewModel.HubTemGestao(null));
        Assert.False(MainViewModel.HubTemGestao(Path.Combine(Path.GetTempPath(), "nao-existe", "atualizador.exe")));
    }

    [Fact]
    public void So_um_hub_novo_o_bastante_conta()
    {
        // Qualquer arquivo do .NET (versão 10.x) é "mais novo" que 1.2.101; um sem versão (0.0.0) é mais antigo.
        Assert.True(MainViewModel.HubTemGestao(typeof(object).Assembly.Location));
        var semVersao = Path.GetTempFileName();
        try { Assert.False(MainViewModel.HubTemGestao(semVersao)); }
        finally { File.Delete(semVersao); }
    }

    [Fact]
    public void O_hub_abre_o_nexus_pedindo_a_gestao()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(raiz.FullName, "NexusLS.slnx"))) raiz = raiz.Parent!;
        var hub = Path.Combine(raiz.FullName, "src", "NexusLS.Atualizador");
        Assert.Contains("Click=\"BtnIniciarGestao_Click\"", File.ReadAllText(Path.Combine(hub, "MainWindow.xaml")));
        Assert.Contains("IniciarNexus(\"--gestao\"", File.ReadAllText(Path.Combine(hub, "MainWindow.xaml.cs")));
        Assert.Contains("\"--gestao\"", File.ReadAllText(Path.Combine(raiz.FullName, "src", "NexusLS.App", "App.xaml.cs")));
    }
}
