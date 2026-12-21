using NexusLS.BarTender.Models.Designer;
using NexusLS.BarTender.ViewModels;

namespace NexusLS.App.Tests;

/// <summary>Estúdio de Etiquetas: medida digitada fora da folha não some com o item; Desfazer sempre muda alguma coisa.</summary>
public class EstudioMedidasEDesfazerTests
{
    private static (DesignerViewModel Vm, ElementoDesign El) NovoVm()
    {
        var vm = new DesignerViewModel();
        // O modelo que o Estúdio já abre (com os avisos de mudança ligados), na folha 35 × 60.
        vm.Modelo.Elementos.Clear();
        vm.Modelo.LarguraMm = 35;
        vm.Modelo.AlturaMm = 60;
        var el = new ElementoDesign { Tipo = TipoElemento.Texto, Nome = "t", X = 2, Y = 2, Largura = 20, Altura = 6 };
        vm.Modelo.Elementos.Add(el);
        return (vm, el);
    }

    [Fact]
    public void Largura_digitada_enorme_fica_no_tamanho_da_folha()
    {
        var (_, el) = NovoVm();
        el.Largura = 3028;
        el.Altura = 900;
        Assert.Equal(35, el.Largura);
        Assert.Equal(60, el.Altura);
    }

    [Fact]
    public void Posicao_fora_da_folha_volta_para_dentro()
    {
        var (_, el) = NovoVm();
        el.X = 500;
        el.Y = -500;
        Assert.Equal(34, el.X);
        Assert.Equal(-59, el.Y);
        el.X = 10;
        Assert.Equal(10, el.X); // medida normal não muda
    }

    [Fact]
    public void Item_girado_usa_a_altura_da_folha_como_limite_da_largura()
    {
        var (_, el) = NovoVm();
        el.Rotacao = 90;
        el.Largura = 3028;
        Assert.Equal(60, el.Largura);
    }

    [Fact]
    public void Clique_sem_mudar_nada_nao_vira_passo_e_desfazer_volta_a_mudanca_de_verdade()
    {
        var (vm, el) = NovoVm();
        vm.RegistrarSnapshot();
        el.X = 15;            // mudou
        vm.RegistrarSnapshot(); // clicou em outro item sem mexer
        vm.RegistrarSnapshot();
        vm.Desfazer();
        Assert.Equal(2, vm.Modelo!.Elementos[0].X); // um Desfazer só já voltou o arraste
    }
}
