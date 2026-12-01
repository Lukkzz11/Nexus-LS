using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NexusLS.Core.Data;

// Troca o SQLite comum pelo SQLCipher antes de qualquer conexão.
using (new SqliteConnection()) { } // força a inicialização padrão do Microsoft.Data.Sqlite
SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_e_sqlcipher());

var pasta = Path.Combine(Path.GetTempPath(), "poc-cripto-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(pasta);
const string Senha = "senha-de-teste-123";
void L(string s) => Console.WriteLine(s);

string Cs(string arq, string? senha) => new SqliteConnectionStringBuilder
    { DataSource = arq, Password = senha ?? "", Pooling = false }.ToString();

object? Esc(SqliteConnection c, string sql) { using var cmd = c.CreateCommand(); cmd.CommandText = sql; return cmd.ExecuteScalar(); }

L("== 1. Versão do SQLCipher");
using (var c = new SqliteConnection(Cs(Path.Combine(pasta, "v.db"), Senha))) { c.Open(); L("cipher_version = " + Esc(c, "PRAGMA cipher_version;")); }

L("== 2. Esquema real do Nexus (Migrate) num banco criptografado");
var cript = Path.Combine(pasta, "cript.db");
var opc = new DbContextOptionsBuilder<PdvDbContext>().UseSqlite(Cs(cript, Senha)).Options;
var sw = Stopwatch.StartNew();
await using (var db = new PdvDbContext(opc)) { db.Database.Migrate(); }
L($"Migrate criptografado: {sw.ElapsedMilliseconds} ms");
var plano = Path.Combine(pasta, "plano.db");
var opcP = new DbContextOptionsBuilder<PdvDbContext>().UseSqlite(Cs(plano, null)).Options;
sw.Restart();
await using (var db = new PdvDbContext(opcP)) { db.Database.Migrate(); }
L($"Migrate sem senha:     {sw.ElapsedMilliseconds} ms");
SqliteConnection.ClearAllPools();

L("== 3. Cabeçalho do arquivo (o arquivo legível mostra 'SQLite format 3')");
string Cab(string a) { using var f = File.OpenRead(a); var b = new byte[16]; f.ReadExactly(b); return System.Text.Encoding.Latin1.GetString(b).Replace("\0", "·"); }
L("sem senha:  " + Cab(plano));
L("com senha:  " + Cab(cript) + "  (ilegível = ok)");

L("== 4. Senha errada e sem senha");
foreach (var (rot, s) in new[] { ("senha errada", "outra"), ("sem senha", (string?)null) })
{
    try { using var c = new SqliteConnection(Cs(cript, s)); c.Open(); Esc(c, "SELECT count(*) FROM sqlite_master;"); L($"{rot}: ABRIU (problema!)"); }
    catch (SqliteException e) { L($"{rot}: recusado ({e.Message.Split('\n')[0]})"); }
}

L("== 5. Desempenho: 200 mil linhas, índice, consulta, em arquivo (WAL)");
double Bench(string arq, string? senha)
{
    using var c = new SqliteConnection(Cs(arq, senha)); c.Open();
    Esc(c, "PRAGMA journal_mode=WAL;");
    Esc(c, "CREATE TABLE b(id INTEGER PRIMARY KEY, nome TEXT, preco INTEGER, obs TEXT); CREATE INDEX ix ON b(nome);");
    var t = Stopwatch.StartNew();
    using (var tx = c.BeginTransaction())
    {
        using var cmd = c.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO b(nome,preco,obs) VALUES($n,$p,$o)";
        var n = cmd.Parameters.Add("$n", SqliteType.Text); var p = cmd.Parameters.Add("$p", SqliteType.Integer); var o = cmd.Parameters.Add("$o", SqliteType.Text);
        for (var i = 0; i < 200_000; i++) { n.Value = "Camiseta modelo " + i; p.Value = i % 9000; o.Value = new string('x', 80); cmd.ExecuteNonQuery(); }
        tx.Commit();
    }
    var ins = t.Elapsed.TotalMilliseconds; t.Restart();
    for (var i = 0; i < 2000; i++) Esc(c, $"SELECT id FROM b WHERE nome='Camiseta modelo {i * 7}';");
    var cons = t.Elapsed.TotalMilliseconds; t.Restart();
    Esc(c, "SELECT sum(preco), count(*) FROM b;");
    var soma = t.Elapsed.TotalMilliseconds;
    L($"  {(senha is null ? "sem senha" : "criptografado")}: inserir {ins:F0} ms | 2000 consultas por índice {cons:F0} ms | soma da tabela {soma:F0} ms");
    return ins + cons + soma;
}
var bp = Path.Combine(pasta, "bp.db"); var bc = Path.Combine(pasta, "bc.db");
var tp = Bench(bp, null); var tc = Bench(bc, Senha);
SqliteConnection.ClearAllPools();
L($"  custo total: +{(tc / tp - 1) * 100:F0}% | tamanho: sem senha {new FileInfo(bp).Length / 1024} KB, criptografado {new FileInfo(bc).Length / 1024} KB");

L("== 6. Backup (API de backup do SQLite) de criptografado para criptografado e para arquivo comum");
var bk = Path.Combine(pasta, "bk.db");
using (var origem = new SqliteConnection(Cs(bc, Senha))) using (var dest = new SqliteConnection(Cs(bk, Senha)))
{ origem.Open(); dest.Open(); origem.BackupDatabase(dest); L("backup criptografado→criptografado: ok, linhas = " + Esc(dest, "SELECT count(*) FROM b;")); }
using (var origem = new SqliteConnection(Cs(bc, Senha))) using (var dest = new SqliteConnection(Cs(Path.Combine(pasta, "bk2.db"), null)))
{ origem.Open(); dest.Open(); try { origem.BackupDatabase(dest); L("backup criptografado→comum: ok; cabeçalho do destino = " + Cab(Path.Combine(pasta, "bk2.db"))); } catch (SqliteException e) { L("backup criptografado→comum: RECUSADO (" + e.Message + ")"); } }
SqliteConnection.ClearAllPools();

L("== 7. Converter um banco existente (sem senha) em criptografado");
var novo = Path.Combine(pasta, "convertido.db");
sw.Restart();
using (var c = new SqliteConnection(Cs(plano, null)))
{
    c.Open();
    Esc(c, $"ATTACH DATABASE '{novo.Replace("'", "''")}' AS enc KEY '{Senha}';");
    Esc(c, "SELECT sqlcipher_export('enc');");
    Esc(c, "DETACH DATABASE enc;");
}
L($"conversão do esquema real: {sw.ElapsedMilliseconds} ms; cabeçalho = {Cab(novo)}");
SqliteConnection.ClearAllPools();
var opcN = new DbContextOptionsBuilder<PdvDbContext>().UseSqlite(Cs(novo, Senha)).Options;
await using (var db = new PdvDbContext(opcN)) { L("EF abre o convertido; migrações pendentes = " + (await db.Database.GetPendingMigrationsAsync()).Count()); }

L("== 8. Trocar a senha");
SqliteConnection.ClearAllPools();
using (var c = new SqliteConnection(Cs(novo, Senha))) { c.Open(); Esc(c, "PRAGMA rekey = 'nova-senha-456';"); }
SqliteConnection.ClearAllPools();
try { using var c = new SqliteConnection(Cs(novo, Senha)); c.Open(); Esc(c, "SELECT count(*) FROM sqlite_master;"); L("senha antiga ainda abre (problema!)"); }
catch (SqliteException) { L("senha antiga: recusada"); }
using (var c = new SqliteConnection(Cs(novo, "nova-senha-456"))) { c.Open(); L("senha nova: abre, tabelas = " + Esc(c, "SELECT count(*) FROM sqlite_master;")); }

SqliteConnection.ClearAllPools();
Directory.Delete(pasta, true);
