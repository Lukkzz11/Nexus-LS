using System.IO;
using NexusLS.App.Aparencia;
using NexusLS.Core.Services;
using Xunit;

namespace NexusLS.App.Tests;

/// <summary>Marca editável do menu (8.12): só aceita imagem de verdade e volta ao padrão sem nada escolhido.</summary>
public sealed class MarcaDoMenuTests
{
    [Fact]
    public void Arquivo_que_nao_e_imagem_ou_nao_existe_e_recusado()
    {
        var txt = Path.Combine(Path.GetTempPath(), "marca-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(txt, "oi");
        try
        {
            Assert.Throws<RegraDeNegocioException>(() => MarcaDoMenu.GuardarLogo(txt));
            Assert.Throws<RegraDeNegocioException>(() => MarcaDoMenu.GuardarLogo(txt + ".nao-existe"));
            var falsa = Path.ChangeExtension(txt, ".png"); // extensão de imagem, conteúdo que não é
            File.WriteAllText(falsa, "isto não é um PNG");
            try { Assert.Throws<RegraDeNegocioException>(() => Capturador.Rodar(() => MarcaDoMenu.GuardarLogo(falsa))); }
            finally { File.Delete(falsa); }
        }
        finally { File.Delete(txt); }
    }

    [Fact]
    public void Sem_nada_escolhido_vale_o_padrao_do_nexus()
    {
        Capturador.Rodar(() => MarcaDoMenu.Aplicar(new Preferencias()));
        Assert.Equal("Nexus LS", MarcaDoMenu.Nome);
        Assert.Equal("", MarcaDoMenu.Subtitulo);
        Assert.False(MarcaDoMenu.TemLogoPropria);
    }

    [Fact]
    public void Nome_e_subtitulo_escolhidos_valem_e_logo_que_sumiu_volta_ao_padrao()
    {
        Capturador.Rodar(() => MarcaDoMenu.Aplicar(new Preferencias { MarcaNome = "  Life Surf ", MarcaSubtitulo = "Loja Centro", MarcaLogo = "logo-que-nao-existe.png" }));
        Assert.Equal("Life Surf", MarcaDoMenu.Nome);
        Assert.Equal("Loja Centro", MarcaDoMenu.Subtitulo);
        Assert.False(MarcaDoMenu.TemLogoPropria);
        Capturador.Rodar(() => MarcaDoMenu.Aplicar(new Preferencias()));
    }
}
