using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace NexusLS.Movel.Celular;

/// <summary>
/// Códigos que vão dentro do QR. Cada um vale UMA vez e por pouco tempo (2 min). O código leva junto
/// a pessoa que estava logada no PC quando o QR foi gerado; quem usar o código entra como ela.
/// </summary>
public sealed class CodigosDeEntrada
{
    public static readonly TimeSpan ValidadePadrao = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<string, (PessoaDoCelular Pessoa, DateTime Vence)> _codigos = new(StringComparer.Ordinal);
    private readonly Func<DateTime> _agora;
    private readonly TimeSpan _validade;

    public CodigosDeEntrada(Func<DateTime>? agora = null, TimeSpan? validade = null)
    {
        _agora = agora ?? (() => DateTime.UtcNow);
        _validade = validade ?? ValidadePadrao;
    }

    /// <summary>Gera um código novo (32 bytes aleatórios, base64url) para a pessoa.</summary>
    public string Gerar(PessoaDoCelular pessoa)
    {
        ArgumentNullException.ThrowIfNull(pessoa);
        LimparVencidos();
        var codigo = Base64Url(RandomNumberGenerator.GetBytes(32));
        _codigos[codigo] = (pessoa, _agora() + _validade);
        return codigo;
    }

    /// <summary>Usa o código: devolve a pessoa e o apaga (segunda tentativa com o mesmo código falha).</summary>
    public PessoaDoCelular? Usar(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo) || codigo.Length > 100)
            return null;
        if (!_codigos.TryRemove(codigo, out var item))
            return null;
        return item.Vence > _agora() ? item.Pessoa : null;
    }

    /// <summary>Invalida todos os códigos ainda não usados (ex.: trocou o usuário no PC).</summary>
    public void Limpar() => _codigos.Clear();

    private void LimparVencidos()
    {
        var agora = _agora();
        foreach (var par in _codigos)
            if (par.Value.Vence <= agora)
                _codigos.TryRemove(par.Key, out _);
    }

    internal static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
