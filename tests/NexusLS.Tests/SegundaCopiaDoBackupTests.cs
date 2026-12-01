using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Backup;
using NexusLS.Core.Data;
using NexusLS.Core.Services;

namespace NexusLS.Tests;

[Collection("Backup")] // usa banco em arquivo, como os outros testes de backup
public sealed class SegundaCopiaDoBackupTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "nexusls-2copia-" + Guid.NewGuid().ToString("N"));
    private DateTime _agora = new(2026, 12, 1, 9, 0, 0);

    private string Principal => Path.Combine(_raiz, "principal");
    private string Segunda => Path.Combine(_raiz, "segunda");

    private string Banco => Path.Combine(_raiz, "nexus.db");

    public SegundaCopiaDoBackupTests()
    {
        Directory.CreateDirectory(_raiz);
        using var db = new PdvDbContext(new DbContextOptionsBuilder<PdvDbContext>().UseSqlite($"Data Source={Banco}").Options);
        db.Database.Migrate();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_raiz)) Directory.Delete(_raiz, recursive: true);
    }

    private GestorBackup Gestor(string segunda, int manter = 3)
    {
        var gestor = new GestorBackup(new BackupService(Banco),
            new ConfiguracaoBackupStore(Path.Combine(_raiz, "backup.json")), () => _agora);
        gestor.SalvarConfiguracao(new ConfiguracaoBackup { Pasta = Principal, SegundaPasta = segunda, Manter = manter });
        return gestor;
    }

    private static string[] Bancos(string pasta) =>
        Directory.GetFiles(pasta, "nexus_*.db").Select(f => Path.GetFileName(f)!).OrderBy(n => n).ToArray();

    [Fact]
    public async Task Cada_backup_vai_tambem_para_a_segunda_pasta()
    {
        var gestor = Gestor(Segunda);

        var info = await gestor.FazerAsync(MotivoBackup.Manual);

        var copia = Path.Combine(Segunda, info.Nome);
        Assert.Equal(File.ReadAllBytes(info.Caminho), File.ReadAllBytes(copia));
        Assert.Equal("", gestor.Configuracao.FalhaSegundaCopia);
        Assert.Empty(Directory.GetFiles(Segunda, "*.tmp"));
    }

    [Fact]
    public async Task A_segunda_pasta_tambem_respeita_o_limite_de_arquivos()
    {
        var gestor = Gestor(Segunda);

        for (var i = 0; i < 5; i++)
        {
            await gestor.FazerAsync(MotivoBackup.Automatico);
            _agora = _agora.AddDays(1);
        }

        Assert.Equal(3, Bancos(Segunda).Length);
        Assert.Equal(Bancos(Principal), Bancos(Segunda));
    }

    [Fact]
    public async Task Falha_na_segunda_copia_nao_derruba_o_backup_e_fica_anotada_ate_dar_certo()
    {
        var arquivo = Path.Combine(_raiz, "ocupado");
        File.WriteAllText(arquivo, "um arquivo no lugar da pasta, como um disco que sumiu");
        var gestor = Gestor(arquivo);

        var info = await gestor.FazerAsync(MotivoBackup.Manual);

        Assert.True(File.Exists(info.Caminho));
        Assert.NotNull(gestor.Configuracao.UltimoBackup);
        Assert.NotEqual("", gestor.Configuracao.FalhaSegundaCopia);

        File.Delete(arquivo);
        _agora = _agora.AddMinutes(1);
        await gestor.FazerAsync(MotivoBackup.Manual);
        Assert.Equal("", gestor.Configuracao.FalhaSegundaCopia);
    }

    [Fact]
    public async Task Sem_segunda_pasta_nada_muda()
    {
        var gestor = Gestor("");

        await gestor.FazerAsync(MotivoBackup.Manual);

        Assert.False(Directory.Exists(Segunda));
        Assert.Equal("", gestor.Configuracao.FalhaSegundaCopia);
    }

    [Fact]
    public void A_segunda_pasta_precisa_ser_outra() =>
        Assert.Throws<RegraDeNegocioException>(() => Gestor(Principal + Path.DirectorySeparatorChar));

    [Fact]
    public void A_falha_do_Drive_fica_anotada_e_sai_quando_envia()
    {
        var gestor = Gestor("");

        gestor.AnotarEnvioDrive("sem internet");
        Assert.Equal("sem internet", gestor.Configuracao.FalhaEnvioDrive);

        gestor.AnotarEnvioDrive(null);
        Assert.Equal("", gestor.Configuracao.FalhaEnvioDrive);
    }
}
