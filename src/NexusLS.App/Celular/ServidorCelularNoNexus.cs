using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using NexusLS.App.Seguranca;
using NexusLS.Core.Data;
using NexusLS.Core.Diagnostico;
using NexusLS.Core.Models;
using NexusLS.Core.Services;
using NexusLS.Movel;
using NexusLS.Movel.Celular;

namespace NexusLS.App.Celular;

/// <summary>
/// "Abrir no celular" (docs/NEXUS_MOBILE.md seção 24): o servidor do Nexus Móvel rodando DENTRO do Nexus,
/// no modo de sessão pelo QR. Só liga quando alguém pede (não pesa em PC fraco) e desliga ao fechar o Nexus.
/// </summary>
public sealed class ServidorCelularNoNexus : IOrigemDaPessoa, IAsyncDisposable
{
    /// <summary>5124, para não brigar com o NexusMovel.exe separado (5123) se os dois estiverem abertos.</summary>
    public const int Porta = 5124;

    private readonly IDbContextFactory<PdvDbContext> _fabrica;
    private readonly SemaphoreSlim _trava = new(1, 1);
    private ServidorEmExecucao? _servidor;
    private int? _ultimoFuncionarioId;

    private readonly string? _urlDeEscuta;

    /// <param name="urlDeEscuta">Só os testes mudam (127.0.0.1:0 para não abrir a rede nem pedir o firewall).</param>
    public ServidorCelularNoNexus(IDbContextFactory<PdvDbContext> fabrica, string? urlDeEscuta = null)
    {
        _fabrica = fabrica;
        _urlDeEscuta = urlDeEscuta;
        Opcoes = new OpcoesCelular(this);
        _ultimoFuncionarioId = Sessao.LoginAtivo ? Sessao.Atual?.Id : null;
        Sessao.Mudou += AoMudarUsuarioNoPc;
        Opcoes.Sessoes.Abriu += s => Registrar(TipoAtividade.CelularConectado, $"Celular conectado: {s.Aparelho} (entrou como {s.Pessoa.Nome})", s.Pessoa.Nome);
        Opcoes.Sessoes.Fechou += s => Registrar(TipoAtividade.CelularDesconectado, $"Celular desconectado: {s.Aparelho} ({s.Pessoa.Nome})", s.Pessoa.Nome);
    }

    public OpcoesCelular Opcoes { get; }
    public bool Ligado => _servidor is not null;

    /// <summary>Lista para a tela "Celulares conectados" no PC.</summary>
    public IReadOnlyList<SessaoCelular> Conectados() => Opcoes.Sessoes.Conectadas();

    public async Task LigarAsync()
    {
        await _trava.WaitAsync();
        try
        {
            if (_servidor is not null)
                return;
            // O PIN não é usado no modo celular (só sessão pelo QR); vai um valor aleatório para ninguém adivinhar.
            var pinInutil = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            // pastaDosDados null = a mesma pasta padrão que o NexusMovel.exe usa (contagem e documentos do celular).
            _servidor = await ServidorMovel.IniciarAsync(_fabrica, pinInutil, Porta, _urlDeEscuta, celular: Opcoes);
        }
        catch (Exception ex)
        {
            RegistroDeLog.Erro("Abrir no celular: falha ao ligar o servidor.", ex);
            throw;
        }
        finally
        {
            _trava.Release();
        }
    }

    public async Task DesligarAsync()
    {
        await _trava.WaitAsync();
        try
        {
            Opcoes.Sessoes.EncerrarTodas();
            Opcoes.Codigos.Limpar();
            if (_servidor is not null)
                await _servidor.DisposeAsync();
            _servidor = null;
        }
        finally
        {
            _trava.Release();
        }
    }

    /// <summary>
    /// Endereço que vai no QR: http://IP:5124/celular.html#t=CÓDIGO. Null quando ninguém está logado no PC
    /// ou o PC não tem rede.
    /// </summary>
    public string? EnderecoDoQr()
    {
        var pessoa = PessoaAtual();
        var ip = EscolherEndereco();
        if (pessoa is null || ip is null)
            return null;
        return $"http://{ip}:{Porta}/celular.html#t={Opcoes.Codigos.Gerar(pessoa)}";
    }

    /// <summary>Decisão 3 (24.8): quem está logado no PC agora; sem login ativo, o dono.</summary>
    public PessoaDoCelular? PessoaAtual()
    {
        if (!Sessao.LoginAtivo)
            return PessoaDoCelular.Dono();
        var f = Sessao.Atual;
        return f is null ? null : new PessoaDoCelular(f.Id, f.Nome, f.PermissoesEfetivas);
    }

    /// <summary>Saiu ou trocou de usuário no PC: os celulares abertos por ele caem e os QRs pendentes deixam de valer.</summary>
    private void AoMudarUsuarioNoPc()
    {
        var atual = Sessao.LoginAtivo ? Sessao.Atual?.Id : null;
        if (atual == _ultimoFuncionarioId)
            return;
        // Também vale para o "dono" (FuncionarioId null): se ligaram o login ou trocaram de usuário, os celulares dele caem.
        Opcoes.Sessoes.EncerrarDaPessoa(_ultimoFuncionarioId);
        Opcoes.Codigos.Limpar();
        _ultimoFuncionarioId = atual;
    }

    /// <summary>Grava na trilha de atividades sem travar a tela nem derrubar o servidor se o banco falhar.</summary>
    private void Registrar(TipoAtividade tipo, string descricao, string operador)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await using var db = await _fabrica.CreateDbContextAsync();
                AtividadeService.Registrar(db, tipo, descricao, "Celular", operador);
                await db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                RegistroDeLog.Erro("Abrir no celular: não consegui gravar a atividade.", ex);
            }
        });
    }

    /// <summary>Com mais de uma placa de rede, prefere a do Wi-Fi/rede da loja (192.168.* e 10.*).</summary>
    private static string? EscolherEndereco()
    {
        var todos = EnderecosLocais().ToList();
        return todos.FirstOrDefault(ip => ip.StartsWith("192.168.", StringComparison.Ordinal))
            ?? todos.FirstOrDefault(ip => ip.StartsWith("10.", StringComparison.Ordinal))
            ?? todos.FirstOrDefault();
    }

    /// <summary>O endereço (sem código) que a tela mostra para quem quer conferir a rede.</summary>
    public string? EnderecoVisivel() => EscolherEndereco() is { } ip ? $"{ip}:{Porta}" : null;

    internal static IEnumerable<string> EnderecosLocais()
    {
        // Mesma regra do NexusMovel.exe (Program.cs): IPv4 de placas ligadas, sem loopback, túnel ou APIPA.
        foreach (var rede in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (rede.OperationalStatus != OperationalStatus.Up) continue;
            if (rede.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            foreach (var endereco in rede.GetIPProperties().UnicastAddresses)
            {
                if (endereco.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                if (IPAddress.IsLoopback(endereco.Address)) continue;
                var ip = endereco.Address.ToString();
                if (ip.StartsWith("169.254.", StringComparison.Ordinal)) continue;
                yield return ip;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        Sessao.Mudou -= AoMudarUsuarioNoPc;
        await DesligarAsync();
    }
}
