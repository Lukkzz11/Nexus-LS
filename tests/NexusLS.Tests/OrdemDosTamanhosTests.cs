using NexusLS.Core.Models;

namespace NexusLS.Tests;

public class OrdemDosTamanhosTests
{
    [Fact]
    public void Tamanhos_aparecem_na_ordem_de_venda_e_nao_na_de_cadastro()
    {
        var cadastrados = new[] { "P", "M", "G", "G1", "G2", "G3", "GG", "G4", "Sem tamanho", "EGG", "G10" };

        Assert.Equal(
            new[] { "Sem tamanho", "P", "M", "G", "GG", "EGG", "G1", "G2", "G3", "G4", "G10" },
            cadastrados.OrderBy(GradesDeTamanho.Posicao));
    }

    [Fact]
    public void Numeros_vao_do_menor_para_o_maior_e_nomes_desconhecidos_ficam_no_fim_como_estavam()
    {
        Assert.Equal(new[] { "38", "40", "100", "Azul", "Único" },
            new[] { "Azul", "100", "40", "Único", "38" }.OrderBy(GradesDeTamanho.Posicao));
    }
}
