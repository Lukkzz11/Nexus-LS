using NexusLS.Core.Services;
using NexusLS.Core.Sincronizacao;
using NexusLS.Core.Sincronizacao.Firebase;

namespace NexusLS.Core.Importacao.Erp;

/// <summary>O que uma sincronização pedida pelo usuário fez (texto pronto para mostrar).</summary>
public sealed record ResultadoSincronizacaoNuvem(string Texto, bool Falhou, int Enviados, int Recebidos);

/// <summary>
/// Sincronizar com a nuvem quando o usuário pede (ao abrir o programa, no botão do Estoque ou depois de salvar um cadastro):
/// primeiro envia o que é daqui, depois traz o que mudou lá. Não fica vigiando a nuvem (cada pergunta custa leitura no Firebase).
/// Respeita as mesmas travas da busca automática: precisa de conexão completa, de login aberto e de uma primeira busca manual
/// (que guarda a cópia de segurança). Anota o resultado nas linhas "Último envio" e "Última busca" da tela de conexão.
/// </summary>
public sealed class SincronizadorNuvem
{
    private readonly Func<ConfiguracaoErp> _config;
    private readonly Func<CancellationToken, Task<EnviadorErp?>> _criarEnviador;
    private readonly Func<CancellationToken, Task<ImportadorErp?>> _criarImportador;
    private readonly Func<CancellationToken, Task<bool>> _temPontoDePartida;
    private readonly EnvioErpAutomatico _envio;
    private readonly ImportacaoErpAutomatica _busca;
    private readonly SemaphoreSlim _trava = new(1, 1);

    public SincronizadorNuvem(Func<ConfiguracaoErp> config, Func<CancellationToken, Task<EnviadorErp?>> criarEnviador,
        Func<CancellationToken, Task<ImportadorErp?>> criarImportador, Func<CancellationToken, Task<bool>> temPontoDePartida,
        EnvioErpAutomatico envio, ImportacaoErpAutomatica busca)
    {
        _config = config;
        _criarEnviador = criarEnviador;
        _criarImportador = criarImportador;
        _temPontoDePartida = temPontoDePartida;
        _envio = envio;
        _busca = busca;
    }

    /// <summary>A nuvem está ligada e completa neste PC (para decidir se vale perguntar "Sincronizar?").</summary>
    public bool Disponivel
    {
        get { var c = _config(); return c.EstaCompleta && (c.Recebe || c.GravacaoAtivada); }
    }

    public async Task<ResultadoSincronizacaoNuvem> SincronizarAsync(bool receber = true, bool enviar = true, IProgress<string>? progresso = null, CancellationToken ct = default)
    {
        var cfg = _config();
        if (!cfg.EstaCompleta) return new("A nuvem não está configurada neste PC.", true, 0, 0);
        if (!await _trava.WaitAsync(0, ct)) return new("Já estou sincronizando. Espere terminar.", false, 0, 0);
        int enviados = 0, recebidos = 0;
        var partes = new List<string>();
        var falhou = false;
        try
        {
            var enviador = await _criarEnviador(ct);
            if (enviador is null)
            {
                _envio.Registrar("Envio parado: o login do Firebase caiu. Entre de novo (e-mail e senha ou Google).", true);
                _busca.Registrar("Busca parada: o login do Firebase caiu. Entre de novo (e-mail e senha ou Google).", true);
                return new("O login do Firebase caiu. Abra Conexão com a nuvem › Firebase e entre de novo.", true, 0, 0);
            }

            if (enviar && cfg.GravacaoAtivada && !cfg.ModoTeste)
            {
                progresso?.Report("Enviando o que foi feito neste PC...");
                try
                {
                    var r = await enviador.EnviarAsync(ct);
                    _envio.Registrar(r.Resumo, r.Falhas.Count > 0);
                    enviados = r.Vendas + r.Clientes + r.Produtos + r.Cancelamentos + r.Outros;
                    partes.Add(r.Falhas.Count > 0 ? $"envio com problema: {r.Falhas[0]}" : enviados == 0 ? "nada de novo para enviar" : $"{enviados} enviado(s)");
                    falhou |= r.Falhas.Count > 0;
                }
                catch (Exception ex) when (ex is RegraDeNegocioException or FalhaDestinoException or FalhaLoginException)
                {
                    _envio.Registrar("Não consegui enviar: " + ex.Message, true);
                    partes.Add("não consegui enviar: " + ex.Message);
                    falhou = true;
                }
                catch (Exception ex) when (ex is Microsoft.EntityFrameworkCore.DbUpdateException or InvalidOperationException)
                {
                    // erro ao gravar no banco daqui: mostra o motivo de verdade (o texto padrão só manda "ver a exceção interna") e deixa o receber seguir
                    var motivo = MotivoReal(ex);
                    NexusLS.Core.Diagnostico.RegistroDeLog.Falha("enviar à nuvem (banco local)", ex);
                    _envio.Registrar("Não consegui enviar: " + motivo, true);
                    partes.Add("não consegui enviar (banco): " + motivo);
                    falhou = true;
                }
            }
            else if (enviar && cfg.ModoTeste) partes.Add("modo teste ligado: nada foi enviado");

            if (receber && cfg.Recebe)
            {
                if (!await _temPontoDePartida(ct))
                {
                    _busca.Registrar("Busca parada: clique uma vez em \"Trazer dados agora\" (ela guarda uma cópia de segurança) e depois fica sozinha.", true);
                    partes.Add("falta a primeira busca (\"Trazer dados agora\")");
                    falhou = true;
                }
                else if (await ImportadorErp.TravaImportacao.WaitAsync(0, ct))
                {
                    try
                    {
                        progresso?.Report("Trazendo o que mudou na nuvem...");
                        var importador = await _criarImportador(ct);
                        if (importador is null) { partes.Add("login caiu na busca"); falhou = true; }
                        else
                        {
                            var r = await importador.ImportarAsync(ct);
                            recebidos = r.Novos + r.Atualizados;
                            _busca.Registrar(recebidos == 0 ? "Tudo em dia, nada de novo no Firebase." : $"Veio do Firebase: {r.Novos} novo(s), {r.Atualizados} atualizado(s).", false);
                            partes.Add(recebidos == 0 ? "nada de novo na nuvem" : $"{recebidos} recebido(s)");
                        }
                    }
                    catch (Exception ex) when (ex is RegraDeNegocioException or FalhaDestinoException or FalhaLoginException)
                    {
                        _busca.Registrar("Não consegui buscar: " + ex.Message, true);
                        partes.Add("não consegui buscar: " + ex.Message);
                        falhou = true;
                    }
                    catch (Exception ex) when (ex is Microsoft.EntityFrameworkCore.DbUpdateException or InvalidOperationException)
                    {
                        var motivo = MotivoReal(ex);
                        NexusLS.Core.Diagnostico.RegistroDeLog.Falha("buscar na nuvem (banco local)", ex);
                        _busca.Registrar("Não consegui buscar: " + motivo, true);
                        partes.Add("não consegui buscar (banco): " + motivo);
                        falhou = true;
                    }
                    finally { ImportadorErp.TravaImportacao.Release(); }
                }
                else partes.Add("já há uma busca em andamento");
            }
        }
        finally { _trava.Release(); }

        var texto = partes.Count == 0 ? "Nada a sincronizar." : "Sincronizado: " + string.Join("; ", partes) + ".";
        return new(texto, falhou, enviados, recebidos);
    }

    /// <summary>A causa de verdade: desce até a exceção mais interna (o texto do Entity Framework só manda "ver a exceção interna").</summary>
    public static string MotivoReal(Exception ex)
    {
        var e = ex;
        while (e.InnerException is not null) e = e.InnerException;
        return e.Message.Length > 220 ? e.Message[..220] : e.Message;
    }
}
