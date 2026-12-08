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
        var hubCs = Ler("NexusLS.Atualizador", "MainWindow.xaml.cs");
        Assert.Contains("x:Name=\"CardAppGestao\"", Ler("NexusLS.Atualizador", "MainWindow.xaml"));
        Assert.Contains("Click=\"BtnIniciarGestao_Click\"", Ler("NexusLS.Atualizador", "MainWindow.xaml"));
        Assert.Contains("IniciarNexus(\"--gestao\"", hubCs);
        Assert.Contains("UseShellExecute = false", hubCs);
        Assert.Contains("AllowSetForegroundWindow(-1)", hubCs);
    }

    [Fact]
    public void O_atalho_do_nexus_abre_o_app_a_parte()
    {
        Assert.Contains("App.EmSimulacao ? null : App.IniciarAppDaGestao", Ler("NexusLS.App", "MainWindow.xaml.cs")); // fora da simulação abre o app à parte
        Assert.Contains("new ProcessStartInfo(exe, \"--gestao\")", Ler("NexusLS.App", "App.Gestao.cs"));
        Assert.Contains("TrazerParaFrente(janela)", Ler("NexusLS.App", "App.Gestao.cs"));
    }

    [Theory]
    [InlineData("--gestao", true)]
    [InlineData("--GESTAO", true)]
    [InlineData("--gestão", true)]
    [InlineData("/gestao", true)]
    [InlineData(" \"--gestao\" ", true)]
    [InlineData("--outro", false)]
    [InlineData("", false)]
    public void PediuGestao_reconhece_variacoes_do_argumento(string arg, bool esperado)
    {
        Assert.Equal(esperado, NexusLS.App.App.PediuGestao([arg]));
    }

    [Fact]
    public void Instalador_cria_e_limpa_atalho_da_gestao_com_argumento()
    {
        var instalador = Ler("NexusLS.Setup", "Instalador.cs");
        Assert.Contains("\"Nexus Gestão.lnk\"", instalador);
        Assert.Contains("sg.Arguments = \"--gestao\"", instalador);
        Assert.Contains("'Nexus Gestão'", instalador);
    }

    [Fact]
    public void Aplicador_de_atualizacao_preserva_modo_gestao_ao_reiniciar()
    {
        var aplicador = Ler("NexusLS.App", "AplicadorDeAtualizacao.cs");
        Assert.Contains("App.EhGestao ? \"--gestao\" : \"\"", aplicador);
        Assert.Contains("App.LiberarGestao()", aplicador);
    }
}
