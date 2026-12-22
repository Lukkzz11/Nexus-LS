using NexusLS.Core.Models;

namespace NexusLS.Movel.Celular;

/// <summary>
/// Quem está usando o celular. É uma cópia de quem estava logado no Nexus do PC quando o QR foi gerado
/// (docs/NEXUS_MOBILE.md 24.8, decisão 3). Sem login ativo no PC, é o dono com tudo liberado.
/// </summary>
/// <param name="FuncionarioId">Id do funcionário; null = login desligado no PC (o dono).</param>
/// <param name="Nome">Nome mostrado no celular e gravado como operador nas gravações.</param>
/// <param name="Permissoes">O que pode fazer. O celular nunca ganha mais do que a pessoa tinha no PC.</param>
public sealed record PessoaDoCelular(int? FuncionarioId, string Nome, Permissao Permissoes)
{
    public static PessoaDoCelular Dono(string? nome = null) =>
        new(null, string.IsNullOrWhiteSpace(nome) ? "Dono" : nome!, Core.Models.Permissoes.Todas);

    public bool Pode(Permissao p) => (Permissoes & p) == p;

    /// <summary>Tem pelo menos uma das permissões.</summary>
    public bool PodeAlguma(Permissao p) => (Permissoes & p) != 0;
}

/// <summary>
/// O Nexus do PC diz ao servidor quem está logado agora. Implementado no App
/// (NexusLS.App/Celular/ServidorCelularNoNexus.cs) a partir de Sessao.Atual; nos testes, um valor fixo.
/// </summary>
public interface IOrigemDaPessoa
{
    /// <summary>Pessoa logada no PC agora, ou null se o PC está na tela de entrada (ninguém logado com login ativo).</summary>
    PessoaDoCelular? PessoaAtual();
}
