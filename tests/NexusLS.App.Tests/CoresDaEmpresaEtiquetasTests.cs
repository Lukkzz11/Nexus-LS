using System.Windows;
using System.Windows.Media;
using NexusLS.Core.Services;
using Tema = NexusLS.BarTender.Aparencia.GerenciadorDeTema;

namespace NexusLS.App.Tests;

/// <summary>O Nexus Etiquetas usa as mesmas cores da empresa do Nexus LS, no claro e no escuro.</summary>
public sealed class CoresDaEmpresaEtiquetasTests : IDisposable
{
    public void Dispose() => Capturador.Rodar(() => { Tema.DefinirCores(CoresDaEmpresa.Padrao); Tema.Aplicar(false); });

    private static string Cor(string chave) => ((SolidColorBrush)Application.Current.FindResource(chave)).Color.ToString().Replace("#FF", "#");

    [Fact]
    public void Cores_da_empresa_trocam_os_pinceis_do_Etiquetas_e_o_padrao_volta()
    {
        Capturador.Rodar(() =>
        {
            Tema.Aplicar(false);
            var primariaPadrao = Cor("CorPrimaria"); var menuPadrao = Cor("CorMenu");

            Tema.DefinirCores(new CoresDaEmpresa("#DB2777", "#0B1F3F", ""));
            Assert.Equal("#DB2777", Cor("CorPrimaria"));
            Assert.Equal("#0B1F3F", Cor("CorMenu"));

            Tema.Aplicar(true);
            Assert.NotEqual("#DB2777", Cor("CorPrimaria"));
            Assert.Equal("#0B1F3F", Cor("CorMenu"));
            Assert.Equal("#10151D", Cor("CorFundo"));

            Tema.Aplicar(false);
            Tema.DefinirCores(CoresDaEmpresa.Padrao);
            Assert.Equal(primariaPadrao, Cor("CorPrimaria"));
            Assert.Equal(menuPadrao, Cor("CorMenu"));
        });
    }
}
