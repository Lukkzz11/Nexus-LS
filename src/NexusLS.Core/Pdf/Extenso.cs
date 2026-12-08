namespace NexusLS.Core.Pdf;

/// <summary>Valor em reais por extenso, como vai no recibo ("mil oitocentos e vinte reais e cinquenta centavos").</summary>
public static class Extenso
{
    private static readonly string[] Unidades = { "", "um", "dois", "três", "quatro", "cinco", "seis", "sete", "oito", "nove", "dez", "onze", "doze", "treze", "quatorze", "quinze", "dezesseis", "dezessete", "dezoito", "dezenove" };
    private static readonly string[] Dezenas = { "", "", "vinte", "trinta", "quarenta", "cinquenta", "sessenta", "setenta", "oitenta", "noventa" };
    private static readonly string[] Centenas = { "", "cento", "duzentos", "trezentos", "quatrocentos", "quinhentos", "seiscentos", "setecentos", "oitocentos", "novecentos" };

    private static string AteMil(int n)
    {
        if (n == 0) return "";
        if (n == 100) return "cem";
        var partes = new List<string>();
        if (n >= 100) { partes.Add(Centenas[n / 100]); n %= 100; }
        if (n >= 20) { partes.Add(Dezenas[n / 10]); n %= 10; }
        if (n > 0) partes.Add(Unidades[n]);
        return string.Join(" e ", partes);
    }

    private static string Inteiro(long n)
    {
        if (n == 0) return "zero";
        var grupos = new List<(int Valor, int Nivel)>();
        for (var nivel = 0; n > 0; nivel++, n /= 1000) grupos.Add(((int)(n % 1000), nivel));
        var partes = new List<(string Texto, int Valor)>();
        foreach (var (v, nivel) in grupos.AsEnumerable().Reverse())
        {
            if (v == 0) continue;
            var t = nivel switch
            {
                0 => AteMil(v),
                1 => v == 1 ? "mil" : AteMil(v) + " mil",
                2 => AteMil(v) + (v == 1 ? " milhão" : " milhões"),
                _ => AteMil(v) + (v == 1 ? " bilhão" : " bilhões")
            };
            partes.Add((t, v));
        }
        var r = partes[0].Texto;
        for (var i = 1; i < partes.Count; i++)
        {
            // "e" antes do último grupo quando ele é menor que cem ou é centena redonda ("mil e cem", "mil e vinte").
            var ultimo = i == partes.Count - 1;
            r += ultimo && (partes[i].Valor < 100 || partes[i].Valor % 100 == 0) ? " e " + partes[i].Texto : " " + partes[i].Texto;
        }
        return r;
    }

    public static string Reais(long centavos)
    {
        var negativo = centavos < 0;
        centavos = Math.Abs(centavos);
        var reais = centavos / 100;
        var cent = (int)(centavos % 100);
        var parteReais = reais == 0 ? "" : Inteiro(reais) + (reais % 1_000_000 == 0 && reais >= 1_000_000 ? " de" : "") + (reais == 1 ? " real" : " reais");
        var parteCent = cent == 0 ? "" : AteMil(cent) + (cent == 1 ? " centavo" : " centavos");
        var texto = parteReais.Length == 0 && parteCent.Length == 0 ? "zero real" : parteReais.Length == 0 ? parteCent : parteCent.Length == 0 ? parteReais : parteReais + " e " + parteCent;
        return negativo ? "menos " + texto : texto;
    }
}
