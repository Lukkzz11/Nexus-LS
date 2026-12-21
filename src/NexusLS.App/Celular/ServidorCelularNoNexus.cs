using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using NexusLS.App.Seguranca;
using NexusLS.Core.Data;
using NexusLS.Core.Diagnostico;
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

    public ServidorCelularNoNexus(IDbContextFactory<PdvDbContext> fabrica)
    {
        _fabrica = fabrica;
        Opcoes = new OpcoesCelular(this);
        Sessao.Mudou += AoMudarUsuarioNoPc;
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
            _servidor = await ServidorMovel.IniciarAsync(_fabrica, pinInutil, Porta, celular: Opcoes);
            // TODO(Sonnet, E1): na primeira vez, se o celular não abrir, mostrar o comando do firewall
            //  (mesmo texto do NexusMovel: netsh advfirewall ... localport=5124) — não rodar sozinho, pede administrador.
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
        var ip = EnderecosLocais().FirstOrDefault();
        if (pessoa is null || ip is null)
            return null;
        // TODO(Sonnet, E1): com mais de uma placa de rede, deixar escolher (ou preferir a do Wi-Fi/192.168.*).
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
        if (_ultimoFuncionarioId is not null)
            Opcoes.Sessoes.EncerrarDaPessoa(_ultimoFuncionarioId);
        Opcoes.Codigos.Limpar();
        _ultimoFuncionarioId = atual;
        // TODO(Sonnet, E1): conferir este caso no PC: login desligado (dono) -> alguém liga o login. Os celulares do "dono"
        //  (FuncionarioId null) têm de cair também.
    }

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

// TODO(Sonnet, E1) — o que falta no PC para a E1 ficar pronta:
//  1. Criar UMA instância em Servicos.cs (new ServidorCelularNoNexus(FabricaBanco)) e chamar DisposeAsync ao fechar o Nexus.
//  2. Janela "Abrir no celular" (Views/AbrirNoCelularWindow.xaml): liga o servidor, mostra o QR (ZXing.Net já está no
//     projeto, ver como DocumentosCelularViewModel/WhatsApp geram QR), gera um QR novo a cada 2 min e ao abrir,
//     lista Conectados() (aparelho, pessoa, desde quando) com "Desconectar" e "Desconectar todos",
//     e botão "Desligar". Atualizar a lista com Opcoes.Sessoes.Mudou (cuidar do Dispatcher).
//  3. Botão de entrada: no topo do Nexus (perto da nuvem) ou em Configurações > Celular. Perguntar ao Lucas onde.
//  4. Atividades: registrar "Celular conectado: <aparelho> (<pessoa>)" e "Celular desconectado".
