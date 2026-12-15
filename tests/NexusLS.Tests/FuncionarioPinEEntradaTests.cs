using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Tests.Infra;

namespace NexusLS.Tests;

/// <summary>8.23: entrar só com o PIN (3 a 8 números, único) e a tela de entrada de cada funcionário.</summary>
[Collection("OperadorAtual")]
public sealed class FuncionarioPinEEntradaTests : IDisposable
{
    private readonly BancoDeTeste _banco = new();
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "nexus-pin-entrada-" + Guid.NewGuid().ToString("N"));
    private readonly FuncionarioService _servico;
    private DateTime _agora = new(2026, 12, 15, 9, 0, 0);

    public FuncionarioPinEEntradaTests() => _servico = new FuncionarioService(_banco.Fabrica, () => _agora,
        new NexusLS.Core.Seguranca.TentativasLoginStore(Path.Combine(_pasta, "t.json")));

    public void Dispose() { OperadorAtual.Nome = null; _banco.Dispose(); try { Directory.Delete(_pasta, true); } catch (Exception) { } }

    [Fact]
    public async Task O_PIN_sozinho_acha_o_funcionario_e_anota_o_ultimo_acesso()
    {
        await _servico.CriarPrimeiroAdministradorAsync("Lucas", "1111");
        await _servico.CadastrarAsync(new DadosFuncionario("Bruno", PerfilFuncionario.Vendedor), "123"); // PIN simples vale

        var f = await _servico.AutenticarPinAsync("123");
        Assert.Equal("Bruno", f.Nome);
        Assert.Equal(_agora, f.UltimoAcesso);
        Assert.Equal("Lucas", (await _servico.AutenticarPinAsync("1111")).Nome);
    }

    [Fact]
    public async Task PIN_errado_nao_entra_e_cinco_erros_bloqueiam_a_tela_toda()
    {
        await _servico.CriarPrimeiroAdministradorAsync("Lucas", "1111");
        for (var i = 0; i < FuncionarioService.MaxTentativas; i++)
            await Assert.ThrowsAsync<RegraDeNegocioException>(() => _servico.AutenticarPinAsync("9999"));
        var bloqueado = await Assert.ThrowsAsync<RegraDeNegocioException>(() => _servico.AutenticarPinAsync("1111"));
        Assert.Contains("Aguarde", bloqueado.Message);
        _agora = _agora.AddSeconds(31);
        Assert.Equal("Lucas", (await _servico.AutenticarPinAsync("1111")).Nome);
    }

    [Fact]
    public async Task Dois_funcionarios_nao_podem_ter_o_mesmo_PIN()
    {
        await _servico.CriarPrimeiroAdministradorAsync("Lucas", "1111");
        var ana = await _servico.CadastrarAsync(new DadosFuncionario("Ana", PerfilFuncionario.Vendedor), "2222");
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => _servico.CadastrarAsync(new DadosFuncionario("Bia", PerfilFuncionario.Vendedor), "1111"));
        var ex = await Assert.ThrowsAsync<RegraDeNegocioException>(() => _servico.DefinirPinAsync(ana.Id, "1111"));
        Assert.Contains("outro funcionário", ex.Message);
        await _servico.DefinirPinAsync(ana.Id, "2222"); // o próprio PIN continua valendo
    }

    [Fact]
    public async Task O_PIN_aceita_de_3_a_8_numeros()
    {
        await _servico.CriarPrimeiroAdministradorAsync("Lucas", "1111");
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => _servico.CadastrarAsync(new DadosFuncionario("Ana", PerfilFuncionario.Vendedor), "12"));
        await Assert.ThrowsAsync<RegraDeNegocioException>(() => _servico.CadastrarAsync(new DadosFuncionario("Ana", PerfilFuncionario.Vendedor), "123456789"));
        await _servico.CadastrarAsync(new DadosFuncionario("Ana", PerfilFuncionario.Vendedor), "12345678");
    }

    [Fact]
    public async Task A_tela_de_entrada_fica_guardada_e_so_muda_quando_pedido()
    {
        await _servico.CriarPrimeiroAdministradorAsync("Lucas", "1111");
        var m = await _servico.CadastrarAsync(new DadosFuncionario("Matheus", PerfilFuncionario.Personalizado, Permissao.Estoque, "Etiquetas", Entrada: "etiquetas"), "321");
        Assert.Equal("etiquetas", m.EntradaPadrao);

        await _servico.EditarAsync(m.Id, new DadosFuncionario("Matheus", PerfilFuncionario.Personalizado, Permissao.Estoque, "Etiquetas", "(13) 99100-0006")); // Entrada nula = não mexe
        Assert.Equal("etiquetas", (await _servico.AutenticarPinAsync("321")).EntradaPadrao);

        await _servico.EditarAsync(m.Id, new DadosFuncionario("Matheus", PerfilFuncionario.Personalizado, Permissao.Estoque, Entrada: "inicio"));
        Assert.Null((await _servico.AutenticarPinAsync("321")).EntradaPadrao);
    }
}
