using System.Text.RegularExpressions;
using NexusLS.Core.Backup;
using NexusLS.Core.Data;

namespace NexusLS.Tests;

public class PastasIsoladasTests
{
    [Fact]
    public void Durante_os_testes_banco_e_backups_ficam_na_pasta_temporaria()
    {
        var raiz = Assert.IsType<string>(PastasDoUsuario.RaizSubstituta);
        Assert.StartsWith(raiz, CaminhoBanco.Padrao());
        Assert.StartsWith(raiz, ConfiguracaoBackupStore.CaminhoPadrao());
        Assert.StartsWith(raiz, new ConfiguracaoBackup().Pasta);
    }

    [Fact]
    public void O_programa_so_acha_as_pastas_do_usuario_por_um_lugar()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null && !File.Exists(Path.Combine(pasta.FullName, "NexusLS.slnx"))) pasta = pasta.Parent;
        Assert.NotNull(pasta);

        var direto = new Regex(@"SpecialFolder\.(LocalApplicationData|MyDocuments|ApplicationData)\b");
        var fora = new[] { "NexusLS.Core", "NexusLS.App", "NexusLS.BarTender", "NexusLS.Movel" }
            .SelectMany(p => Directory.EnumerateFiles(Path.Combine(pasta!.FullName, "src", p), "*.cs", SearchOption.AllDirectories))
            .Where(a => !a.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(a => Path.GetFileName(a) != "PastasDoUsuario.cs" && direto.IsMatch(File.ReadAllText(a)))
            .Select(Path.GetFileName)
            .ToList();

        Assert.True(fora.Count == 0, "Use PastasDoUsuario em: " + string.Join(", ", fora));
    }
}
