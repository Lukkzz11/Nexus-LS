using System.Globalization;
using System.Text;

namespace NexusLS.Core.Pdf;

/// <summary>
/// O texto do Pix "copia e cola" (BR Code estático do Banco Central) com chave, nome, cidade e valor: é o que vai no QR
/// dos PDFs de cobrança. Não passa por banco nenhum; o cliente paga direto para a chave da loja.
/// </summary>
public static class PixCopiaECola
{
    private static string Campo(string id, string valor) => id + valor.Length.ToString("00", CultureInfo.InvariantCulture) + valor;

    /// <summary>Tira acento e o que o BR Code não aceita, e corta no tamanho máximo.</summary>
    private static string Limpo(string s, int max)
    {
        var sb = new StringBuilder();
        foreach (var c in s.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (c < 128 && (char.IsLetterOrDigit(c) || c is ' ' or '.' or '-' or '@' or '+')) sb.Append(c);
        }
        var r = sb.ToString().Trim();
        return r.Length > max ? r[..max].Trim() : r;
    }

    public static string Montar(string chave, string nome, string cidade, long valorCentavos, string txid = "***")
    {
        chave = chave.Trim();
        if (chave.Length == 0) throw new ArgumentException("Chave Pix vazia.", nameof(chave));
        var nomeOk = Limpo(nome, 25); if (nomeOk.Length == 0) nomeOk = "LOJA";
        var cidadeOk = Limpo(cidade.Split('/')[0], 15); if (cidadeOk.Length == 0) cidadeOk = "BRASIL";
        var conta = Campo("00", "br.gov.bcb.pix") + Campo("01", chave);
        var sb = new StringBuilder();
        sb.Append(Campo("00", "01"));
        sb.Append(Campo("26", conta));
        sb.Append(Campo("52", "0000"));
        sb.Append(Campo("53", "986"));
        if (valorCentavos > 0) sb.Append(Campo("54", (valorCentavos / 100m).ToString("0.00", CultureInfo.InvariantCulture)));
        sb.Append(Campo("58", "BR"));
        sb.Append(Campo("59", nomeOk.ToUpperInvariant()));
        sb.Append(Campo("60", cidadeOk.ToUpperInvariant()));
        sb.Append(Campo("62", Campo("05", txid)));
        sb.Append("6304");
        return sb + Crc16(sb.ToString()).ToString("X4", CultureInfo.InvariantCulture);
    }

    /// <summary>CRC16-CCITT (polinômio 0x1021, início 0xFFFF), o que o BR Code pede no fim.</summary>
    public static int Crc16(string s)
    {
        var crc = 0xFFFF;
        foreach (var b in Encoding.UTF8.GetBytes(s))
        {
            crc ^= b << 8;
            for (var i = 0; i < 8; i++) crc = (crc & 0x8000) != 0 ? ((crc << 1) ^ 0x1021) & 0xFFFF : (crc << 1) & 0xFFFF;
        }
        return crc;
    }
}
