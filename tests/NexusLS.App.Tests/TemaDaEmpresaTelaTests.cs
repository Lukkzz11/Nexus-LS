using System.IO;
using System.Windows;
using System.Windows.Media;
using NexusLS.App.Aparencia;
using NexusLS.App.ViewModels;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.App.Tests;

/// <summary>Cores da empresa: valem nos pincéis do programa, no claro e no escuro, e voltam ao padrão.</summary>
public sealed class TemaDaEmpresaTelaTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly string _arquivo = Path.Combine(Path.GetTempPath(), "pref-cores-" + Guid.NewGuid().ToString("N") + ".json");

    public void Dispose()
    {
        Capturador.Rodar(() => { GerenciadorDeTema.DefinirCores(CoresDaEmpresa.Padrao); GerenciadorDeTema.Aplicar(false); });
        _banco.Dispose();
        if (File.Exists(_arquivo)) File.Delete(_arquivo);
    }

    private static string Cor(string chave) => ((SolidColorBrush)Application.Current.FindResource(chave)).Color.ToString().Replace("#FF", "#");

    [Fact]
    public void Cores_da_empresa_trocam_os_pinceis_no_claro_e_no_escuro_e_o_padrao_volta()
    {
        Capturador.Rodar(() =>
        {
            GerenciadorDeTema.Aplicar(false);
            var primariaPadrao = Cor("CorPrimaria"); var menuPadrao = Cor("CorMenu"); var pilarPadrao = Cor("CorMenuPilar"); var ativoPadrao = Cor("CorMenuAtivoTexto");

            GerenciadorDeTema.DefinirCores(new CoresDaEmpresa("#DB2777", "#0B1F3F", ""));
            Assert.Equal("#DB2777", Cor("CorPrimaria"));
            Assert.Equal("#0B1F3F", Cor("CorMenu"));

            GerenciadorDeTema.Aplicar(true);
            Assert.NotEqual("#DB2777", Cor("CorPrimaria"));   // no escuro a cor sobe um pouco
            Assert.Equal("#0B1F3F", Cor("CorMenu"));
            Assert.Equal("#10151D", Cor("CorFundo"));          // o fundo escuro do Nexus continua

            GerenciadorDeTema.Aplicar(false);
            GerenciadorDeTema.DefinirCores(CoresDaEmpresa.Padrao);
            Assert.Equal(primariaPadrao, Cor("CorPrimaria"));
            Assert.Equal(menuPadrao, Cor("CorMenu"));
            Assert.Equal(pilarPadrao, Cor("CorMenuPilar"));      // a barrinha do menu volta ao azul (antes ficava na cor do tema anterior)
            Assert.Equal(ativoPadrao, Cor("CorMenuAtivoTexto"));
        });
    }

    [Fact]
    public void Tela_de_aparencia_aplica_na_hora_guarda_e_restaura()
    {
        var config = new ConfiguracaoService(_banco.Fabrica);
        var vm = new ConfiguracoesViewModel(config, new CupomService(_banco.Fabrica, config, new ImpressoraDeMentira()));
        var store = new PreferenciasStore(_arquivo);
        var aplicadas = new List<CoresDaEmpresa>();
        vm.AoMudarCores = aplicadas.Add;
        vm.UsarPreferencias(store, _ => { }, null, Path.GetTempPath());

        Assert.Equal(6, vm.TemasProntos.Count);
        Assert.True(vm.TemasProntos[0].Escolhido);                       // nasce no padrão do Nexus
        Assert.Equal("Cores boas: os textos ficam legíveis no claro e no escuro.", vm.AvisosDeCor.Single().Texto);

        var rosa = vm.TemasProntos.Single(t => t.Tema.Id == "rosa");
        vm.EscolherTemaProntoCommand.Execute(rosa);
        Assert.Equal(new CoresDaEmpresa("#DB2777", "#0B1F3F", ""), aplicadas.Last());
        Assert.True(rosa.Escolhido); Assert.False(vm.TemasProntos[0].Escolhido); Assert.False(vm.TemaPersonalizado);
        Assert.Equal("#DB2777", store.Carregar().CorPrincipal);          // ficou guardado

        var antes = aplicadas.Count;
        vm.CorPrincipal = "#DB27";                                       // digitando pela metade: nada muda
        Assert.Equal(antes, aplicadas.Count);
        vm.CorPrincipal = "#7C3AED";
        Assert.True(vm.TemaPersonalizado);   // roxo com o menu do rosa não é nenhum tema pronto
        Assert.Equal("#7C3AED", aplicadas.Last().Principal);

        vm.FundoPersonalizado = true;
        Assert.Equal("#FBEFF4", aplicadas.Last().Fundo);
        Assert.True(vm.TemaPersonalizado);

        vm.RestaurarCoresPadraoCommand.Execute(null);
        Assert.True(aplicadas.Last().EhPadrao);
        Assert.Equal("", store.Carregar().CorPrincipal);
    }

    [Fact]
    public void Codigo_do_tema_copia_e_cola_e_recusa_texto_qualquer()
    {
        var config = new ConfiguracaoService(_banco.Fabrica);
        var vm = new ConfiguracoesViewModel(config, new CupomService(_banco.Fabrica, config, new ImpressoraDeMentira()));
        var store = new PreferenciasStore(_arquivo);
        var aplicadas = new List<CoresDaEmpresa>();
        string copiado = "";
        vm.AoMudarCores = aplicadas.Add;
        vm.CopiarTexto = t => copiado = t;
        vm.LerTextoCopiado = () => copiado;
        vm.UsarPreferencias(store, _ => { }, null, Path.GetTempPath());

        vm.EscolherTemaProntoCommand.Execute(vm.TemasProntos.Single(t => t.Tema.Id == "vinho"));
        vm.CopiarCodigoDoTemaCommand.Execute(null);
        Assert.StartsWith("NEXUS-TEMA:#A21D3C:#2A0F18", copiado);

        vm.RestaurarCoresPadraoCommand.Execute(null);
        vm.ColarCodigoDoTemaCommand.Execute(null);
        Assert.Equal("#A21D3C", aplicadas.Last().Principal);

        copiado = "qualquer coisa";
        vm.ColarCodigoDoTemaCommand.Execute(null);
        Assert.True(vm.MensagemCoresEhErro);
    }
}
