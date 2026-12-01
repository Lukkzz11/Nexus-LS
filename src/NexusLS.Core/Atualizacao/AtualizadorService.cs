using NexusLS.Core.Diagnostico;
using System.Security.Cryptography;

namespace NexusLS.Core.Atualizacao;

public enum EstadoVerificacao { SemNovidade, Disponivel, SemConexao }

public record ResultadoVerificacao(EstadoVerificacao Estado, VersaoPrograma Atual, InfoVersao? Nova, string Mensagem);

/// <summary>
/// Atualizador do programa: consulta se há versão nova, baixa conferindo o arquivo (tamanho, SHA-256 e se é mesmo um
/// executável) e troca o .exe. Sem internet ou com qualquer falha na consulta, o programa segue normal e só avisa:
/// o atualizador NUNCA atrapalha o uso.
/// </summary>
public class AtualizadorService
{
    public const string SufixoDoAntigo = ".antigo";

    private readonly IFonteAtualizacao _fonte;
    private readonly string _pasta;
    private readonly VersaoPrograma _atual;

    /// <param name="pasta">Onde ficam os arquivos baixados (padrão: %LOCALAPPDATA%\NexusLS\atualizacao).</param>
    public AtualizadorService(IFonteAtualizacao fonte, string pasta, VersaoPrograma atual)
    {
        _fonte = fonte;
        _pasta = pasta;
        _atual = atual;
    }

    public VersaoPrograma Atual => _atual;

    public static string PastaPadrao() => Path.Combine(
        NexusLS.Core.Data.PastasDoUsuario.LocalAppData, "NexusLS", "atualizacao");

    public Task<ResultadoVerificacao> VerificarAsync(CancellationToken ct = default)
        => VerificarAsync(caminhoArquivoInstalado: null, ct);

    /// <summary>
    /// Consulta se há versão mais nova publicada.
    /// Se <paramref name="caminhoArquivoInstalado"/> for informado e existir, compara também a integridade SHA-256
    /// do binário instalado contra o release do Git. Se os hashes baterem, reconhece que o programa já está com
    /// os mesmos binários do Git, evitando falsos positivos de "nova versão disponível".
    /// </summary>
    public async Task<ResultadoVerificacao> VerificarAsync(string? caminhoArquivoInstalado, CancellationToken ct = default)
    {
        try
        {
            var ultima = await _fonte.UltimaAsync(ct).ConfigureAwait(false);
            if (ultima is null)
                return new ResultadoVerificacao(EstadoVerificacao.SemNovidade, _atual, null, "Você já está com a versão mais nova.");

            // 1. Verificação por integridade SHA-256 do binário:
            // Se o arquivo local informado existe e seu SHA-256 for idêntico ao do release do GitHub,
            // o programa instalado já é exatamente o binário mais recente do Git (evita falso "nova versão disponível").
            var arquivoParaConferir = caminhoArquivoInstalado;
            if (string.IsNullOrWhiteSpace(arquivoParaConferir) || !File.Exists(arquivoParaConferir))
            {
                var processoAtual = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(processoAtual) && File.Exists(processoAtual))
                {
                    arquivoParaConferir = processoAtual;
                }
            }

            if (!string.IsNullOrWhiteSpace(arquivoParaConferir) && File.Exists(arquivoParaConferir) && !string.IsNullOrWhiteSpace(ultima.Sha256))
            {
                try
                {
                    var hashLocal = await Sha256DoArquivoAsync(arquivoParaConferir, ct).ConfigureAwait(false);
                    if (string.Equals(hashLocal, ultima.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        return new ResultadoVerificacao(
                            EstadoVerificacao.SemNovidade,
                            ultima.Versao,
                            null,
                            $"Você já está com a versão mais recente instalada (v{ultima.Versao} sincronizada com o GitHub).");
                    }
                }
                catch (Exception erro)
                {
                    // Falha ao ler ou calcular hash não bloqueia o fluxo principal
                    RegistroDeLog.Falha("conferir o programa instalado", erro);
                }
            }

            // 2. Verificação tradicional por número de versão
            if (ultima.Versao <= _atual)
                return new ResultadoVerificacao(EstadoVerificacao.SemNovidade, _atual, null, "Você já está com a versão mais nova.");

            return new ResultadoVerificacao(EstadoVerificacao.Disponivel, _atual, ultima, $"Versão {ultima.Versao} disponível.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or OperationCanceledException or IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            return new ResultadoVerificacao(EstadoVerificacao.SemConexao, _atual, null,
                "Não foi possível consultar as atualizações agora (sem internet ou o serviço não respondeu). Tente de novo mais tarde.");
        }
    }

    /// <summary>
    /// Baixa a versão e só devolve o caminho se o arquivo passou em todas as conferências. Se algo falha o arquivo
    /// parcial é apagado e nada muda no programa.
    /// </summary>
    public Task<string> BaixarAsync(InfoVersao versao, IProgress<double>? progresso, CancellationToken ct)
        => BaixarAsync(versao, progresso, "NexusLS", ct);

    /// <summary>
    /// Baixa a versão e só devolve o caminho se o arquivo passou em todas as conferências. Permite definir o prefixo do nome do arquivo.
    /// </summary>
    public async Task<string> BaixarAsync(InfoVersao versao, IProgress<double>? progresso = null, string prefixoArquivo = "NexusLS", CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(versao.Sha256))
            throw new RegraDeAtualizacaoException("Esta versão não traz a assinatura de conferência (SHA-256) e por segurança não será instalada.");

        Directory.CreateDirectory(_pasta);
        var final = Path.Combine(_pasta, $"{prefixoArquivo}-{versao.Versao}.exe");
        var parcial = final + ".parte";
        ApagarSilencioso(parcial);
        ApagarSilencioso(final);

        try
        {
            await using (var arquivo = new FileStream(parcial, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var relatorio = progresso is null || versao.Tamanho <= 0
                    ? null
                    : new Progress<long>(bytes => progresso.Report(Math.Min(1.0, (double)bytes / versao.Tamanho)));
                await _fonte.BaixarAsync(versao, arquivo, relatorio, ct).ConfigureAwait(false);
            }

            var info = new FileInfo(parcial);
            if (versao.Tamanho > 0 && info.Length != versao.Tamanho)
                throw new RegraDeAtualizacaoException($"O arquivo veio incompleto ({info.Length} de {versao.Tamanho} bytes). Tente de novo.");
            if (!ParecePrograma(parcial))
                throw new RegraDeAtualizacaoException("O arquivo baixado não é um programa válido e foi descartado.");

            var hash = await Sha256DoArquivoAsync(parcial, ct).ConfigureAwait(false);
            if (!string.Equals(hash, versao.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new RegraDeAtualizacaoException("O arquivo baixado não confere com a assinatura (SHA-256) da versão e foi descartado. Nada foi instalado.");

            File.Move(parcial, final, overwrite: true);
            progresso?.Report(1.0);
            return final;
        }
        catch
        {
            ApagarSilencioso(parcial);
            ApagarSilencioso(final);
            throw;
        }
    }

    /// <summary>
    /// Troca o executável: o Windows não deixa apagar nem sobrescrever um programa em uso, mas deixa RENOMEAR.
    /// Primeiro o arquivo novo é COPIADO para um nome de passagem ao lado (o programa em uso continua inteiro);
    /// só no fim os dois são renomeados. Copiar direto por cima do nome certo deixava o programa pela metade
    /// por alguns segundos — e quem abrisse o Nexus nesse instante via "assets/nexus.ico não encontrado".
    /// Quem chama inicia o novo e fecha este.
    /// </summary>
    public static void TrocarExecutavel(string executavelAtual, string novo)
    {
        if (!File.Exists(novo)) throw new RegraDeAtualizacaoException("O arquivo da atualização não foi encontrado.");

        var pasta = Path.GetDirectoryName(executavelAtual);
        if (!string.IsNullOrWhiteSpace(pasta) && !Directory.Exists(pasta))
        {
            Directory.CreateDirectory(pasta);
        }

        var passagem = executavelAtual + ".novo";
        ApagarSilencioso(passagem);
        try
        {
            // Cópia demorada (o programa tem centenas de MB) feita sem tocar no programa que está no lugar.
            File.Copy(novo, passagem, overwrite: true);
            if (new FileInfo(passagem).Length != new FileInfo(novo).Length)
                throw new RegraDeAtualizacaoException("A cópia da atualização ficou incompleta. Nada foi trocado.");

            if (!File.Exists(executavelAtual))
            {
                // Instalação inicial: o novo só precisa ocupar o nome.
                File.Move(passagem, executavelAtual);
            }
            else
            {
                var antigo = executavelAtual + SufixoDoAntigo;
                ApagarSilencioso(antigo);
                File.Move(executavelAtual, antigo);
                try
                {
                    // Duas renomeações no mesmo disco: instantâneas, sem instante com arquivo pela metade.
                    File.Move(passagem, executavelAtual);
                }
                catch
                {
                    // Não conseguiu colocar o novo: devolve o programa de sempre ao lugar.
                    File.Move(antigo, executavelAtual);
                    throw;
                }
            }
        }
        finally
        {
            ApagarSilencioso(passagem);
        }
        ApagarSilencioso(novo);
    }

    /// <summary>Na abertura seguinte à atualização, apaga o programa antigo que ficou ao lado.</summary>
    public static void LimparRestos(string executavelAtual, string? pastaDownload = null)
    {
        ApagarSilencioso(executavelAtual + SufixoDoAntigo);
        ApagarSilencioso(executavelAtual + ".novo"); // sobra de uma troca interrompida no meio da cópia
        if (pastaDownload is null || !Directory.Exists(pastaDownload)) return;
        foreach (var f in Directory.EnumerateFiles(pastaDownload, "NexusLS-*.exe*"))
            ApagarSilencioso(f);
        LimparDownloadsAntigos(pastaDownload);
    }

    private static readonly string[] _programasBaixados = { "NexusLS", "atualizador", "NexusBarTender", "NexusLojaOnline" };

    /// <summary>
    /// Apaga os instaladores já usados (cada um tem uns 150 MB) e os downloads interrompidos, de todos os programas.
    /// Só os parados há mais de uma hora: um download ou uma troca em andamento não é tocado.
    /// </summary>
    public static void LimparDownloadsAntigos(string pastaDownload)
    {
        if (!Directory.Exists(pastaDownload)) return;
        var limite = DateTime.UtcNow.AddHours(-1);
        foreach (var programa in _programasBaixados)
            foreach (var f in Directory.EnumerateFiles(pastaDownload, programa + "-*.exe*"))
                if (File.GetLastWriteTimeUtc(f) < limite)
                    ApagarSilencioso(f);
    }

    /// <summary>Todo executável do Windows começa com "MZ" e um programa deste tamanho passa de 1 MB.</summary>
    private static bool ParecePrograma(string caminho)
    {
        using var f = File.OpenRead(caminho);
        if (f.Length < 1024) return false;
        return f.ReadByte() == 'M' && f.ReadByte() == 'Z';
    }

    public static async Task<string> Sha256DoArquivoAsync(string caminho, CancellationToken ct = default)
    {
        await using var f = File.OpenRead(caminho);
        return Convert.ToHexString(await SHA256.HashDataAsync(f, ct).ConfigureAwait(false)).ToLowerInvariant();
    }

    private static void ApagarSilencioso(string caminho)
    {
        try { if (File.Exists(caminho)) File.Delete(caminho); }
        catch (IOException erro) { RegistroDeLog.Falha("apagar arquivo da atualização", erro); }
        catch (UnauthorizedAccessException erro) { RegistroDeLog.Falha("apagar arquivo da atualização", erro); }
    }
}

/// <summary>Falha esperada da atualização (arquivo adulterado, incompleto...): a mensagem já é para o usuário.</summary>
public class RegraDeAtualizacaoException : Exception
{
    public RegraDeAtualizacaoException(string mensagem) : base(mensagem) { }
}
