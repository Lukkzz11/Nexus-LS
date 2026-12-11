using System.Globalization;
using System.Text;
using NexusLS.Core.Models;
using NexusLS.Core.Services;

namespace NexusLS.Core.Pdf;

/// <summary>O que o comprovante do WhatsApp mostra além da venda: fotos dos produtos e a conta a prazo do cliente.</summary>
/// <param name="FotosJpeg">Foto (JPEG) por produto; produto sem foto sai com a inicial num quadrinho.</param>
/// <param name="Vencimento">Vencimento da venda a prazo.</param>
/// <param name="DisponivelCentavos">Quanto o cliente ainda pode comprar a prazo, já descontando esta venda.</param>
public sealed record ExtrasDoComprovante(IReadOnlyDictionary<int, byte[]>? FotosJpeg = null, DateTime? Vencimento = null, long? DisponivelCentavos = null);

/// <summary>
/// Comprovante de venda para mandar pelo WhatsApp (8.4), igual aos modelos aprovados (venda-a-prazo e venda-cartao): página de
/// 100 mm de largura e altura livre, faixa azul com a loja, agradecimento, o que o cliente levou (com foto), total em destaque,
/// cartão de pagamento, prazo de troca e um código de conferência que a loja refaz a partir da venda.
/// </summary>
public static class ComprovanteEstreito
{
    /// <summary>Lê a foto de um produto (o nome do arquivo guardado) e devolve em JPEG; o programa liga. Sem ela, sai a inicial.</summary>
    public static Func<string, byte[]?>? CarregarFoto { get; set; }

    private const double Largura = 283.46;   // 100 mm
    private const double M = 16;
    private const double W = Largura - 2 * M;
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    private const string Azul = "0 0.404 0.722", Escuro = "0.067 0.094 0.153", Cinza = "0.392 0.455 0.545", Linha = "0.886 0.91 0.941",
        FundoCinza = "0.953 0.961 0.973", FundoFoto = "0.945 0.961 0.976", Verde = "0.082 0.502 0.239", FundoAviso = "0.937 0.965 1",
        Vermelho = "0.725 0.11 0.11", FundoVermelho = "0.996 0.886 0.886";

    /// <summary>"nº-XXXX": quatro letras que dependem do número, do total e da data da venda; quem altera o PDF não consegue refazê-las.</summary>
    public static string CodigoDeConferencia(Venda v)
    {
        var texto = $"{v.Id}|{v.TotalCentavos}|{v.DataHora:yyyyMMddHHmmss}|{v.Cancelada}";
        uint h = 2166136261;
        foreach (var c in texto) { h ^= c; h *= 16777619; }
        return $"{v.Id}-{(h ^ (h >> 16)) & 0xFFFF:X4}";
    }

    // Desenho em duas passadas: primeiro mede a altura, depois escreve com y de cima para baixo.
    private sealed class Tela
    {
        public readonly List<Action<StringBuilder, double>> Ops = new();
        public readonly List<(byte[] Jpg, int W, int H)> Imagens = new();
        public double Y;

        public void Texto(double x, double y, string t, bool neg, double tam, string cor, bool fixa = false) =>
            Ops.Add((s, alt) => PdfDocumento.EscreverEm(s, x, alt - y, t, neg, tam, cor, fixa));

        public void Direita(double xFim, double y, string t, bool neg, double tam, string cor) =>
            Texto(xFim - PdfDocumento.Medir(t, neg, tam), y, t, neg, tam, cor);

        public void Centro(double y, string t, bool neg, double tam, string cor) =>
            Texto((Largura - PdfDocumento.Medir(t, neg, tam)) / 2, y, t, neg, tam, cor);

        public void Ret(double x, double y, double w, double h, double r, string? fundo, string? contorno) =>
            Ops.Add((s, alt) => s.Append(PdfDocumento.Arredondado(x, alt - y - h, w, h, r, fundo, contorno)));

        public void Traco(double x1, double y, double x2, string cor, double esp, bool tracejado = false) =>
            Ops.Add((s, alt) => s.Append(cor).Append(" RG ").Append(N(esp)).Append(" w ").Append(tracejado ? "[3 2.5] 0 d " : "")
                .Append(N(x1)).Append(' ').Append(N(alt - y)).Append(" m ").Append(N(x2)).Append(' ').Append(N(alt - y)).Append(" l S").Append(tracejado ? " [] 0 d" : "").Append('\n'));

        public void Imagem(int indice, double x, double y, double w, double h) =>
            Ops.Add((s, alt) => s.Append("q ").Append(N(w)).Append(" 0 0 ").Append(N(h)).Append(' ').Append(N(x)).Append(' ').Append(N(alt - y - h)).Append(" cm /Im").Append(indice).Append(" Do Q\n"));

        public int AdicionarImagem(byte[]? jpg)
        {
            if (jpg is null || !PdfDocumento.TentarLerJpeg(jpg, out var w, out var h)) return -1;
            Imagens.Add((jpg, w, h));
            return Imagens.Count - 1;
        }

        /// <summary>Texto com **negrito**, quebrado na largura; devolve a altura usada.</summary>
        public double Rico(double x, double y, double largura, string texto, double tam, string cor, bool centro = false, double entre = 4)
        {
            var linhas = PdfDocumento.QuebrarRico(texto, largura, tam);
            var yy = y;
            foreach (var linha in linhas)
            {
                var total = linha.Sum(p => PdfDocumento.Medir(p.T, p.N, tam));
                var xx = centro ? x + (largura - total) / 2 : x;
                foreach (var (t, n) in linha) { Texto(xx, yy + tam, t, n, tam, n ? Escuro : cor); xx += PdfDocumento.Medir(t, n, tam); }
                yy += tam + entre;
            }
            return yy - y;
        }
    }

    private static string R(long c) => Dinheiro.Formatar(c);
    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    private static string Tam(ItemVenda i) => i.Tamanho == Tamanhos.SemTamanho ? "" : (i.Tamanho.Any(char.IsDigit) || i.Tamanho.Length <= 3 ? $"Tam. {i.Tamanho} · " : $"{i.Tamanho} · ");

    private static string PrimeirosNomes(string nome)
    {
        var p = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (p.Length == 0) return "";
        // "Ana Paula Ribeiro" → "Ana Paula" quando o segundo nome é curto e comum de vir junto; senão só o primeiro.
        return p.Length >= 3 && p[1].Length <= 6 && char.IsUpper(p[1][0]) && p[1] is not ("da" or "de" or "do" or "dos" or "das") && Duplos.Contains(p[0] + " " + p[1])
            ? p[0] + " " + p[1] : p[0];
    }

    private static readonly HashSet<string> Duplos = new(StringComparer.OrdinalIgnoreCase)
    {
        "Ana Paula", "Ana Clara", "Ana Luiza", "Ana Beatriz", "Ana Julia", "Ana Júlia", "Maria Eduarda", "Maria Clara", "Maria Luiza", "Maria Fernanda",
        "João Pedro", "João Paulo", "João Vitor", "João Victor", "Pedro Henrique", "Luiz Fernando", "Luís Fernando", "Carlos Eduardo", "José Carlos"
    };

    public static byte[] Gerar(Venda venda, ConfiguracaoLoja loja, ExtrasDoComprovante? extras = null)
    {
        extras ??= new ExtrasDoComprovante();
        var t = new Tela();

        // Faixa azul com a loja
        const double faixa = 104;
        t.Ret(0, 0, Largura, faixa, 0, Azul, null);
        byte[]? logo = null;
        if (loja.CupomMostrarLogo && loja.LogoCupom is { Length: > 0 } png)
            try { logo = DocumentosPdf.ConversorLogo?.Invoke(png); } catch (Exception) { logo = null; }
        var imLogo = t.AdicionarImagem(logo);
        t.Ret((Largura - 38) / 2, 18, 38, 38, 8, "1 1 1", null);
        if (imLogo >= 0)
        {
            var (_, lw, lh) = t.Imagens[imLogo];
            var esc = Math.Min(30.0 / lw, 30.0 / lh);
            t.Imagem(imLogo, (Largura - lw * esc) / 2, 18 + (38 - lh * esc) / 2, lw * esc, lh * esc);
        }
        else t.Centro(42, PdfDocumento.Iniciais(string.IsNullOrWhiteSpace(loja.NomeLoja) ? "Nexus" : loja.NomeLoja), true, 13, Azul);
        t.Centro(75, string.IsNullOrWhiteSpace(loja.NomeLoja) ? "Nexus LS" : loja.NomeLoja.Trim(), true, 12, "1 1 1");
        var endereco = string.Join(", ", new[] { loja.Endereco, loja.EnderecoNumero, loja.Bairro }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()));
        var linhaLoja = string.Join(" · ", new[] { endereco, loja.Telefone?.Trim() }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (linhaLoja.Length > 0) t.Centro(89, linhaLoja, false, 7.2, "0.82 0.89 0.97");
        t.Y = faixa + 14;

        if (venda.Cancelada)
        {
            var motivo = string.IsNullOrWhiteSpace(venda.MotivoCancelamento) ? "" : venda.MotivoCancelamento!.Trim();
            var alt = 26 + (motivo.Length == 0 ? 0 : PdfDocumento.QuebrarRico(motivo, W - 20, 7.5).Count * 11);
            t.Ret(M, t.Y, W, alt, 5, FundoVermelho, null);
            t.Centro(t.Y + 17, "VENDA CANCELADA", true, 10.5, Vermelho);
            if (motivo.Length > 0) t.Rico(M + 10, t.Y + 22, W - 20, motivo, 7.5, Vermelho, centro: true);
            t.Y += alt + 14;
        }

        // Agradecimento
        var nome = venda.Cliente is { Nome.Length: > 0 } c ? PrimeirosNomes(c.Nome) : "";
        var titulo = venda.Cancelada ? "Comprovante de venda cancelada" : nome.Length > 0 ? $"Obrigado pela compra, {nome}!" : "Obrigado pela compra!";
        foreach (var l in PdfDocumento.Quebrar(titulo, W, true, 13)) { t.Centro(t.Y + 13, l, true, 13, Escuro); t.Y += 17; }
        t.Centro(t.Y + 9, venda.Cancelada ? "Esta compra foi cancelada e não vale como pagamento." : "Aqui está o resumo do que você levou.", false, 8.5, Cinza);
        t.Y += 22;

        // Quadro cinza: compra, data, quem atendeu, peças
        var atendente = string.IsNullOrWhiteSpace(venda.Operador) ? "—" : ComissaoCalculo.Nome(venda.Operador);
        var ela = atendente.EndsWith('a');
        var pecas = venda.Itens.Sum(i => i.Quantidade);
        t.Ret(M, t.Y, W, 72, 6, FundoCinza, null);
        void Campo(double x, double y, string rot, string val)
        {
            t.Texto(x, y, rot, false, 6.8, Cinza);
            t.Texto(x, y + 13, val, false, 8.5, Escuro);
        }
        var meio = M + 10 + (W - 20) / 2;
        Campo(M + 10, t.Y + 16, "Compra", $"nº {venda.Id}");
        Campo(meio, t.Y + 16, "Data", venda.DataHora.ToString("dd/MM/yyyy 'às' HH:mm", Br));
        Campo(M + 10, t.Y + 47, ela ? "Atendida por" : "Atendido por", atendente);
        Campo(meio, t.Y + 47, "Peças", pecas.ToString(Br));
        t.Y += 72 + 20;

        // O que você levou
        t.Texto(M, t.Y, "O QUE VOCÊ LEVOU", true, 7, Cinza);
        t.Y += 10;
        var fotos = extras.FotosJpeg ?? new Dictionary<int, byte[]>();
        for (var k = 0; k < venda.Itens.Count; k++)
        {
            var i = venda.Itens[k];
            const double lado = 36;
            var topo = t.Y + 8;
            t.Ret(M, topo, lado, lado, 6, FundoFoto, null);
            var im = fotos.TryGetValue(i.ProdutoId, out var jpg) ? t.AdicionarImagem(jpg) : -1;
            if (im >= 0)
            {
                var (_, iw, ih) = t.Imagens[im];
                var esc = Math.Min((lado - 4) / iw, (lado - 4) / ih);
                t.Imagem(im, M + (lado - iw * esc) / 2, topo + (lado - ih * esc) / 2, iw * esc, ih * esc);
            }
            else t.Texto(M + (lado - PdfDocumento.Medir(PdfDocumento.Iniciais(i.NomeProduto)[..1], true, 13)) / 2, topo + 23, PdfDocumento.Iniciais(i.NomeProduto)[..1], true, 13, "0.58 0.64 0.72");
            var valor = R(i.TotalCentavos);
            var largNome = W - lado - 10 - PdfDocumento.Medir(valor, true, 9) - 10;
            var linhasNome = PdfDocumento.Quebrar(i.NomeProduto, largNome, true, 9);
            var yy = topo + 12 - (linhasNome.Count - 1) * 5.5;
            foreach (var ln in linhasNome) { t.Texto(M + lado + 10, yy, ln, true, 9, Escuro); yy += 11; }
            t.Texto(M + lado + 10, yy + 1, $"{Tam(i)}{i.Quantidade} × {R(i.PrecoUnitarioCentavos)}", false, 7.5, Cinza);
            t.Direita(M + W, topo + 21, valor, true, 9, Escuro);
            t.Y = Math.Max(topo + lado, yy + 4) + 8;
            if (k < venda.Itens.Count - 1) t.Traco(M, t.Y, M + W, Linha, 0.7);
        }
        t.Traco(M, t.Y, M + W, Linha, 0.7);
        t.Y += 8;

        // Totais
        void Par(string esq, string dir, string cor)
        {
            t.Texto(M, t.Y + 10, esq, false, 8.5, cor);
            t.Direita(M + W, t.Y + 10, dir, false, 8.5, cor);
            t.Y += 20;
        }
        Par("Subtotal", R(venda.SubtotalCentavos), Cinza);
        if (venda.DescontoCentavos > 0)
        {
            var pct = venda.SubtotalCentavos > 0 ? (double)venda.DescontoCentavos / venda.SubtotalCentavos * 100 : 0;
            Par(pct >= 1 ? $"Desconto ({pct.ToString(Math.Abs(pct - Math.Round(pct)) < 0.05 ? "0" : "0.#", Br)}%)" : "Desconto", "− " + R(venda.DescontoCentavos), Verde);
        }
        if (venda.AcrescimoCentavos > 0) Par("Acréscimo", "+ " + R(venda.AcrescimoCentavos), Cinza);
        if (venda.ValeTrocaCentavos > 0) Par("Vale-troca usado", "− " + R(venda.ValeTrocaCentavos), Verde);
        t.Traco(M, t.Y, M + W, "0.2 0.25 0.33", 0.9);
        t.Y += 26;
        t.Texto(M, t.Y + 2, "Total", true, 9.5, Escuro);
        t.Direita(M + W, t.Y + 5, R(venda.TotalCentavos), true, 19, venda.Cancelada ? Cinza : Azul);
        t.Y += 16;
        var economizou = venda.DescontoCentavos;
        if (economizou > 0 && !venda.Cancelada)
        {
            t.Direita(M + W, t.Y + 6, $"Você economizou {R(economizou)}", true, 7.5, Verde);
            t.Y += 14;
        }
        t.Y += 12;

        // Pagamento
        t.Texto(M, t.Y, "PAGAMENTO", true, 7, Cinza);
        t.Y += 10;
        var (tituloPag, selo, linhas, texto) = Pagamento(venda, loja, extras);
        var altTexto = texto is null ? 0 : PdfDocumento.QuebrarRico(texto, W - 24, 7.8).Count * 11.5 + 8;
        var altCartao = 36 + linhas.Count * 25 + altTexto;
        t.Ret(M, t.Y, W, altCartao, 6, "1 1 1", "0.82 0.85 0.89");
        t.Texto(M + 12, t.Y + 23, tituloPag, true, 10, Escuro);
        if (selo is not null)
        {
            var ws = PdfDocumento.Medir(selo, true, 7) + 12;
            t.Ret(M + W - 12 - ws, t.Y + 12, ws, 14, 3, "0.859 0.918 0.996", null);
            t.Texto(M + W - 12 - ws + 6, t.Y + 22, selo, true, 7, "0.118 0.251 0.686");
        }
        var yl = t.Y + 36;
        foreach (var (esq, dir) in linhas)
        {
            t.Traco(M + 12, yl, M + W - 12, Linha, 0.7);
            t.Texto(M + 12, yl + 16, esq, false, 8.5, Escuro);
            t.Direita(M + W - 12, yl + 16, dir, true, 8.5, Escuro);
            yl += 25;
        }
        if (texto is not null) t.Rico(M + 12, yl + 4, W - 24, texto, 7.8, Cinza, entre: 3.7);
        t.Y += altCartao + 14;

        // Troca
        if (loja.PrazoTrocaDias > 0 && !venda.Cancelada)
        {
            var troca = $"**Troca em até {loja.PrazoTrocaDias} dias** (até {venda.DataHora.Date.AddDays(loja.PrazoTrocaDias):dd/MM/yyyy}), com a etiqueta na peça e este comprovante.";
            var alt = PdfDocumento.QuebrarRico(troca, W - 24, 7.8).Count * 11.5 + 18;
            t.Ret(M, t.Y, W, alt, 4, FundoAviso, null);
            t.Ret(M, t.Y, 2.5, alt, 0, Azul, null);
            t.Rico(M + 13, t.Y + 9, W - 24, troca, 7.8, "0.2 0.25 0.33", entre: 3.7);
            t.Y += alt + 16;
        }

        // Rodapé
        t.Traco(M, t.Y, M + W, "0.75 0.79 0.84", 0.7, tracejado: true);
        t.Y += 22;
        if (!venda.Cancelada)
        {
            var volte = "Volte sempre!";
            var wv = PdfDocumento.Medir(volte, true, 9.5) + 4 + PdfDocumento.Medir("♥", false, 9.5);
            var xv = (Largura - wv) / 2;
            t.Texto(xv, t.Y, volte, true, 9.5, Escuro);
            t.Texto(xv + wv - PdfDocumento.Medir("♥", false, 9.5), t.Y, "♥", false, 9.5, "0.231 0.51 0.965");
            t.Y += 15;
        }
        var zap = !string.IsNullOrWhiteSpace(loja.WhatsApp) ? loja.WhatsApp!.Trim() : loja.Telefone?.Trim();
        var redes = string.Join(" · ", new[]
        {
            string.IsNullOrWhiteSpace(loja.Instagram) ? null : "@" + loja.Instagram!.Trim().TrimStart('@'),
            string.IsNullOrWhiteSpace(zap) ? null : "WhatsApp " + zap
        }.Where(x => x is not null));
        if (redes.Length > 0) { t.Centro(t.Y, redes, false, 7.5, Cinza); t.Y += 12; }
        if (!string.IsNullOrWhiteSpace(loja.HorarioFuncionamento))
        {
            var h = loja.HorarioFuncionamento!.Trim();
            t.Centro(t.Y, char.ToUpper(h[0], Br) + h[1..], false, 7.5, Cinza);
            t.Y += 12;
        }
        if (!string.IsNullOrWhiteSpace(loja.MensagemCupom))
            t.Y += t.Rico(M, t.Y - 7.5, W, loja.MensagemCupom!.Trim(), 7.5, Cinza, centro: true) + 2;
        t.Y += 8;
        var codigo = "Código " + CodigoDeConferencia(venda);
        t.Texto((Largura - codigo.Length * 0.6 * 8) / 2, t.Y, codigo, false, 8, Cinza, fixa: true);
        t.Y += 12;
        t.Centro(t.Y, "Documento sem valor fiscal", false, 7.5, Cinza);
        t.Y += 20;

        var altura = Math.Ceiling(t.Y);
        var s = new StringBuilder();
        foreach (var op in t.Ops) op(s, altura);
        return Montar(s.ToString(), altura, t.Imagens, $"Comprovante nº {venda.Id}", venda.DataHora);
    }

    private static (string Titulo, string? Selo, List<(string, string)> Linhas, string? Texto) Pagamento(Venda v, ConfiguracaoLoja loja, ExtrasDoComprovante extras)
    {
        var linhas = new List<(string, string)>();
        if (v.Dividida)
        {
            foreach (var parte in v.Partes())
                linhas.Add((SelecaoPagamento.Nome(parte.Forma) + (parte.Forma == FormaPagamento.CartaoCredito && parte.Parcelas > 1 ? $" {parte.Parcelas}×" : ""), R(parte.ValorCentavos)));
            if (v.ValorRecebidoCentavos is > 0 and var recebido && v.TrocoCentavos > 0)
            {
                linhas.Add(("Dinheiro recebido", R(recebido)));
                linhas.Add(("Troco", R(v.TrocoCentavos)));
            }
            string? aviso = null;
            if (v.ValorAPrazoCentavos > 0)
            {
                var venc = extras.Vencimento ?? v.DataHora.Date.AddDays(ContaCorrente.PrazoEmDias);
                aviso = $"Parte a prazo ({R(v.ValorAPrazoCentavos)}): vence em {venc:dd/MM/yyyy}.";
            }
            return ("Pagamento dividido", null, linhas, aviso);
        }
        switch (v.FormaPagamento)
        {
            case FormaPagamento.APrazo:
            {
                var venc = extras.Vencimento ?? v.DataHora.Date.AddDays(ContaCorrente.PrazoEmDias);
                linhas.Add(($"Vence em {venc:dd/MM/yyyy}", R(v.TotalCentavos)));
                var partes = new List<string>();
                partes.Add(string.IsNullOrWhiteSpace(loja.ChavePix) ? "Pague na loja." : $"Pague pelo Pix (chave {loja.ChavePix!.Trim()}) ou na loja.");
                if (extras.DisponivelCentavos is { } d) partes.Add($"Você ainda tem **{R(Math.Max(0, d))}** disponíveis para compras a prazo, já descontando esta compra.");
                return ("A prazo (crediário da loja)", "1 parcela", linhas, string.Join(" ", partes));
            }
            case FormaPagamento.CartaoCredito:
            {
                var parcelas = Math.Max(1, v.Parcelas);
                var selo = parcelas > 1 ? $"{parcelas} × {R((long)Math.Ceiling((double)v.TotalCentavos / parcelas))}" : "à vista";
                return ("Cartão de crédito", selo, linhas, parcelas > 1 && v.AcrescimoCentavos == 0 ? "Sem juros." : null);
            }
            case FormaPagamento.Dinheiro:
                if (v.ValorRecebidoCentavos is > 0 and var rec)
                {
                    linhas.Add(("Recebido", R(rec)));
                    linhas.Add(("Troco", R(v.TrocoCentavos)));
                }
                return ("Dinheiro", null, linhas, null);
            case FormaPagamento.ValeTroca:
                return ("Vale-troca", null, linhas, null);
            default:
                return (SelecaoPagamento.Nome(v.FormaPagamento), null, linhas, null);
        }
    }

    private static byte[] Montar(string conteudo, double altura, List<(byte[] Jpg, int W, int H)> imagens, string titulo, DateTime emitido)
    {
        var comp = PdfDocumento.Comprimir(Encoding.Latin1.GetBytes(conteudo));
        var xobjs = imagens.Count == 0 ? "" : " /XObject << " + string.Join(" ", imagens.Select((_, i) => $"/Im{i} {8 + i} 0 R")) + " >>";
        var pagina = 8 + imagens.Count;
        var objetos = new List<byte[]>
        {
            PdfDocumento.Ascii("<< /Type /Catalog /Pages 2 0 R >>"),
            PdfDocumento.Ascii($"<< /Type /Pages /Kids [{pagina} 0 R] /Count 1 >>"),
            PdfDocumento.Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"),
            PdfDocumento.Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"),
            PdfDocumento.Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>"),
            PdfDocumento.Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>"),
            PdfDocumento.Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /ZapfDingbats >>")
        };
        foreach (var (jpg, w, h) in imagens) objetos.Add(PdfDocumento.ObjetoImagem(jpg, w, h));
        objetos.Add(PdfDocumento.Ascii($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(Largura)} {N(altura)}] /Resources << /Font << /F1 3 0 R /F2 4 0 R /F3 5 0 R /F4 6 0 R /F5 7 0 R >>{xobjs} >> /Contents {pagina + 1} 0 R >>"));
        objetos.Add(PdfDocumento.Concat(PdfDocumento.Ascii($"<< /Length {comp.Length} /Filter /FlateDecode >>\nstream\n"), comp, PdfDocumento.Ascii("\nendstream")));
        objetos.Add(PdfDocumento.Ascii($"<< /Title ({PdfDocumento.Escapar(titulo)}) /Producer (Nexus LS) /CreationDate (D:{emitido:yyyyMMddHHmmss}) >>"));
        return PdfDocumento.Montar(objetos, objetos.Count);
    }
}
