using System.IO;
using NexusLS.App.Views;
using NexusLS.Core.Models;

namespace NexusLS.App.Tests;

/// <summary>8.23: desenha o "Meu perfil" e confere o menu por permissão. O PNG só sai com NEXUSLS_PRINTS.</summary>
public sealed class CapturaPerfilFuncionario
{
    private static Funcionario Matheus() => new()
    {
        Id = 6, Nome = "Matheus", Cargo = "Etiquetas", Telefone = "(13) 99100-0006", Perfil = PerfilFuncionario.Personalizado,
        PermissoesPersonalizadas = Permissao.Estoque, EntradaPadrao = "etiquetas", DataCadastro = new DateTime(2025, 8, 18), UltimoAcesso = new DateTime(2026, 12, 15, 0, 16, 0), Ativo = true,
    };

    [Fact]
    public void O_menu_mostra_so_o_que_o_perfil_permite()
    {
        var vendedor = new Funcionario { Nome = "Bruno", Perfil = PerfilFuncionario.Vendedor };
        var grupos = PerfilFuncionarioWindow.MenuDe(vendedor).Select(g => g.Grupo).ToList();
        Assert.DoesNotContain("Gestão", grupos);
        Assert.DoesNotContain("Estoque", grupos);

        var matheus = PerfilFuncionarioWindow.MenuDe(Matheus());
        Assert.DoesNotContain(matheus, g => g.Grupo == "Vendas");
        Assert.Contains(matheus, g => g.Grupo == "Gestão" && g.Itens.SequenceEqual(new[] { "Gestão" })); // Estoque é permissão de gestão
        Assert.Equal("Nexus Etiquetas", PerfilFuncionarioWindow.NomeDaEntrada("etiquetas"));
    }

    [Fact]
    public void Desenha_o_meu_perfil()
    {
        var pasta = Environment.GetEnvironmentVariable("NEXUSLS_PRINTS");
        if (string.IsNullOrWhiteSpace(pasta)) return;
        Directory.CreateDirectory(pasta);
        var lucas = new Funcionario { Id = 1, Nome = "Lucas Emanuel", Cargo = "Dono", Telefone = "(13) 99100-0001", Perfil = PerfilFuncionario.Administrador, DataCadastro = new DateTime(2022, 1, 10), UltimoAcesso = DateTime.Now, Ativo = true };
        var acoes = new[] { new Atividade { DataHora = DateTime.Today.AddHours(0.27), Descricao = "Imprimiu etiquetas · 12 etiquetas" }, new Atividade { DataHora = DateTime.Today.AddHours(0.2), Descricao = "Padronizou etiquetas · Tag Loja 1402" } };
        var m = Path.Combine(pasta, "perfil-matheus-app.png");
        var l = Path.Combine(pasta, "perfil-lucas-app.png");
        Capturador.SalvarJanela(() => new PerfilFuncionarioWindow(Matheus(), null, true, 0, 0, acoes, () => { }), m);
        Capturador.SalvarJanela(() => new PerfilFuncionarioWindow(lucas, null, true, 713000, 120500, Array.Empty<Atividade>(), () => { }), l);
        Assert.True(new FileInfo(m).Length > 5000);
    }
}
