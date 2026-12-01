using Microsoft.Data.Sqlite;
using NexusLS.Core.Backup;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Core.Sincronizacao.Firebase;
using Xunit;

namespace NexusLS.Tests;

[Collection("Backup")] // ClearAllPools solta conexões de outros testes com arquivo
public sealed class BackupComSenhaTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("nexus-bkpsenha").FullName;
    private string Banco => Path.Combine(_pasta, "nexus.db");
    private string Backups => Path.Combine(_pasta, "backups");
    private string Anexos => Path.Combine(_pasta, "anexos");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_pasta, recursive: true);
    }

    private sealed class Protetor : IProtetorSegredo
    {
        public bool Falha { get; set; }
        public string Proteger(string textoClaro) => "x" + textoClaro;
        public string? Desproteger(string textoProtegido) => Falha ? null : textoProtegido[1..];
    }

    private void Sql(string comando)
    {
        using var c = new SqliteConnection($"Data Source={Banco};Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = comando;
        cmd.ExecuteNonQuery();
    }

    private long Contar()
    {
        using var c = new SqliteConnection($"Data Source={Banco};Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Produtos";
        return (long)cmd.ExecuteScalar()!;
    }

    private BackupService Novo(string? senha)
    {
        Sql("CREATE TABLE Produtos(Nome TEXT); CREATE TABLE Vendas(Id INTEGER); CREATE TABLE __EFMigrationsHistory(Id TEXT); " +
            "INSERT INTO Produtos VALUES('Meia segredo')");
        Directory.CreateDirectory(Anexos);
        File.WriteAllText(Path.Combine(Anexos, "nota.txt"), "conteudo");
        return new BackupService(Banco, Anexos) { Senha = () => senha };
    }

    [Fact]
    public void Backup_sai_protegido_e_volta_com_banco_e_anexos()
    {
        var servico = Novo("segredo123");
        var info = servico.Fazer(Backups, MotivoBackup.Manual);
        var zip = BackupService.CaminhoAnexosDoBackup(info.Caminho);

        Assert.True(BackupService.ProtegidoPorSenha(info.Caminho));
        Assert.True(BackupService.ProtegidoPorSenha(zip));
        Assert.DoesNotContain("Meia segredo", File.ReadAllText(info.Caminho));
        Assert.False(servico.PrecisaDeSenha(info.Caminho));
        Assert.Equal(2, Directory.GetFiles(Backups).Length); // nenhuma cópia aberta sobra na pasta

        Sql("DELETE FROM Produtos");
        Directory.Delete(Anexos, recursive: true);
        var seguranca = servico.Restaurar(info.Caminho, Backups);

        Assert.Equal(1, Contar());
        Assert.Equal("conteudo", File.ReadAllText(Path.Combine(Anexos, "nota.txt")));
        Assert.True(BackupService.ProtegidoPorSenha(seguranca!.Caminho));
    }

    [Fact]
    public void Em_outro_computador_pede_a_senha_e_a_errada_nao_muda_nada()
    {
        var info = Novo("segredo123").Fazer(Backups, MotivoBackup.Manual);
        var outro = new BackupService(Banco, Anexos) { Senha = () => null };
        Sql("DELETE FROM Produtos");

        Assert.True(outro.PrecisaDeSenha(info.Caminho));
        Assert.False(outro.ConferirBackup(info.Caminho, "errada123").Ok);
        Assert.Throws<RegraDeNegocioException>(() => outro.Restaurar(info.Caminho, Backups, "errada123"));
        Assert.Throws<RegraDeNegocioException>(() => outro.Restaurar(info.Caminho, Backups));
        Assert.Equal(0, Contar());

        outro.Restaurar(info.Caminho, Backups, "segredo123");
        Assert.Equal(1, Contar());
    }

    [Fact]
    public void Sem_senha_continua_como_antes_e_senha_ilegivel_nao_grava_aberto()
    {
        var servico = Novo(null);
        var aberto = servico.Fazer(Backups, MotivoBackup.Manual);
        Assert.False(BackupService.ProtegidoPorSenha(aberto.Caminho));
        Assert.True(BackupService.Conferir(aberto.Caminho).Ok);

        var protetor = new Protetor();
        var cofre = new SenhaDosBackups(Path.Combine(_pasta, "senha.dat"), protetor);
        Assert.Null(cofre.Obter());
        Assert.Throws<RegraDeNegocioException>(() => cofre.Definir("123"));
        cofre.Definir("segredo123");
        Assert.Equal("segredo123", cofre.Obter());
        protetor.Falha = true;
        servico.Senha = cofre.Obter;
        var antes = Directory.GetFiles(Backups).Length;

        Assert.Throws<RegraDeNegocioException>(() => servico.Fazer(Backups, MotivoBackup.Automatico));
        Assert.Equal(antes, Directory.GetFiles(Backups).Length);

        cofre.Desligar();
        Assert.False(cofre.Ligada);
    }
}
