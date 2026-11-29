using System.IO;
using NexusLS.App.Views;

namespace NexusLS.App.Tests;

public class TelaDoClienteTests
{
    [Fact]
    public void A_tela_do_cliente_nao_mostra_custo_cliente_nem_divida()
    {
        var pasta = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(pasta, "src"))) pasta = Path.GetDirectoryName(pasta)!;
        var xaml = File.ReadAllText(Path.Combine(pasta, "src", "NexusLS.App", "Views", nameof(TelaDoClienteWindow) + ".xaml"));

        foreach (var proibido in new[] { "Custo", "ClienteFixo", "SucessoDetalhe", "Divida", "Caixa", "TwoWay" })
            Assert.DoesNotContain("Binding " + proibido, xaml);
    }
}
