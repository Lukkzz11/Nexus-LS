using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace NexusLS.Core.Escaneamento;

/// <summary>
/// Mini servidor na rede local para "Escanear com o celular": o Nexus mostra um QR com o endereço; o celular (mesma Wi-Fi) abre
/// a página, tira fotos das folhas e envia; o Nexus junta as fotos num PDF. O link tem um código curto e vale por 10 minutos.
/// Não usa internet e não precisa de administrador (o Windows só pede para liberar a porta no firewall na primeira vez).
/// </summary>
public sealed class ServidorEscaneamento : IDisposable
{
    public const int PortaInicial = 8731;
    public const int MaxFotos = 40;
    public const int MaxBytesPorFoto = 12 * 1024 * 1024;
    private static readonly TimeSpan Validade = TimeSpan.FromMinutes(10);

    private readonly object _trava = new();
    private readonly List<byte[]> _fotos = new();
    private readonly DateTime _expiraEm;
    private readonly Func<DateTime> _agora;
    private TcpListener? _escuta;
    private CancellationTokenSource? _cts;
    private bool _concluido;

    public string Token { get; }
    public int Porta { get; private set; }
    public string? Ip { get; private set; }
    public string Titulo { get; }

    /// <summary>Quantas fotos já chegaram (o Nexus mostra isso na janela do QR).</summary>
    public event Action<int>? FotosMudaram;
    /// <summary>O celular tocou em "Enviar": as fotos (JPEG) prontas para virar PDF.</summary>
    public event Action<IReadOnlyList<byte[]>>? Concluido;

    public ServidorEscaneamento(string titulo = "Documento", Func<DateTime>? agora = null, string? token = null)
    {
        Titulo = titulo;
        _agora = agora ?? (() => DateTime.Now);
        _expiraEm = _agora() + Validade;
        Token = token ?? NovoToken();
    }

    public int Quantidade { get { lock (_trava) return _fotos.Count; } }
    public DateTime ExpiraEm => _expiraEm;
    public string Link => $"http://{Ip ?? "localhost"}:{Porta}/escanear/{Token}";

    private static string NovoToken()
    {
        const string letras = "abcdefghjkmnpqrstuvwxyz23456789";
        var b = RandomNumberGenerator.GetBytes(8);
        return new string(b.Select(x => letras[x % letras.Length]).ToArray());
    }

    /// <summary>O primeiro IPv4 de rede local (Wi-Fi ou cabo) que tenha rota para fora; é o que o celular alcança.</summary>
    public static string? DescobrirIpLocal()
    {
        string? melhor = null;
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            var nome = (n.Name + " " + n.Description).ToLowerInvariant();
            if (nome.Contains("virtual") || nome.Contains("vmware") || nome.Contains("vethernet") || nome.Contains("hyper-v") || nome.Contains("wsl") || nome.Contains("vpn")) continue;
            var props = n.GetIPProperties();
            var temRota = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            foreach (var u in props.UnicastAddresses)
            {
                if (u.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                var ip = u.Address.ToString();
                if (ip.StartsWith("169.254.")) continue;
                if (temRota) return ip;
                melhor ??= ip;
            }
        }
        return melhor;
    }

    /// <summary>Abre a porta (tenta algumas seguidas) e começa a atender. Devolve o erro em português, ou nulo se deu certo.</summary>
    public string? Iniciar()
    {
        Ip = DescobrirIpLocal();
        if (Ip is null) return "Não achei a rede deste computador. Conecte o PC à mesma Wi-Fi do celular.";
        for (var p = PortaInicial; p < PortaInicial + 10; p++)
        {
            try
            {
                var l = new TcpListener(IPAddress.Any, p);
                l.Start();
                _escuta = l; Porta = p;
                _cts = new CancellationTokenSource();
                _ = AceitarAsync(l, _cts.Token);
                return null;
            }
            catch (SocketException) { }
        }
        return "Não consegui abrir a porta de rede para o celular. Feche outros programas do Nexus e tente de novo.";
    }

    private async Task AceitarAsync(TcpListener l, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await l.AcceptTcpClientAsync(ct); }
            catch (Exception) { return; }
            _ = Task.Run(() => AtenderAsync(c, ct), ct);
        }
    }

    private async Task AtenderAsync(TcpClient c, CancellationToken ct)
    {
        using (c)
        {
            try
            {
                c.ReceiveTimeout = 30000; c.SendTimeout = 30000;
                var s = c.GetStream();
                var (metodo, caminho, corpo, erro) = await LerPedidoAsync(s, ct);
                var r = erro is not null ? (413, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(erro)) : Processar(metodo, caminho, corpo);
                var cab = $"HTTP/1.1 {r.Item1} {Frase(r.Item1)}\r\nContent-Type: {r.Item2}\r\nContent-Length: {r.Item3.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
                await s.WriteAsync(Encoding.ASCII.GetBytes(cab), ct);
                await s.WriteAsync(r.Item3, ct);
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
        }
    }

    private static string Frase(int s) => s switch { 200 => "OK", 404 => "Not Found", 410 => "Gone", 413 => "Payload Too Large", _ => "Bad Request" };

    private static async Task<(string Metodo, string Caminho, byte[] Corpo, string? Erro)> LerPedidoAsync(NetworkStream s, CancellationToken ct)
    {
        var buf = new byte[32 * 1024];
        var cabecalho = new MemoryStream();
        int fim = -1, lidos = 0;
        while (fim < 0)
        {
            var n = await s.ReadAsync(buf, ct);
            if (n <= 0) return ("", "", Array.Empty<byte>(), "Pedido incompleto.");
            cabecalho.Write(buf, 0, n);
            var d = cabecalho.GetBuffer();
            lidos = (int)cabecalho.Length;
            for (var i = Math.Max(0, lidos - n - 3); i + 3 < lidos; i++)
                if (d[i] == 13 && d[i + 1] == 10 && d[i + 2] == 13 && d[i + 3] == 10) { fim = i + 4; break; }
            if (lidos > 64 * 1024 && fim < 0) return ("", "", Array.Empty<byte>(), "Cabeçalho grande demais.");
        }
        var todos = cabecalho.ToArray();
        var texto = Encoding.ASCII.GetString(todos, 0, fim);
        var linhas = texto.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var partes = linhas[0].Split(' ');
        if (partes.Length < 2) return ("", "", Array.Empty<byte>(), "Pedido inválido.");
        var tamanho = 0;
        foreach (var l in linhas.Skip(1))
            if (l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) int.TryParse(l[15..].Trim(), out tamanho);
        if (tamanho > MaxBytesPorFoto) return (partes[0], partes[1], Array.Empty<byte>(), "Foto grande demais.");
        var corpo = new byte[tamanho];
        var jaTem = Math.Min(todos.Length - fim, tamanho);
        Array.Copy(todos, fim, corpo, 0, jaTem);
        while (jaTem < tamanho)
        {
            var n = await s.ReadAsync(corpo.AsMemory(jaTem, tamanho - jaTem), ct);
            if (n <= 0) break;
            jaTem += n;
        }
        return (partes[0], partes[1], corpo, null);
    }

    /// <summary>Decide a resposta de um pedido. Público para teste sem abrir porta.</summary>
    public (int Status, string Tipo, byte[] Corpo) Processar(string metodo, string caminho, byte[] corpo)
    {
        var q = caminho.IndexOf('?'); if (q >= 0) caminho = caminho[..q];
        var partes = caminho.Trim('/').Split('/');
        if (partes.Length < 2 || partes[0] != "escanear") return (404, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Não encontrado."));
        if (!string.Equals(partes[1], Token, StringComparison.Ordinal)) return (404, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Link inválido."));
        if (_agora() > _expiraEm) return (410, "text/html; charset=utf-8", Encoding.UTF8.GetBytes("<meta name=viewport content='width=device-width'><body style='font-family:sans-serif;padding:24px'><h2>Este link venceu</h2><p>Volte no Nexus e abra \"Escanear com o celular\" de novo.</p>"));
        if (_concluido) return (410, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Já enviado."));

        if (metodo == "GET" && partes.Length == 2)
            return (200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Pagina(Titulo, Token)));

        if (metodo == "POST" && partes.Length == 3)
        {
            switch (partes[2])
            {
                case "foto":
                {
                    if (corpo.Length < 4 || corpo[0] != 0xFF || corpo[1] != 0xD8) return (400, "application/json", Json("Essa foto não é JPEG."));
                    int n;
                    lock (_trava)
                    {
                        if (_fotos.Count >= MaxFotos) return (400, "application/json", Json($"Limite de {MaxFotos} fotos."));
                        _fotos.Add(corpo); n = _fotos.Count;
                    }
                    FotosMudaram?.Invoke(n);
                    return (200, "application/json", Encoding.UTF8.GetBytes($"{{\"ok\":true,\"n\":{n}}}"));
                }
                case "remover":
                {
                    int n;
                    lock (_trava) { if (_fotos.Count > 0) _fotos.RemoveAt(_fotos.Count - 1); n = _fotos.Count; }
                    FotosMudaram?.Invoke(n);
                    return (200, "application/json", Encoding.UTF8.GetBytes($"{{\"ok\":true,\"n\":{n}}}"));
                }
                case "fim":
                {
                    List<byte[]> copia;
                    lock (_trava) copia = _fotos.ToList();
                    if (copia.Count == 0) return (400, "application/json", Json("Tire pelo menos uma foto."));
                    _concluido = true;
                    Concluido?.Invoke(copia);
                    return (200, "application/json", Encoding.UTF8.GetBytes("{\"ok\":true}"));
                }
            }
        }
        return (404, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Não encontrado."));
    }

    private static byte[] Json(string erro) => Encoding.UTF8.GetBytes("{\"ok\":false,\"erro\":\"" + erro.Replace("\"", "'") + "\"}");

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
        try { _escuta?.Stop(); } catch (SocketException) { }
        _cts?.Dispose();
    }

    private static string Pagina(string titulo, string token) => """
<!doctype html><html lang="pt-BR"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Escanear no Nexus</title>
<style>
body{font-family:system-ui,sans-serif;margin:0;background:#f4f6fb;color:#1b2430}
header{background:#0b5cad;color:#fff;padding:16px 18px}header h1{margin:0;font-size:18px}header p{margin:4px 0 0;font-size:13px;opacity:.9}
main{padding:16px}
.botao{display:block;width:100%;box-sizing:border-box;border:0;border-radius:12px;padding:16px;font-size:17px;font-weight:600;text-align:center;margin-top:12px}
.p{background:#0b5cad;color:#fff}.s{background:#fff;color:#1b2430;border:1px solid #cdd5e0}.ok{background:#16803c;color:#fff}
#fotos{display:grid;grid-template-columns:repeat(3,1fr);gap:8px;margin-top:14px}#fotos img{width:100%;aspect-ratio:3/4;object-fit:cover;border-radius:8px;border:1px solid #cdd5e0}
#msg{margin-top:12px;font-size:14px;min-height:20px}.erro{color:#b42318}
</style></head><body>
<header><h1>Escanear no Nexus</h1><p>__TITULO__</p></header>
<main>
<p>Tire uma foto de cada página. Quando terminar, toque em <b>Enviar para o Nexus</b>.</p>
<input id="cam" type="file" accept="image/*" capture="environment" hidden>
<input id="gal" type="file" accept="image/*" multiple hidden>
<button class="botao p" onclick="cam.click()">📷 Tirar foto da página</button>
<button class="botao s" onclick="gal.click()">Escolher da galeria</button>
<div id="fotos"></div>
<button id="env" class="botao ok" style="display:none" onclick="enviar()">Enviar para o Nexus</button>
<button id="rem" class="botao s" style="display:none" onclick="remover()">Apagar a última foto</button>
<div id="msg"></div>
</main>
<script>
const base=location.pathname.replace(/\/$/,'');let n=0;const msg=t=>{document.getElementById('msg').textContent=t};
function reduzir(f){return new Promise((ok,no)=>{const im=new Image();im.onload=()=>{const m=1800,e=Math.min(1,m/Math.max(im.width,im.height));const c=document.createElement('canvas');c.width=im.width*e;c.height=im.height*e;c.getContext('2d').drawImage(im,0,0,c.width,c.height);c.toBlob(b=>b?ok({b,u:c.toDataURL('image/jpeg',.3)}):no(),'image/jpeg',.85)};im.onerror=no;im.src=URL.createObjectURL(f)})}
async function subir(files){for(const f of files){try{msg('Enviando foto...');const r=await reduzir(f);const res=await fetch(base+'/foto',{method:'POST',body:r.b});const j=await res.json();if(!j.ok){msg(j.erro);return}n=j.n;const i=document.createElement('img');i.src=r.u;document.getElementById('fotos').appendChild(i);atual()}catch(x){msg('Não deu para enviar. Confira se o celular está na mesma Wi-Fi do computador.');return}}msg(n+' foto(s) prontas.')}
function atual(){document.getElementById('env').style.display=n?'block':'none';document.getElementById('rem').style.display=n?'block':'none'}
document.getElementById('cam').onchange=e=>{subir(e.target.files);e.target.value=''};
document.getElementById('gal').onchange=e=>{subir(e.target.files);e.target.value=''};
async function remover(){const j=await (await fetch(base+'/remover',{method:'POST'})).json();n=j.n;const f=document.getElementById('fotos');if(f.lastChild)f.removeChild(f.lastChild);atual();msg(n+' foto(s) prontas.')}
async function enviar(){msg('Mandando para o Nexus...');const j=await (await fetch(base+'/fim',{method:'POST'})).json();if(j.ok){document.querySelector('main').innerHTML='<h2>Enviado!</h2><p>Pode fechar esta página. O documento já está no Nexus.</p>'}else{msg(j.erro)}}
</script></body></html>
""".Replace("__TITULO__", System.Net.WebUtility.HtmlEncode(titulo));
}
