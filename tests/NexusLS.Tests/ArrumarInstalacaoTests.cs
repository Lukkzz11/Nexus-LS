using NexusLS.Core.Atualizacao;
using Xunit;

namespace NexusLS.Tests;

public sealed class ArrumarInstalacaoTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "nexus-arrumar-" + Guid.NewGuid().ToString("N"));

    public ArrumarInstalacaoTests() => Directory.CreateDirectory(_pasta);
    public void Dispose() { try { Directory.Delete(_pasta, true); } catch { } }

    private string Arquivo(string nome, string conteudo)
    {
        var p = Path.Combine(_pasta, nome);
        File.WriteAllText(p, conteudo);
        return p;
    }

    [Fact]
    public void Troca_e_confere_o_programa_com_o_pacote()
    {
        var pacote = Arquivo("pacote.exe", "versao nova");
        var instalado = Arquivo("NexusLS.exe", "versao velh");
        Assert.Equal(ArrumarInstalacao.Conferencia.Igual, ArrumarInstalacao.TrocarEConferir(instalado, pacote, esperaMs: 10));
        Assert.Equal("versao nova", File.ReadAllText(instalado));
        Assert.False(File.Exists(pacote + ".reserva")); // a reserva some no fim
    }

    [Fact]
    public void Programa_que_falta_e_instalado_e_conferido()
    {
        var pacote = Arquivo("pacote.exe", "versao nova");
        var instalado = Path.Combine(_pasta, "NexusBarTender.exe");
        Assert.Equal(ArrumarInstalacao.Conferencia.Igual, ArrumarInstalacao.TrocarEConferir(instalado, pacote, esperaMs: 10));
        Assert.Equal("versao nova", File.ReadAllText(instalado));
    }

    [Fact]
    public void Iguais_compara_conteudo_e_nao_so_tamanho()
    {
        Assert.True(ArrumarInstalacao.Iguais(Arquivo("a.exe", "abc"), Arquivo("b.exe", "abc")));
        Assert.False(ArrumarInstalacao.Iguais(Arquivo("c.exe", "abc"), Arquivo("d.exe", "abd")));
        Assert.False(ArrumarInstalacao.Iguais(Arquivo("e.exe", "abc"), Path.Combine(_pasta, "nao-existe.exe")));
    }

    [Fact]
    public void Sem_pacote_avisa_como_antes()
    {
        var instalado = Arquivo("NexusLS.exe", "qualquer");
        Assert.ThrowsAny<Exception>(() => ArrumarInstalacao.TrocarEConferir(instalado, Path.Combine(_pasta, "nao-existe.exe")));
        Assert.Equal("qualquer", File.ReadAllText(instalado));
    }

    [Fact]
    public void Lista_de_atalhos_cobre_todos_os_apps_do_nexus()
    {
        var nomes = ArrumarInstalacao.Programas.Select(p => p.Nome).ToList();
        Assert.Contains("Nexus LS", nomes);
        Assert.Contains("Nexus Gestão", nomes);
        Assert.Contains("Nexus Etiquetas", nomes);
        Assert.Contains("Nexus Catálogo", nomes);
        Assert.Contains("Nexus Atualizador", nomes);
        Assert.Contains("Alinhavo", nomes);
        Assert.Equal("--gestao", ArrumarInstalacao.Programas.Single(p => p.Nome == "Nexus Gestão").Argumentos);
    }
}

public sealed class ArrumarAtalhosTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "nexus-atalhos-" + Guid.NewGuid().ToString("N"));
    private string Instalacao => Path.Combine(_raiz, "instalado");
    private string Desktop => Path.Combine(_raiz, "desktop");
    private string Menu => Path.Combine(_raiz, "menu", "Nexus");
    private string Barra => Path.Combine(_raiz, "barra");

    public ArrumarAtalhosTests()
    {
        foreach (var p in new[] { Instalacao, Desktop, Barra }) Directory.CreateDirectory(p);
        // um exe qualquer com ícone serve de "programa instalado"
        File.Copy(Path.Combine(Environment.SystemDirectory, "notepad.exe"), Path.Combine(Instalacao, "NexusLS.exe"));
    }

    public void Dispose() { try { Directory.Delete(_raiz, true); } catch { } }

    private static dynamic Shell() => Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;

    [Fact]
    public void Cria_os_do_menu_e_refaz_so_os_da_area_de_trabalho_que_ja_existem()
    {
        if (!OperatingSystem.IsWindows()) return;
        // atalho antigo do Hub com outro nome e ícone velho, apontando para um exe do Nexus
        var velho = Path.Combine(Desktop, "Nexus LS antigo.lnk");
        dynamic s = Shell().CreateShortcut(velho);
        s.TargetPath = Path.Combine(Instalacao, "NexusLS.exe");
        s.IconLocation = Path.Combine(Environment.SystemDirectory, "shell32.dll") + ",3";
        s.Save();
        // um atalho que não é do Nexus não pode ser tocado
        var outro = Path.Combine(Desktop, "Bloco de notas.lnk");
        dynamic o = Shell().CreateShortcut(outro);
        o.TargetPath = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        o.Save();
        var antesOutro = File.GetLastWriteTimeUtc(outro);

        var r = ArrumarInstalacao.RefazerAtalhosERecarregar(Instalacao, Desktop, Menu, Barra, recarregar: false);

        Assert.Empty(r.Avisos);
        Assert.True(File.Exists(Path.Combine(Menu, "Nexus LS.lnk")));
        Assert.True(File.Exists(Path.Combine(Menu, "Nexus Gestão.lnk")));
        Assert.False(File.Exists(Path.Combine(Menu, "Nexus Etiquetas.lnk"))); // não instalado
        Assert.False(File.Exists(Path.Combine(Desktop, "Nexus LS.lnk")));     // quem não tinha na área de trabalho não ganha
        dynamic g = Shell().CreateShortcut(Path.Combine(Menu, "Nexus Gestão.lnk"));
        Assert.Equal("--gestao", (string)g.Arguments);
        dynamic v = Shell().CreateShortcut(velho);
        Assert.StartsWith(Path.Combine(Instalacao, "NexusLS.exe"), (string)v.IconLocation, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(antesOutro, File.GetLastWriteTimeUtc(outro));
        Assert.Equal(3, r.AtalhosRefeitos);
    }
}
