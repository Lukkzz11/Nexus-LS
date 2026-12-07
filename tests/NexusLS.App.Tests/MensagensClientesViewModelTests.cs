using System.IO;
using Microsoft.EntityFrameworkCore;
using NexusLS.App.ViewModels;
using NexusLS.Core.Data;
using NexusLS.Core.Models;
using NexusLS.Core.Seguranca;
using NexusLS.Core.Services;

namespace NexusLS.App.Tests;

public sealed class MensagensClientesViewModelTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "nexus-msg-vm-" + Guid.NewGuid().ToString("N"));
    private readonly FabricaContexto _fabrica;

    public MensagensClientesViewModelTests()
    {
        Directory.CreateDirectory(_pasta);
        var opcoes = new DbContextOptionsBuilder<PdvDbContext>()
            .UseSqlite(CaminhoBanco.StringConexao(Path.Combine(_pasta, "teste.db")))
            .Options;
        _fabrica = new FabricaContexto(opcoes);
        using var db = _fabrica.CreateDbContext();
        db.Database.Migrate();
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_pasta, true); } catch { }
    }

    [Fact]
    public async Task ViewModel_alterna_abas_salva_modelo_e_chama_whatsapp_manual()
    {
        var hoje = new DateTime(2026, 12, 1);
        await using (var db = _fabrica.CreateDbContext())
        {
            db.Clientes.Add(new Cliente
            {
                Nome = "Paula Costa",
                Telefone = "11988887777",
                DataNascimento = new DateTime(1992, 12, 1),
                Ativo = true
            });
            await db.SaveChangesAsync();
        }

        var store = new ModelosMensagensStore(Path.Combine(_pasta, "mensagens.json"));
        var seg = new ConfiguracaoSegurancaStore(Path.Combine(_pasta, "seg.json"));
        var vm = new MensagensClientesViewModel(
            new MensagensClientesService(_fabrica, () => hoje),
            store,
            seg,
            () => Task.FromResult("Life Surf"));

        string? telAberto = null;
        string? msgAberta = null;
        vm.AbrirWhatsApp = (t, m) => { telAberto = t; msgAberta = m; };

        await vm.AtualizarAsync();

        Assert.Equal(1, vm.TotalAniversario);
        Assert.True(vm.AbaCobranca); // como na web, começa na Cobrança
        vm.IrAniversarioCommand.Execute(null);
        var dest = Assert.Single(vm.Destinatarios);
        Assert.Equal("Paula Costa", dest.Nome);

        vm.ModeloAtual = "Feliz aniversário, {cliente}! Abraço da {loja} pelos {idade} anos.";
        await vm.SalvarModeloCommand.ExecuteAsync(null);
        Assert.Contains("Paula", vm.PreviaMensagem);
        Assert.Contains("Life Surf", vm.PreviaMensagem);

        vm.ChamarClienteCommand.Execute(dest);
        Assert.Equal("11988887777", telAberto);
        Assert.Equal("Feliz aniversário, Paula! Abraço da Life Surf pelos 34 anos.", msgAberta);

        // Confirma que o item está registrado na Gestão
        Assert.True(GestaoViewModel.EhDaGestao(ItemMenu.MensagensClientes));
    }

    [Fact]
    public async Task Novidades_lista_ativos_com_telefone_e_monta_com_nome_e_loja()
    {
        await using (var db = _fabrica.CreateDbContext())
        {
            db.Clientes.Add(new Cliente { Nome = "Ana Beatriz Rocha", Telefone = "13997124410", Ativo = true });
            db.Clientes.Add(new Cliente { Nome = "Sem Telefone", Ativo = true });
            db.Clientes.Add(new Cliente { Nome = "Inativo", Telefone = "11999990000", Ativo = false });
            await db.SaveChangesAsync();
        }

        var vm = new MensagensClientesViewModel(
            new MensagensClientesService(_fabrica, () => new DateTime(2026, 12, 7)),
            new ModelosMensagensStore(Path.Combine(_pasta, "mensagens.json")),
            new ConfiguracaoSegurancaStore(Path.Combine(_pasta, "seg.json")),
            () => Task.FromResult("Life Surf"));
        string? msg = null;
        vm.AbrirWhatsApp = (_, m) => msg = m;
        await vm.AtualizarAsync();

        vm.IrNovidadeCommand.Execute(null);
        var linha = Assert.Single(vm.Linhas);
        Assert.Equal("Oi Ana! Chegou coleção nova na Life Surf. Vem conferir!", vm.PreviaMensagem);
        Assert.Contains("Life Surf", vm.ModeloAtual);

        await vm.AbrirNoWhatsAppCommand.ExecuteAsync(null);
        Assert.Equal("Oi Ana! Chegou coleção nova na Life Surf. Vem conferir!", msg);
        Assert.False(linha.Marcado);
    }
}
