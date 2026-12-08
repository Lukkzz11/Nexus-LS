using System.Globalization;
using System.Text;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.Core.Pdf;

/// <summary>
/// Comprovante de venda para mandar pelo WhatsApp (8.4): uma página de 100 mm de largura e altura livre, que cabe na tela do
/// celular sem precisar dar zoom. Loja no alto, itens, total em destaque, forma de pagamento e um código de conferência
/// que a loja consegue refazer a partir da venda. Venda cancelada leva uma faixa de aviso.
/// </summary>
public static class ComprovanteEstreito
{
    private const double Largura = 283.46;   // 100 mm
    private const double Margem = 16;
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Seis caracteres que dependem do número, do total e da data da venda: quem altera o PDF não consegue refazê-los sem a venda.</summary>
    public static string CodigoDeConferencia(Venda v)
    {
        var texto = $"{v.Id}|{v.TotalCentavos}|{v.DataHora:yyyyMMddHHmmss}|{v.Cancelada}";
        uint h = 2166136261;
        foreach (var c in texto) { h ^= c; h *= 16777619; }
        const string alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var sb = new StringBuilder();
        for (var i = 0; i < 6; i++) { sb.Append(alfabeto[(int)(h % (uint)alfabeto.Length)]); h /= (uint)alfabeto.Length; if (h == 0) h = 2463534242; }
        return sb.ToString();
    }

    private sealed record Linha(string Texto, double Tamanho, bool Negrito, string Alinha, bool Cinza = false, string? Direita = null, bool Faixa = false);

    public static byte[] Gerar(Venda venda, ConfiguracaoLoja loja)
    {
        var largUtil = Largura - 2 * Margem;
        var linhas = new List<Linha>();
        void Texto(string t, double tam = 8.5, bool neg = false, string alinha = "e", bool cinza = false)
        {
            foreach (var parte in Quebrar(t, largUtil, neg, tam)) linhas.Add(new Linha(parte, tam, neg, alinha, cinza));
        }
        void Par(string esq, string dir, double tam = 8.5, bool neg = false) => linhas.Add(new Linha(esq, tam, neg, "e", false, dir));
        void Espaco() => linhas.Add(new Linha("", 5, false, "e"));
        void Traco() => linhas.Add(new Linha("", 0, false, "t"));

        Texto(string.IsNullOrWhiteSpace(loja.NomeLoja) ? "Nexus LS" : loja.NomeLoja, 13, true, "c");
        if (!string.IsNullOrWhiteSpace(loja.Documento)) Texto("CNPJ/CPF " + loja.Documento!.Trim(), 7.5, false, "c", true);
        if (!string.IsNullOrWhiteSpace(loja.Endereco)) Texto(loja.Endereco!.Trim(), 7.5, false, "c", true);
        if (!string.IsNullOrWhiteSpace(loja.Telefone)) Texto(loja.Telefone!.Trim(), 7.5, false, "c", true);
        Espaco();
        Texto($"Comprovante nº {venda.Id}", 10, true, "c");
        Texto(venda.DataHora.ToString("dd/MM/yyyy 'às' HH:mm", Br) + (string.IsNullOrWhiteSpace(venda.Operador) ? "" : " · " + venda.Operador), 7.5, false, "c", true);
        if (venda.Cancelada)
        {
            Espaco();
            linhas.Add(new Linha("VENDA CANCELADA", 11, true, "c", Faixa: true));
            if (!string.IsNullOrWhiteSpace(venda.MotivoCancelamento)) Texto(venda.MotivoCancelamento!, 7.5, false, "c", true);
        }
        Espaco(); Traco(); Espaco();
        Texto("Cliente: " + (venda.Cliente?.Nome ?? "Consumidor final"), 8.5);
        Espaco(); Traco(); Espaco();

        foreach (var i in venda.Itens)
        {
            var nome = i.NomeProduto + (i.Tamanho == Tamanhos.SemTamanho ? "" : $" — {i.Tamanho}");
            Texto(nome, 8.5, true);
            Par($"{i.Quantidade} × {Dinheiro.Formatar(i.PrecoUnitarioCentavos)}", Dinheiro.Formatar(i.TotalCentavos), 8.5);
            Espaco();
        }
        Traco(); Espaco();
        Par("Subtotal", Dinheiro.Formatar(venda.SubtotalCentavos));
        if (venda.DescontoCentavos > 0) Par("Desconto", "- " + Dinheiro.Formatar(venda.DescontoCentavos));
        if (venda.AcrescimoCentavos > 0) Par("Acréscimo", Dinheiro.Formatar(venda.AcrescimoCentavos));
        if (venda.ValeTrocaCentavos > 0) Par("Vale-troca usado", "- " + Dinheiro.Formatar(venda.ValeTrocaCentavos));
        Espaco();
        Par("TOTAL", Dinheiro.Formatar(venda.TotalCentavos), 13, true);
        Espaco();
        var forma = SelecaoPagamento.Nome(venda.FormaPagamento);
        if (venda.FormaPagamento == FormaPagamento.CartaoCredito && venda.Parcelas > 1) forma += $" em {venda.Parcelas}x";
        Par("Pagamento", forma);
        if (venda.FormaPagamento == FormaPagamento.Dinheiro && venda.ValorRecebidoCentavos is > 0)
        {
            Par("Recebido", Dinheiro.Formatar(venda.ValorRecebidoCentavos.Value));
            Par("Troco", Dinheiro.Formatar(venda.TrocoCentavos));
        }
        Espaco(); Traco(); Espaco();
        if (!string.IsNullOrWhiteSpace(loja.MensagemCupom)) { Texto(loja.MensagemCupom!, 8.5, false, "c"); Espaco(); }
        if (loja.CupomMostrarPix && !string.IsNullOrWhiteSpace(loja.ChavePix)) { Texto("Pix: " + loja.ChavePix, 8, false, "c"); Espaco(); }
        Texto("Código de conferência " + CodigoDeConferencia(venda), 7.5, true, "c", true);
        Texto("Documento sem valor fiscal", 7, false, "c", true);

        // Altura: soma das linhas + margens.
        double Altura(Linha l) => l.Tamanho == 0 ? 5 : l.Faixa ? l.Tamanho + 12 : l.Tamanho + 4;
        var alturaTotal = Margem * 2 + linhas.Sum(Altura);
        var s = new StringBuilder();
        var y = Margem;
        foreach (var l in linhas)
        {
            var h = Altura(l);
            if (l.Alinha == "t")
            {
                s.Append("0.7 G 0.5 w [2 2] 0 d ").Append(N(Margem)).Append(' ').Append(N(alturaTotal - y - 2)).Append(" m ")
                    .Append(N(Largura - Margem)).Append(' ').Append(N(alturaTotal - y - 2)).Append(" l S [] 0 d\n");
            }
            else if (l.Faixa)
            {
                s.Append("0.85 0.15 0.15 rg ").Append(N(Margem)).Append(' ').Append(N(alturaTotal - y - h)).Append(' ').Append(N(largUtil)).Append(' ').Append(N(h)).Append(" re f\n");
                Escrever(s, Centro(l.Texto, true, l.Tamanho), alturaTotal - y - l.Tamanho - 2, l.Texto, true, l.Tamanho, "1 g ");
            }
            else if (l.Texto.Length > 0 || l.Direita is not null)
            {
                var cor = l.Cinza ? "0.4 g " : "0 g ";
                var x = l.Alinha == "c" ? Centro(l.Texto, l.Negrito, l.Tamanho) : Margem;
                Escrever(s, x, alturaTotal - y - l.Tamanho, l.Texto, l.Negrito, l.Tamanho, cor);
                if (l.Direita is not null)
                    Escrever(s, Largura - Margem - PdfDocumento.Medir(l.Direita, l.Negrito, l.Tamanho), alturaTotal - y - l.Tamanho, l.Direita, l.Negrito, l.Tamanho, cor);
            }
            y += h;
        }
        return Montar(s.ToString(), alturaTotal, $"Comprovante nº {venda.Id}", venda.DataHora);
    }

    private static double Centro(string t, bool neg, double tam) => (Largura - PdfDocumento.Medir(t, neg, tam)) / 2;
    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private static void Escrever(StringBuilder s, double x, double yPdf, string texto, bool neg, double tam, string cor) =>
        s.Append(cor).Append("BT /").Append(neg ? "F2 " : "F1 ").Append(N(tam)).Append(" Tf ").Append(N(x)).Append(' ').Append(N(yPdf))
            .Append(" Td (").Append(PdfDocumento.Escapar(texto)).Append(") Tj ET\n");

    private static List<string> Quebrar(string texto, double max, bool neg, double tam)
    {
        var r = new List<string>();
        var atual = "";
        foreach (var p in texto.ReplaceLineEndings(" ").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var t = atual.Length == 0 ? p : atual + " " + p;
            if (PdfDocumento.Medir(t, neg, tam) <= max || atual.Length == 0) atual = t;
            else { r.Add(atual); atual = p; }
            while (PdfDocumento.Medir(atual, neg, tam) > max && atual.Length > 1)
            {
                var corte = atual.Length - 1;
                while (corte > 1 && PdfDocumento.Medir(atual[..corte], neg, tam) > max) corte--;
                r.Add(atual[..corte]); atual = atual[corte..];
            }
        }
        r.Add(atual);
        return r;
    }

    private static byte[] Montar(string conteudo, double altura, string titulo, DateTime emitido)
    {
        var comp = PdfDocumento.Comprimir(Encoding.Latin1.GetBytes(conteudo));
        var objetos = new List<byte[]>
        {
            Encoding.Latin1.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"),
            Encoding.Latin1.GetBytes("<< /Type /Pages /Kids [5 0 R] /Count 1 >>"),
            Encoding.Latin1.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"),
            Encoding.Latin1.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"),
            Encoding.Latin1.GetBytes($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(Largura)} {N(altura)}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents 6 0 R >>"),
            Encoding.Latin1.GetBytes($"<< /Length {comp.Length} /Filter /FlateDecode >>\nstream\n").Concat(comp).Concat(Encoding.Latin1.GetBytes("\nendstream")).ToArray(),
            Encoding.Latin1.GetBytes($"<< /Title ({PdfDocumento.Escapar(titulo)}) /Producer (Nexus LS) /CreationDate (D:{emitido:yyyyMMddHHmmss}) >>")
        };
        using var ms = new MemoryStream();
        void W(byte[] b) => ms.Write(b, 0, b.Length);
        W(Encoding.Latin1.GetBytes("%PDF-1.4\n"));
        var pos = new List<long>();
        for (var i = 0; i < objetos.Count; i++)
        {
            pos.Add(ms.Position);
            W(Encoding.Latin1.GetBytes($"{i + 1} 0 obj\n")); W(objetos[i]); W(Encoding.Latin1.GetBytes("\nendobj\n"));
        }
        var xref = ms.Position;
        W(Encoding.Latin1.GetBytes($"xref\n0 {objetos.Count + 1}\n0000000000 65535 f \n"));
        foreach (var p in pos) W(Encoding.Latin1.GetBytes($"{p:D10} 00000 n \n"));
        W(Encoding.Latin1.GetBytes($"trailer\n<< /Size {objetos.Count + 1} /Root 1 0 R /Info 7 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
        return ms.ToArray();
    }
}
