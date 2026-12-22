using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace NexusLS.Movel.Celular;

/// <summary>Um celular conectado. O Id vai no cookie; o resto fica só no PC.</summary>
public sealed class SessaoCelular
{
    internal SessaoCelular(string id, PessoaDoCelular pessoa, string aparelho, DateTime entrou)
    {
        Id = id;
        Pessoa = pessoa;
        Aparelho = aparelho;
        Entrou = entrou;
        UltimoContato = entrou;
    }

    public string Id { get; }
    public PessoaDoCelular Pessoa { get; }
    /// <summary>Descrição curta do aparelho (tirada do User-Agent), para a lista "Celulares conectados" no PC.</summary>
    public string Aparelho { get; }
    public DateTime Entrou { get; }
    public DateTime UltimoContato { get; internal set; }
}

/// <summary>
/// Celulares conectados. Vários ao mesmo tempo (decisão 2). Sem contato por 15 minutos a sessão some
/// (decisão 1). Tudo fica em memória: fechar o Nexus desconecta todo mundo.
/// </summary>
public sealed class SessoesCelular
{
    public const string NomeDoCookie = "nexus_celular";
    public static readonly TimeSpan InatividadePadrao = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<string, SessaoCelular> _sessoes = new(StringComparer.Ordinal);
    private readonly Func<DateTime> _agora;
    private readonly TimeSpan _inatividade;

    public SessoesCelular(Func<DateTime>? agora = null, TimeSpan? inatividade = null)
    {
        _agora = agora ?? (() => DateTime.UtcNow);
        _inatividade = inatividade ?? InatividadePadrao;
    }

    /// <summary>Avisa o PC (lista de celulares) que alguém entrou ou saiu.</summary>
    public event Action? Mudou;

    /// <summary>Um celular entrou (para a trilha de atividades).</summary>
    public event Action<SessaoCelular>? Abriu;

    /// <summary>Um celular saiu, por qualquer motivo (Desconectar, 15 min sem contato, troca de usuário, desligar).</summary>
    public event Action<SessaoCelular>? Fechou;

    public SessaoCelular Abrir(PessoaDoCelular pessoa, string? aparelho)
    {
        var id = CodigosDeEntrada.Base64Url(RandomNumberGenerator.GetBytes(32));
        var sessao = new SessaoCelular(id, pessoa, Resumir(aparelho), _agora());
        _sessoes[id] = sessao;
        Abriu?.Invoke(sessao);
        Mudou?.Invoke();
        return sessao;
    }

    /// <summary>Confere o cookie e renova o último contato. Null se não existe ou passou de 15 min sem contato.</summary>
    public SessaoCelular? Conferir(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || !_sessoes.TryGetValue(id, out var sessao))
            return null;

        var agora = _agora();
        if (agora - sessao.UltimoContato > _inatividade)
        {
            Encerrar(id);
            return null;
        }

        sessao.UltimoContato = agora;
        return sessao;
    }

    public bool Encerrar(string? id)
    {
        if (id is null || !_sessoes.TryRemove(id, out var sessao))
            return false;
        Fechou?.Invoke(sessao);
        Mudou?.Invoke();
        return true;
    }

    /// <summary>Derruba os celulares abertos por um funcionário (ele saiu ou trocou de usuário no PC).</summary>
    public void EncerrarDaPessoa(int? funcionarioId)
    {
        var algum = false;
        foreach (var s in _sessoes.Values.Where(s => s.Pessoa.FuncionarioId == funcionarioId).ToList())
        {
            if (!_sessoes.TryRemove(s.Id, out _))
                continue;
            algum = true;
            Fechou?.Invoke(s);
        }
        if (algum)
            Mudou?.Invoke();
    }

    public void EncerrarTodas()
    {
        if (_sessoes.IsEmpty)
            return;
        var todas = _sessoes.Values.ToList();
        _sessoes.Clear();
        foreach (var s in todas)
            Fechou?.Invoke(s);
        Mudou?.Invoke();
    }

    /// <summary>Celulares ainda dentro dos 15 minutos (para a tela do PC). Também limpa os vencidos.</summary>
    public IReadOnlyList<SessaoCelular> Conectadas()
    {
        var agora = _agora();
        foreach (var s in _sessoes.Values.Where(s => agora - s.UltimoContato > _inatividade).ToList())
            Encerrar(s.Id);
        return _sessoes.Values.OrderBy(s => s.Entrou).ToList();
    }

    /// <summary>"Android 14 · Chrome", "iPhone · Safari": o suficiente para o dono reconhecer o aparelho na lista.</summary>
    internal static string Resumir(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
            return "Celular";

        var ua = userAgent;
        var sistema = "Celular";
        var android = System.Text.RegularExpressions.Regex.Match(ua, @"Android (\d+)");
        if (android.Success) sistema = "Android " + android.Groups[1].Value;
        else if (ua.Contains("iPhone", StringComparison.OrdinalIgnoreCase)) sistema = "iPhone";
        else if (ua.Contains("iPad", StringComparison.OrdinalIgnoreCase)) sistema = "iPad";
        else if (ua.Contains("Windows", StringComparison.OrdinalIgnoreCase)) sistema = "Windows";
        else if (ua.Contains("Macintosh", StringComparison.OrdinalIgnoreCase)) sistema = "Mac";

        var navegador =
            ua.Contains("Edg", StringComparison.Ordinal) ? "Edge" :
            ua.Contains("SamsungBrowser", StringComparison.Ordinal) ? "Samsung Internet" :
            ua.Contains("Firefox", StringComparison.Ordinal) || ua.Contains("FxiOS", StringComparison.Ordinal) ? "Firefox" :
            ua.Contains("Chrome", StringComparison.Ordinal) || ua.Contains("CriOS", StringComparison.Ordinal) ? "Chrome" :
            ua.Contains("Safari", StringComparison.Ordinal) ? "Safari" : "navegador";
        return sistema + " · " + navegador;
    }
}
