using Microsoft.Data.Sqlite;
using NexusLS.Core.Simulacao;
using Xunit;

namespace NexusLS.Tests;

/// <summary>Modo Simulação (8.11): a cópia leva os dados da loja, deixa de fora as conexões com o mundo e some ao sair.</summary>
public sealed class PreparadorDeSimulacaoTests : IDisposable
{
    private readonly string _origem = Path.Combine(Path.GetTempPath(), "sim-teste-" + Guid.NewGuid().ToString("N"));
    private string? _raiz;

    public PreparadorDeSimulacaoTests()
    {
        Directory.CreateDirectory(_origem);
        using (var c = new SqliteConnection($"Data Source={Path.Combine(_origem, "nexus.db")};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "CREATE TABLE Produtos (Id INTEGER PRIMARY KEY, Nome TEXT); INSERT INTO Produtos (Nome) VALUES ('Camiseta');";
            cmd.ExecuteNonQuery();
        }
        File.WriteAllText(Path.Combine(_origem, "preferencias.json"), "{}");
        File.WriteAllText(Path.Combine(_origem, "pagamentos.json"), "{\"token\":\"segredo\"}");
        File.WriteAllText(Path.Combine(_origem, "erp.json"), "{}");
        File.WriteAllText(Path.Combine(_origem, "backup.json"), "{}");
        Directory.CreateDirectory(Path.Combine(_origem, "fotos"));
        File.WriteAllText(Path.Combine(_origem, "fotos", "a.jpg"), "foto");
        Directory.CreateDirectory(Path.Combine(_origem, "Backups"));
        File.WriteAllText(Path.Combine(_origem, "Backups", "velho.zip"), "zip");
    }

    public void Dispose()
    {
        PreparadorDeSimulacao.Limpar(_raiz);
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_origem, true); } catch (IOException) { }
    }

    [Fact]
    public void A_copia_leva_o_banco_as_configuracoes_e_as_fotos()
    {
        _raiz = PreparadorDeSimulacao.Preparar(_origem);
        var destino = Path.Combine(_raiz, "Local", "NexusLS");

        using (var c = new SqliteConnection($"Data Source={Path.Combine(destino, "nexus.db")};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT Nome FROM Produtos";
            Assert.Equal("Camiseta", cmd.ExecuteScalar());
        }
        Assert.True(File.Exists(Path.Combine(destino, "preferencias.json")));
        Assert.True(File.Exists(Path.Combine(destino, "fotos", "a.jpg")));
        Assert.True(Directory.Exists(Path.Combine(_raiz, "Documentos")));
    }

    [Fact]
    public void Conexoes_com_o_mundo_e_backups_antigos_ficam_de_fora()
    {
        _raiz = PreparadorDeSimulacao.Preparar(_origem);
        var destino = Path.Combine(_raiz, "Local", "NexusLS");

        Assert.False(File.Exists(Path.Combine(destino, "pagamentos.json"))); // sem Pix de verdade
        Assert.False(File.Exists(Path.Combine(destino, "erp.json")));        // sem enviar ao ERP
        Assert.False(File.Exists(Path.Combine(destino, "backup.json")));     // sem backup nem Google Drive
        Assert.False(Directory.Exists(Path.Combine(destino, "Backups")));
    }

    [Fact]
    public void Mexer_na_copia_nao_mexe_no_original_e_sair_apaga_a_copia()
    {
        _raiz = PreparadorDeSimulacao.Preparar(_origem);
        var banco = Path.Combine(_raiz, "Local", "NexusLS", "nexus.db");
        using (var c = new SqliteConnection($"Data Source={banco};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "DELETE FROM Produtos";
            cmd.ExecuteNonQuery();
        }

        using (var c = new SqliteConnection($"Data Source={Path.Combine(_origem, "nexus.db")};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM Produtos";
            Assert.Equal(1L, cmd.ExecuteScalar());
        }

        PreparadorDeSimulacao.Limpar(_raiz);
        Assert.False(Directory.Exists(_raiz));
        Assert.True(File.Exists(Path.Combine(_origem, "preferencias.json")));
    }

    [Fact]
    public void Limpar_so_apaga_pastas_da_simulacao()
    {
        var alheia = Path.Combine(Path.GetTempPath(), "outra-coisa-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(alheia);
        try
        {
            PreparadorDeSimulacao.Limpar(alheia);
            Assert.True(Directory.Exists(alheia));
        }
        finally { Directory.Delete(alheia, true); }
    }
}
