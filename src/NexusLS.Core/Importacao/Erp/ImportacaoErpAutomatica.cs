using NexusLS.Core.Services;
using NexusLS.Core.Sincronizacao;
using NexusLS.Core.Sincronizacao.Firebase;

namespace NexusLS.Core.Importacao.Erp;

/// <summary>
/// Traz do ERP, sozinho, o que mudou lá (outro PC vendeu, estoque, clientes, produtos). Junto com o <see cref="EnvioErpAutomatico"/>
/// deixa os dois computadores no mesmo banco, ao vivo. Regras de segurança:
/// só age com a sincronização ligada, com a conta do ERP aberta e DEPOIS de uma importação manual (que faz a cópia de segurança e
/// marca o ponto de partida: sem isso uma importação inteira rodaria sozinha); lê só o que mudou desde a última vez; no máximo uma vez por
/// <see cref="Intervalo"/>; e nunca junto com outra importação.
/// </summary>
public sealed class ImportacaoErpAutomatica
{
    private readonly Func<ConfiguracaoErp> _config;
    private readonly Func<CancellationToken, Task<ImportadorErp?>> _criarImportador;
    private readonly Func<CancellationToken, Task<bool>> _temPontoDePartida;
    private readonly Func<DateTime> _agora;
    private DateTime _ultimaTentativa = DateTime.MinValue;

    public TimeSpan Intervalo { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>De quanto em quanto tempo a busca traz TUDO (caixa, pedidos, financeiro, fábrica). Nas outras vezes só produtos, clientes e vendas.</summary>
    public TimeSpan CompletaACada { get; init; } = TimeSpan.FromMinutes(10);
    private DateTime _ultimaCompleta = DateTime.MinValue;

    /// <summary>A última mensagem da busca automática (para mostrar na tela de conexão). Nula antes da primeira.</summary>
    public string? Ultima { get; private set; }

    /// <summary>Quando (hora deste computador) foi a última tentativa de busca.</summary>
    public DateTime? UltimaEm { get; private set; }

    /// <summary>A última busca falhou ou está parada (a tela mostra em vermelho e com o motivo).</summary>
    public bool UltimaFalhou { get; private set; }

    /// <summary>Anota o resultado (também usado pela sincronização pedida pelo usuário, para a tela mostrar a última busca).</summary>
    public void Registrar(string mensagem, bool falhou)
    {
        if (falhou && mensagem != Ultima) NexusLS.Core.Diagnostico.RegistroDeLog.Aviso("Busca no Firebase: " + mensagem); // uma vez por motivo
        Ultima = mensagem;
        UltimaEm = DateTime.Now;
        UltimaFalhou = falhou;
    }

    public ImportacaoErpAutomatica(Func<ConfiguracaoErp> config, Func<CancellationToken, Task<ImportadorErp?>> criarImportador,
        Func<CancellationToken, Task<bool>> temPontoDePartida, Func<DateTime>? agora = null)
    {
        _config = config;
        _criarImportador = criarImportador;
        _temPontoDePartida = temPontoDePartida;
        _agora = agora ?? (() => DateTime.UtcNow);
    }

    /// <summary>Busca agora se já passou o intervalo e tudo está pronto. Nulo = nada a fazer ou não foi possível.</summary>
    public async Task<ResultadoImportacaoErp?> TentarAsync(CancellationToken ct = default)
    {
        var cfg = _config();
        if (!cfg.Recebe || !cfg.EstaCompleta || !cfg.BuscarSozinho) return null; // por padrão o PC não fica vigiando a nuvem: busca quando o usuário pede
        if (_agora() - _ultimaTentativa < Intervalo) return null;
        if (!await ImportadorErp.TravaImportacao.WaitAsync(0, ct)) return null; // há uma importação em andamento
        try
        {
            _ultimaTentativa = _agora();
            if (!await _temPontoDePartida(ct))
            {
                Registrar("Busca parada: clique uma vez em \"Trazer dados agora\" (ela guarda uma cópia de segurança) e depois fica sozinha.", falhou: true);
                return null;
            }
            var importador = await _criarImportador(ct);
            if (importador is null) { Registrar("Busca parada: o login do Firebase caiu. Entre de novo (e-mail e senha ou Google).", falhou: true); return null; }

            var completa = _agora() - _ultimaCompleta >= CompletaACada;
            var r = await importador.ImportarAsync(ct, null, soEssenciais: !completa);
            if (completa) _ultimaCompleta = _agora();
            Registrar(r.Novos + r.Atualizados == 0 ? "Tudo em dia, nada de novo no Firebase." : $"Veio do Firebase: {r.Novos} novo(s), {r.Atualizados} atualizado(s).", falhou: false);
            return r;
        }
        catch (Exception ex) when (ex is RegraDeNegocioException or FalhaDestinoException or FalhaLoginException)
        {
            Registrar("Não consegui buscar: " + ex.Message, falhou: true);
            return null;
        }
        finally { ImportadorErp.TravaImportacao.Release(); }
    }
}
