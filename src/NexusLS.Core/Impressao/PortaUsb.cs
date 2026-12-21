using System.Management;
using System.Text.RegularExpressions;

namespace NexusLS.Core.Impressao;

/// <summary>
/// O Windows diz "Normal" para impressora USB que está na lista mas nem está ligada no computador. Aqui confere se existe
/// mesmo um aparelho USB de impressão conectado naquela porta (USB001, USB002...). Se não der para saber, vale "conectada".
/// </summary>
public static class PortaUsb
{
    private static readonly Regex NomeDaPorta = new(@"^USB\d+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Falso só quando a porta é USB e nenhum aparelho de impressão está conectado nela agora.</summary>
    public static bool Conectada(string? porta)
    {
        if (string.IsNullOrWhiteSpace(porta) || !NomeDaPorta.IsMatch(porta.Trim()) || !OperatingSystem.IsWindows()) return true;
        try
        {
            using var busca = new ManagementObjectSearcher("SELECT PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USBPRINT%'");
            var sufixo = "&" + porta.Trim();
            foreach (var o in busca.Get())
                if ((o["PNPDeviceID"] as string)?.EndsWith(sufixo, StringComparison.OrdinalIgnoreCase) == true) return true;
            return false;
        }
        catch (Exception) { return true; } // sem resposta do Windows: nunca bloqueia nem acusa à toa
    }
}
