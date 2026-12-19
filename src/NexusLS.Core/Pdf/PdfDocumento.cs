using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace NexusLS.Core.Pdf;

/// <summary>Quem emite o documento: sai no cabeçalho de todas as páginas.</summary>
public sealed record EmpresaPdf(string Nome, string? Linha1 = null, string? Linha2 = null, byte[]? LogoJpeg = null);

public enum AlinhamentoPdf { Esquerda, Direita, Centro }

public sealed record ColunaPdf(string Titulo, double Peso, AlinhamentoPdf Alinhamento = AlinhamentoPdf.Esquerda);

/// <summary>Quadro de número no alto dos documentos (o destacado sai azul). <paramref name="CorValor"/>: "vermelho" ou "verde".</summary>
public sealed record QuadroPdf(string Rotulo, string Valor, string? Nota = null, bool Destaque = false, string? CorValor = null);

/// <summary>Uma linha de "pode / não pode" (lista com ✓ e ✕).</summary>
public sealed record ItemMarcadoPdf(string Texto, bool Sim);

/// <summary>
/// Gerador de PDF no padrão visual único do Nexus (modelos aprovados em 07/12/2026, docs/estudo-visual/web/ideias/pdf):
/// cabeçalho com o logo (ou as iniciais num quadrado azul), título à direita e linha azul; quadros de números; seções com
/// título e linha fina; tabelas com cabeçalho cinza-azulado e linhas alternadas; selos coloridos, barrinhas de %, caixas
/// para escrever, gráfico de colunas, avisos com barra lateral; rodapé com a emissão e "página X de Y".
/// Escreve o PDF na mão, com Helvetica (acentos do português em WinAnsi).
/// <para>Marcas nas células da tabela: "§selo:v|texto" (v verde, a âmbar, r vermelho, z azul, c cinza), "§barra:0.40|40%",
/// "§caixa", "§b|texto" (negrito), "§c|texto" (cinza), "§m|texto" (fonte fixa).</para>
/// </summary>
public sealed class PdfDocumento
{
    private const double Largura = 595.28, Altura = 841.89, Margem = 40, AlturaRodape = 30;
    private const double Corpo = 9.5;

    // Cores do padrão (r g b de 0 a 1).
    internal const string Azul = "0 0.404 0.722", Escuro = "0.059 0.09 0.165", Cinza = "0.392 0.455 0.545",
        Linha = "0.886 0.91 0.941", FundoCab = "0.945 0.961 0.976", Zebra = "0.973 0.98 0.988", FundoAviso = "0.937 0.965 1",
        FundoAlerta = "1 0.969 0.929", Laranja = "0.851 0.467 0.024", Vermelho = "0.863 0.149 0.149", Verde = "0.086 0.502 0.239",
        BarraFundo = "0.859 0.918 0.996", AzulClaro = "0.62 0.769 0.91", CinzaBarra = "0.796 0.835 0.882";

    private readonly string _titulo;
    private readonly string? _sub1, _sub2;
    private readonly EmpresaPdf _empresa;
    private readonly DateTime _emitidoEm;
    private readonly string _rodape;
    private readonly List<StringBuilder> _paginas = new();
    private readonly List<(byte[] Jpeg, int W, int H)> _imagens = new();
    private double _y;            // distância do topo da página
    private double _x0 = Margem;  // coluna atual (muda dentro de Colunas)
    private double _w = Largura - 2 * Margem;
    private bool _emColuna;
    private readonly int _logo = -1;

    /// <param name="subtitulo">Primeira linha cinza abaixo do título (período, cliente...).</param>
    /// <param name="subtitulo2">Segunda linha cinza; sem ela sai "Em dd/MM/yyyy às HH:mm". Use "" para nenhuma.</param>
    /// <param name="rodape">Texto do rodapé depois da emissão (padrão: "Documento sem valor fiscal").</param>
    public PdfDocumento(string titulo, EmpresaPdf empresa, DateTime? emitidoEm = null, string? subtitulo = null, string? subtitulo2 = null,
        string? rodape = null)
    {
        _titulo = titulo;
        _sub1 = subtitulo;
        _emitidoEm = emitidoEm ?? DateTime.Now;
        _sub2 = subtitulo2 ?? "Em " + _emitidoEm.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture);
        _empresa = empresa;
        _rodape = rodape ?? "Documento sem valor fiscal";
        if (empresa.LogoJpeg is { Length: > 0 } jpg) _logo = Imagem(jpg);
        NovaPagina();
    }

    private double LimiteInferior => Altura - Margem - AlturaRodape + 8;
    private StringBuilder Atual => _paginas[^1];
    private double LarguraUtil => _w;

    /// <summary>Registra uma foto JPEG para usar no documento; devolve o número (ou -1 se não for JPEG colorido).</summary>
    public int Imagem(byte[] jpeg)
    {
        if (!TentarLerJpeg(jpeg, out var w, out var h)) return -1;
        _imagens.Add((jpeg, w, h));
        return _imagens.Count - 1;
    }

    // ---------------------------------------------------------------- blocos de conteúdo

    /// <summary>Título de seção: negrito, uma nota cinza ao lado (opcional) e uma linha fina embaixo.</summary>
    public PdfDocumento Secao(string texto, string? nota = null)
    {
        Garantir(115); // título sozinho no pé da página não: leva junto o começo do que vem embaixo
        _y += _y < 130 ? 2 : 12;
        var titulo = texto.Length > 1 && texto == texto.ToUpperInvariant() ? texto[0] + texto[1..].ToLowerInvariant() : texto;
        Texto(_x0, _y + 11, titulo, true, 11.5, Escuro);
        if (!string.IsNullOrWhiteSpace(nota))
        {
            var x = _x0 + Medir(titulo, true, 11.5) + 10;
            var resto = Quebrar(nota!, _x0 + _w - x, false, 8.5);
            Texto(x, _y + 11, resto[0], false, 8.5, Cinza);
        }
        _y += 17;
        Traco(_x0, _y, _x0 + _w, _y, Linha, 0.8);
        _y += 8;
        return this;
    }

    /// <summary>Parágrafo com quebra automática. Trechos entre ** saem em negrito.</summary>
    public PdfDocumento Paragrafo(string texto, bool negrito = false, double tamanho = Corpo, AlinhamentoPdf alinhamento = AlinhamentoPdf.Esquerda, bool cinza = false)
    {
        var cor = cinza ? Cinza : Escuro;
        foreach (var linha in QuebrarRico(negrito ? "**" + texto.Replace("**", "") + "**" : texto, _w, tamanho))
        {
            var alt = tamanho * 1.6;
            Garantir(alt);
            var largura = linha.Sum(p => Medir(p.T, p.N, tamanho));
            var x = alinhamento switch
            {
                AlinhamentoPdf.Direita => _x0 + _w - largura,
                AlinhamentoPdf.Centro => _x0 + (_w - largura) / 2,
                _ => _x0
            };
            foreach (var (t, n) in linha) { Texto(x, _y + tamanho, t, n, tamanho, cor); x += Medir(t, n, tamanho); }
            _y += alt;
        }
        _y += 4;
        return this;
    }

    public PdfDocumento Espaco(double pontos)
    {
        _y += pontos;
        return this;
    }

    /// <summary>Quadros de números lado a lado (até 4). O que tem Destaque sai com fundo azul.</summary>
    public PdfDocumento Quadros(IReadOnlyList<QuadroPdf> quadros)
    {
        if (quadros.Count == 0) return this;
        const double gap = 9;
        var n = quadros.Count;
        var larg = (_w - gap * (n - 1)) / n;
        var notas = quadros.Select(q => q.Nota is null ? new List<string>() : Quebrar(q.Nota, larg - 22, false, 7.5)).ToList();
        var alt = 50 + notas.Max(l => l.Count) * 10;
        Garantir(alt + 14);
        _y += 4;
        for (var i = 0; i < n; i++)
        {
            var q = quadros[i];
            var x = _x0 + i * (larg + gap);
            RetArredondado(x, _y, larg, alt, 5, q.Destaque ? Azul : null, q.Destaque ? null : Linha);
            var corRot = q.Destaque ? "0.85 0.91 0.97" : Cinza;
            var corVal = q.Destaque ? "1 1 1" : q.CorValor switch { "vermelho" => Vermelho, "verde" => Verde, _ => Escuro };
            Texto(x + 11, _y + 18, q.Rotulo, false, 8, corRot);
            var tam = 15.5;
            while (tam > 9 && Medir(q.Valor, true, tam) > larg - 22) tam -= 0.5;
            Texto(x + 11, _y + 37, q.Valor, true, tam, corVal);
            var y = _y + 49;
            foreach (var l in notas[i]) { Texto(x + 11, y, l, false, 7.5, corRot); y += 10; }
        }
        _y += alt + 14;
        return this;
    }

    /// <summary>Aviso com barra lateral: "info" (azul) ou "alerta" (laranja). Trechos entre ** em negrito.</summary>
    public PdfDocumento Aviso(string texto, string tipo = "info")
    {
        var linhas = QuebrarRico(texto, _w - 28, 9);
        var alt = linhas.Count * 14 + 16;
        Garantir(alt + 8);
        Atual.Append(tipo == "alerta" ? FundoAlerta : FundoAviso).Append(" rg ").Append(Ret(_x0, _y, _w, alt)).Append(" re f\n");
        Atual.Append(tipo == "alerta" ? Laranja : Azul).Append(" rg ").Append(Ret(_x0, _y, 2.5, alt)).Append(" re f\n");
        var y = _y + 8 + 9;
        foreach (var l in linhas)
        {
            var x = _x0 + 14;
            foreach (var (t, n) in l) { Texto(x, y, t, n, 9, Escuro); x += Medir(t, n, 9); }
            y += 14;
        }
        _y += alt + 10;
        return this;
    }

    /// <summary>Pares "rótulo / valor" em colunas, com linha fina embaixo de cada um (dados do cliente, do funcionário...).</summary>
    public PdfDocumento Campos(IReadOnlyList<(string Rotulo, string Valor)> pares, int colunas = 2)
    {
        colunas = Math.Clamp(colunas, 1, 4);
        const double gap = 18;
        var larg = (_w - gap * (colunas - 1)) / colunas;
        for (var i = 0; i < pares.Count;)
        {
            // Valor comprido (endereço, observação) ocupa o resto da linha.
            var linha = new List<(string R, string V, int Span)>();
            var usadas = 0;
            while (i < pares.Count && usadas < colunas)
            {
                var precisa = Math.Min(colunas, Math.Max(1, (int)Math.Ceiling((Medir(pares[i].Valor, false, Corpo) + 4 + gap) / (larg + gap))));
                if (usadas > 0 && usadas + precisa > colunas) break;
                linha.Add((pares[i].Rotulo, pares[i].Valor, Math.Min(precisa, colunas - usadas)));
                usadas += linha[^1].Span;
                i++;
            }
            var quebras = linha.Select(c => Quebrar(c.V, c.Span * larg + (c.Span - 1) * gap - 4, false, Corpo)).ToList();
            var alt = 16 + quebras.Max(q => q.Count) * 13 + 9;
            Garantir(alt);
            var x = _x0;
            for (var c = 0; c < linha.Count; c++)
            {
                var w = linha[c].Span * larg + (linha[c].Span - 1) * gap;
                Texto(x, _y + 9, linha[c].R, false, 7.5, Cinza);
                var y = _y + 22;
                foreach (var l in quebras[c]) { Texto(x, y, l, false, Corpo, Escuro); y += 13; }
                Traco(x, _y + alt - 4, x + w, _y + alt - 4, Linha, 0.7);
                x += w + gap;
            }
            _y += alt + 2;
        }
        _y += 4;
        return this;
    }

    /// <summary>
    /// Tabela com cabeçalho cinza-azulado (repete a cada página), linhas alternadas e linha de total em negrito.
    /// <paramref name="semCabecalho"/>: lista de "rótulo · valor" (conta a prazo, conferência do caixa).
    /// </summary>
    public PdfDocumento Tabela(IReadOnlyList<ColunaPdf> colunas, IEnumerable<string[]> linhas, string[]? total = null,
        bool semCabecalho = false, string? vazio = null, double alturaLinha = 21)
    {
        var soma = colunas.Sum(c => c.Peso);
        var larguras = colunas.Select(c => c.Peso / soma * _w).ToArray();

        void Cabecalho()
        {
            if (semCabecalho) return;
            Garantir(44);
            Atual.Append(FundoCab).Append(" rg ").Append(Ret(_x0, _y, _w, 19)).Append(" re f\n");
            Traco(_x0, _y + 19, _x0 + _w, _y + 19, "0.8 0.84 0.89", 0.8);
            var x = _x0;
            for (var i = 0; i < colunas.Count; i++)
            {
                Celula(x, _y + 13, larguras[i], colunas[i].Titulo, false, 7.8, colunas[i].Alinhamento, Cinza);
                x += larguras[i];
            }
            _y += 19;
        }

        var indice = 0;
        void LinhaDaTabela(string[] valores, bool eTotal)
        {
            var quebras = new List<string>[colunas.Count];
            var maximo = 1;
            // Texto à esquerda pode avançar sobre as células vazias ao lado ("Total em aberto" não quebra).
            var largurasDaLinha = (double[])larguras.Clone();
            string Valor(int i) => i < valores.Length ? valores[i] ?? "" : "";
            for (var i = 0; i < colunas.Count; i++)
            {
                if (colunas[i].Alinhamento != AlinhamentoPdf.Esquerda || Valor(i).Length == 0 || Valor(i).StartsWith('§')) continue;
                for (var k = i + 1; k < colunas.Count && Valor(k).Length == 0; k++) largurasDaLinha[i] += larguras[k];
            }
            for (var i = 0; i < colunas.Count; i++)
            {
                var v = Valor(i);
                quebras[i] = v.StartsWith('§') ? new List<string> { v } : Quebrar(v, largurasDaLinha[i] - 12, eTotal, 9);
                maximo = Math.Max(maximo, quebras[i].Count);
            }
            var alt = Math.Max(alturaLinha, maximo * 12 + 9);
            if (!_emColuna && _y + alt > LimiteInferior) { NovaPagina(); Cabecalho(); }
            if (eTotal) Traco(_x0, _y, _x0 + _w, _y, "0.2 0.25 0.33", 0.9);
            else if (indice++ % 2 == 1) Atual.Append(Zebra).Append(" rg ").Append(Ret(_x0, _y, _w, alt)).Append(" re f\n");
            var x = _x0;
            for (var i = 0; i < colunas.Count; i++)
            {
                var y = _y + (alt - (quebras[i].Count - 1) * 12) / 2 + 3.2;
                foreach (var l in quebras[i]) { Marcado(x, y, largurasDaLinha[i], l, eTotal, colunas[i].Alinhamento); y += 12; }
                x += larguras[i];
            }
            _y += alt;
            if (!eTotal) Traco(_x0, _y, _x0 + _w, _y, Linha, 0.6);
        }

        Cabecalho();
        var nenhum = true;
        foreach (var l in linhas) { LinhaDaTabela(l, false); nenhum = false; }
        if (nenhum) { Garantir(22); Texto(_x0 + 6, _y + 15, vazio ?? "Nenhum registro.", false, 9, Cinza); _y += 22; }
        if (total is not null) LinhaDaTabela(total, true);
        _y += 10;
        return this;
    }

    /// <summary>Quadro de totais à direita. O último par vai em destaque (ex.: TOTAL).</summary>
    public PdfDocumento Resumo(IReadOnlyList<(string Rotulo, string Valor)> pares, bool destacarUltimo = true)
    {
        var larg = Math.Min(250, _w);
        var x = _x0 + _w - larg;
        Garantir(pares.Count * 17 + 14);
        for (var i = 0; i < pares.Count; i++)
        {
            var destaque = destacarUltimo && i == pares.Count - 1;
            if (destaque) { Traco(x, _y + 2, x + larg, _y + 2, Escuro, 0.9); _y += 6; }
            var tam = destaque ? 12 : 9.5;
            Texto(x, _y + tam + 2, pares[i].Rotulo, destaque, tam, destaque ? Escuro : Cinza);
            Texto(x + larg - Medir(pares[i].Valor, destaque, tam), _y + tam + 2, pares[i].Valor, destaque, tam, destaque ? Azul : Escuro);
            _y += destaque ? 22 : 17;
        }
        _y += 8;
        return this;
    }

    /// <summary>Linha de valor grande ("Para ficar em dia ... R$ 159,85"), com linha escura em cima e frase cinza embaixo (opcional).</summary>
    public PdfDocumento ValorGrande(string rotulo, string valor, string? frase = null)
    {
        Garantir(50);
        Traco(_x0, _y, _x0 + _w, _y, "0.2 0.25 0.33", 0.9);
        _y += 6;
        Texto(_x0, _y + 20, rotulo, true, 9.5, Escuro);
        Texto(_x0 + _w - Medir(valor, true, 17), _y + 21, valor, true, 17, Escuro);
        _y += 30;
        if (frase is not null) { Texto(_x0, _y + 6, frase, false, 9, Cinza); _y += 14; }
        _y += 6;
        return this;
    }

    /// <summary>Barra de meta: fração cheia em verde (batida) ou azul, o % grande à direita e uma frase embaixo.</summary>
    public PdfDocumento BarraDeMeta(double fracao, string frase)
    {
        Garantir(48);
        var pct = $"{Math.Round(fracao * 100):0}%";
        var cor = fracao >= 1 ? Verde : Azul;
        var largBarra = _w - 56;
        RetArredondado(_x0, _y + 4, largBarra, 12, 6, BarraFundo, null);
        RetArredondado(_x0, _y + 4, Math.Max(12, largBarra * Math.Clamp(fracao, 0, 1)), 12, 6, cor, null);
        Texto(_x0 + _w - Medir(pct, true, 13), _y + 15, pct, true, 13, cor);
        _y += 30;
        Texto(_x0, _y + 4, frase, false, 9, Cinza);
        _y += 16;
        return this;
    }

    /// <summary>Gráfico de colunas. <paramref name="destaque"/> sai azul forte; <paramref name="apagados"/> em cinza (domingos).</summary>
    public PdfDocumento GraficoDeColunas(IReadOnlyList<string> rotulos, IReadOnlyList<long> valores, int destaque = -1,
        ISet<int>? apagados = null, double altura = 110)
    {
        Garantir(altura + 26);
        var n = Math.Max(1, valores.Count);
        var maximo = Math.Max(1, valores.Count == 0 ? 1 : valores.Max());
        var passo = _w / n;
        var larg = passo * 0.72;
        var baseY = _y + altura;
        for (var i = 0; i < valores.Count; i++)
        {
            var h = valores[i] <= 0 ? 0 : Math.Max(3, altura * valores[i] / maximo);
            var cor = i == destaque ? Azul : apagados?.Contains(i) == true ? CinzaBarra : AzulClaro;
            if (h > 0) RetArredondado(_x0 + i * passo + (passo - larg) / 2, baseY - h, larg, h, Math.Min(2, h / 2), cor, null, soTopo: true);
            if (i < rotulos.Count) Celula(_x0 + i * passo - 6, baseY + 12, passo + 12, rotulos[i], false, 7, AlinhamentoPdf.Centro, Cinza);
        }
        Traco(_x0, baseY, _x0 + _w, baseY, Linha, 0.8);
        _y = baseY + 20;
        return this;
    }

    /// <summary>Duas colunas lado a lado. Cada lado escreve normalmente; no fim continua abaixo da mais alta.</summary>
    public PdfDocumento Colunas(Action<PdfDocumento> esquerda, Action<PdfDocumento> direita, double proporcao = 0.5, double reservar = 160)
    {
        Garantir(reservar);
        const double gap = 22;
        var (x0, w, y0) = (_x0, _w, _y);
        _emColuna = true;
        _w = (w - gap) * proporcao;
        esquerda(this);
        var fimEsq = _y;
        _y = y0; _x0 = x0 + _w + gap; _w = w - gap - _w;
        direita(this);
        var fimDir = _y;
        _emColuna = false;
        (_x0, _w) = (x0, w);
        _y = Math.Max(fimEsq, fimDir);
        return this;
    }

    /// <summary>Lista em duas colunas com ✓ verde (pode) e ✕ vermelho (não pode).</summary>
    public PdfDocumento Marcados(IReadOnlyList<string> sim, IReadOnlyList<string> nao)
    {
        var linhas = Math.Max(sim.Count, nao.Count);
        Garantir(linhas * 17 + 6);
        var meio = _w / 2;
        for (var i = 0; i < linhas; i++)
        {
            var y = _y + i * 17 + 11;
            if (i < sim.Count) { Check(_x0, y - 7.5, true); Texto(_x0 + 14, y, sim[i], false, 9.5, Escuro); }
            if (i < nao.Count) { Check(_x0 + meio, y - 7.5, false); Texto(_x0 + meio + 14, y, nao[i], false, 9.5, Escuro); }
        }
        _y += linhas * 17 + 8;
        return this;
    }

    /// <summary>Cabeça da ficha: círculo azul-claro com as iniciais, nome grande, linha cinza e um selo (Ativa/Desativado).</summary>
    public PdfDocumento Pessoa(string nome, string linha, string? selo = null, string corSelo = "v")
    {
        Garantir(80);
        _y += 4;
        Circulo(_x0 + 25, _y + 25, 25, "0.859 0.918 0.996");
        Celula(_x0, _y + 30.5, 50, Iniciais(nome), true, 14, AlinhamentoPdf.Centro, "0.071 0.267 0.565");
        Texto(_x0 + 64, _y + 22, nome, true, 15, Escuro);
        Texto(_x0 + 64, _y + 38, linha, false, 9, Cinza);
        if (selo is not null) Selo(_x0 + 64 + Medir(linha, false, 9) + 6, _y + 38, selo, corSelo, 7);
        _y += 60;
        return this;
    }

    /// <summary>Quadro de "como pagar": QR (opcional) à esquerda e blocos (título negrito + destaque + texto cinza) à direita.</summary>
    public PdfDocumento QuadroDePagamento(bool[,]? qr, IReadOnlyList<(string Titulo, string Destaque, string Texto)> blocos)
    {
        const double lado = 98;
        var largTexto = _w - (qr is null ? 28 : lado + 62);
        var alturaTexto = blocos.Sum(b => 14 + (b.Destaque.Length > 0 ? 13 : 0) + Quebrar(b.Texto, largTexto, false, 9).Count * 13 + 10);
        var alt = Math.Max(qr is null ? 0 : lado + 40, alturaTexto + 16);
        Garantir(alt + 12);
        RetArredondado(_x0, _y, _w, alt, 5, null, Linha);
        var x = _x0 + 14;
        if (qr is not null)
        {
            Atual.Append("0.8 0.84 0.89 RG 0.6 w ").Append(Ret(x, _y + 12, lado + 8, lado + 8)).Append(" re S\n");
            Qr(x + 4, _y + 16, lado, qr);
            Celula(x, _y + lado + 32, lado + 8, "Pix", false, 7, AlinhamentoPdf.Centro, Cinza);
            x += lado + 34;
        }
        var y = _y + 24;
        foreach (var b in blocos)
        {
            Texto(x, y, b.Titulo, true, 9.5, Escuro); y += 14;
            if (b.Destaque.Length > 0) { Texto(x, y, b.Destaque, false, 9.5, Escuro); y += 13; }
            foreach (var l in Quebrar(b.Texto, largTexto, false, 9)) { Texto(x, y, l, false, 9, Cinza); y += 13; }
            y += 10;
        }
        _y += alt + 12;
        return this;
    }

    /// <summary>Linha de campos para escrever à mão ("Data da contagem", "Quem contou").</summary>
    public PdfDocumento CamposParaEscrever(IReadOnlyList<(string Rotulo, double Peso)> campos)
    {
        Garantir(30);
        var soma = campos.Sum(c => c.Peso);
        const double gap = 22;
        var x = _x0;
        foreach (var (rotulo, peso) in campos)
        {
            var w = (_w - gap * (campos.Count - 1)) * peso / soma;
            Texto(x, _y + 14, rotulo, false, 9, Escuro);
            var ini = x + Medir(rotulo, false, 9) + 4;
            if (rotulo.StartsWith("Data", StringComparison.OrdinalIgnoreCase))
            {
                // ___/___/______ como nos modelos.
                const double d = 22, m = 22, a = 36;
                Traco(ini, _y + 17, ini + d, _y + 17, "0.4 0.45 0.52", 0.7);
                Texto(ini + d + 1, _y + 14, "/", false, 9, Escuro);
                Traco(ini + d + 6, _y + 17, ini + d + 6 + m, _y + 17, "0.4 0.45 0.52", 0.7);
                Texto(ini + d + m + 7, _y + 14, "/", false, 9, Escuro);
                Traco(ini + d + m + 12, _y + 17, ini + d + m + 12 + a, _y + 17, "0.4 0.45 0.52", 0.7);
            }
            else Traco(ini, _y + 17, x + w, _y + 17, "0.4 0.45 0.52", 0.7);
            x += w + gap;
        }
        _y += 34;
        return this;
    }

    /// <summary>Campos de assinatura lado a lado (linha e o nome embaixo). Nunca fica partido entre páginas.</summary>
    public PdfDocumento Assinaturas(IReadOnlyList<string> rotulos, string? declaracao = null, bool comData = false)
    {
        var alt = 80 + (declaracao is null ? 0 : QuebrarRico(declaracao, _w, 10).Count * 16 + 8);
        Garantir(alt);
        _y += 8;
        if (declaracao is not null) Paragrafo(declaracao, tamanho: 10);
        _y += 36;
        const double gap = 48;
        var larg = (_w - gap * (rotulos.Count - 1)) / rotulos.Count;
        for (var i = 0; i < rotulos.Count; i++)
        {
            var x = _x0 + i * (larg + gap);
            Traco(x, _y, x + larg, _y, "0.2 0.25 0.33", 0.8);
            Celula(x, _y + 13, larg, rotulos[i], false, 8.5, AlinhamentoPdf.Centro, Cinza);
            if (comData) Celula(x, _y + 25, larg, "Data: ____/____/________", false, 8, AlinhamentoPdf.Centro, Cinza);
        }
        _y += comData ? 34 : 26;
        return this;
    }

    // ---------------------------------------------------------------- geração do arquivo

    public byte[] Gerar()
    {
        var total = _paginas.Count;
        var nImg = _imagens.Count;
        var xobjs = nImg == 0 ? "" : " /XObject << " + string.Join(" ", Enumerable.Range(0, nImg).Select(i => $"/Im{i} {8 + i} 0 R")) + " >>";
        var recursos = "<< /Font << /F1 3 0 R /F2 4 0 R /F3 5 0 R /F4 6 0 R /F5 7 0 R >>" + xobjs + " >>";
        var primeiraPagina = 8 + nImg + 1; // 1 catálogo, 2 páginas, 3-7 fontes, 8.. imagens, info, páginas
        var objetos = new List<byte[]>
        {
            Ascii("<< /Type /Catalog /Pages 2 0 R >>"),
            Ascii("<< /Type /Pages /Kids [" + string.Join(" ", Enumerable.Range(0, total).Select(i => $"{primeiraPagina + 2 * i} 0 R")) + $"] /Count {total} >>"),
            Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"),
            Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"),
            Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>"),
            Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>"),
            Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /ZapfDingbats >>")
        };
        foreach (var (jpg, w, h) in _imagens)
            objetos.Add(ObjetoImagem(jpg, w, h));
        var infoId = objetos.Count + 1;
        objetos.Add(Ascii($"<< /Title ({Escapar(_titulo)}) /Producer (Nexus LS) /CreationDate (D:{_emitidoEm:yyyyMMddHHmmss}) >>"));

        for (var p = 0; p < total; p++)
        {
            var conteudo = new StringBuilder(_paginas[p].ToString());
            DesenharRodape(conteudo, p + 1, total);
            var bytes = Comprimir(Encoding.Latin1.GetBytes(conteudo.ToString()));
            objetos.Add(Ascii(string.Create(CultureInfo.InvariantCulture,
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Largura} {Altura}] /Resources {recursos} /Contents {primeiraPagina + 2 * p + 1} 0 R >>")));
            objetos.Add(Concat(Ascii($"<< /Length {bytes.Length} /Filter /FlateDecode >>\nstream\n"), bytes, Ascii("\nendstream")));
        }
        return Montar(objetos, infoId);
    }

    /// <summary>PDF só com fotos (uma por página A4, ajustada e centralizada), para documentos escaneados pelo celular. Fotos que não são JPEG colorido são ignoradas.</summary>
    public static byte[] DeFotos(IReadOnlyList<byte[]> jpegs, string titulo)
    {
        var fotos = new List<(byte[] Jpg, int W, int H)>();
        foreach (var j in jpegs) if (TentarLerJpeg(j, out var w, out var h)) fotos.Add((j, w, h));
        if (fotos.Count == 0) throw new InvalidOperationException("Nenhuma foto válida para montar o PDF.");
        var n = fotos.Count;
        var objetos = new List<byte[]>
        {
            Ascii("<< /Type /Catalog /Pages 2 0 R >>"),
            Ascii("<< /Type /Pages /Kids [" + string.Join(" ", Enumerable.Range(0, n).Select(i => $"{4 + 3 * i} 0 R")) + $"] /Count {n} >>")
        };
        for (var i = 0; i < n; i++)
        {
            var (jpg, w, h) = fotos[i];
            var margem = 24.0;
            var esc = Math.Min((Largura - 2 * margem) / w, (Altura - 2 * margem) / h);
            var pw = w * esc; var ph = h * esc;
            var x = (Largura - pw) / 2; var y = (Altura - ph) / 2;
            objetos.Add(ObjetoImagem(jpg, w, h)); // 3 + 3i
            objetos.Add(Ascii(string.Create(CultureInfo.InvariantCulture,
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Largura} {Altura}] /Resources << /XObject << /Im0 {3 + 3 * i} 0 R >> >> /Contents {5 + 3 * i} 0 R >>"))); // 4 + 3i
            var conteudo = string.Create(CultureInfo.InvariantCulture, $"q {pw:0.##} 0 0 {ph:0.##} {x:0.##} {y:0.##} cm /Im0 Do Q");
            objetos.Add(Concat(Ascii($"<< /Length {conteudo.Length} >>\nstream\n"), Ascii(conteudo), Ascii("\nendstream"))); // 5 + 3i
        }
        var infoId = objetos.Count + 1;
        objetos.Add(Ascii($"<< /Title ({Escapar(titulo)}) /Producer (Nexus LS) /CreationDate (D:{DateTime.Now:yyyyMMddHHmmss}) >>"));
        return Montar(objetos, infoId);
    }

    internal static byte[] ObjetoImagem(byte[] jpg, int w, int h) =>
        Concat(Ascii($"<< /Type /XObject /Subtype /Image /Width {w} /Height {h} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpg.Length} >>\nstream\n"), jpg, Ascii("\nendstream"));

    internal static byte[] Montar(List<byte[]> objetos, int infoId)
    {
        using var saida = new MemoryStream();
        void Escrever(byte[] b) => saida.Write(b, 0, b.Length);
        Escrever(Ascii("%PDF-1.4\n"));
        var posicoes = new List<long>();
        for (var i = 0; i < objetos.Count; i++)
        {
            posicoes.Add(saida.Position);
            Escrever(Ascii($"{i + 1} 0 obj\n"));
            Escrever(objetos[i]);
            Escrever(Ascii("\nendobj\n"));
        }
        var xref = saida.Position;
        Escrever(Ascii($"xref\n0 {objetos.Count + 1}\n0000000000 65535 f \n"));
        foreach (var pos in posicoes) Escrever(Ascii($"{pos:D10} 00000 n \n"));
        Escrever(Ascii($"trailer\n<< /Size {objetos.Count + 1} /Root 1 0 R /Info {infoId} 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
        return saida.ToArray();
    }

    // ---------------------------------------------------------------- páginas, cabeçalho e rodapé

    private void NovaPagina()
    {
        _paginas.Add(new StringBuilder());
        DesenharCabecalho();
    }

    private void Garantir(double altura)
    {
        if (_emColuna) return; // dentro de duas colunas quem chama já reservou o espaço
        if (_y + altura > LimiteInferior) NovaPagina();
    }

    private void DesenharCabecalho()
    {
        var topo = Margem - 6;
        var x = Margem;
        if (_logo >= 0)
        {
            var (_, w, h) = _imagens[_logo];
            const double alt = 36.0;
            var larg = Math.Min(alt * w / h, 110);
            Atual.Append("q ").Append(Num(larg)).Append(" 0 0 ").Append(Num(alt)).Append(' ').Append(Num(x)).Append(' ')
                .Append(Num(Altura - topo - alt)).Append($" cm /Im{_logo} Do Q\n");
            x += larg + 12;
        }
        else
        {
            RetArredondado(x, topo, 36, 36, 6, Azul, null);
            Celula(x, topo + 22.5, 36, Iniciais(_empresa.Nome), true, 12, AlinhamentoPdf.Centro, "1 1 1");
            x += 48;
        }
        Texto(x, topo + 12, _empresa.Nome, true, 11.5, Escuro);
        var y = topo + 24;
        foreach (var linha in new[] { _empresa.Linha1, _empresa.Linha2 })
            if (!string.IsNullOrWhiteSpace(linha)) { Texto(x, y, linha!, false, 7.5, Cinza); y += 11; }

        var tam = 18.0;
        while (tam > 12 && Medir(_titulo, true, tam) > 260) tam -= 0.5;
        Texto(Largura - Margem - Medir(_titulo, true, tam), topo + 15, _titulo, true, tam, Escuro);
        var ys = topo + 30;
        foreach (var s in new[] { _sub1, _sub2 })
            if (!string.IsNullOrWhiteSpace(s)) { Texto(Largura - Margem - Medir(s!, false, 8.5), ys, s!, false, 8.5, Cinza); ys += 12; }

        var linhaY = Math.Max(topo + 50, ys + 2);
        Traco(Margem, linhaY, Largura - Margem, linhaY, Azul, 1.4);
        _y = linhaY + 14;
    }

    private void DesenharRodape(StringBuilder s, int pagina, int total)
    {
        var y = Altura - Margem + 8;
        var esquerda = $"Nexus LS · emitido em {_emitidoEm:dd/MM/yyyy} às {_emitidoEm:HH:mm} · {_rodape}";
        var direita = $"página {pagina} de {total}";
        Escrever(s, Margem, y, esquerda, false, 7, Cinza);
        Escrever(s, Largura - Margem - Medir(direita, false, 7), y, direita, false, 7, Cinza);
    }

    internal static string Iniciais(string nome)
    {
        var todas = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        var partes = todas.Where(p => p.Length > 2).ToList();
        if (partes.Count == 0) partes = todas;
        return partes.Count == 0 ? "N" : string.Concat(partes.Take(2).Select(p => char.ToUpperInvariant(p[0])));
    }

    // ---------------------------------------------------------------- desenho

    private void Texto(double x, double yDoTopo, string texto, bool negrito, double tamanho, string cor) =>
        Escrever(Atual, x, yDoTopo, texto, negrito, tamanho, cor);

    /// <summary>Setas, menos e visto não existem no Helvetica: saem pelas fontes Symbol (F4) e ZapfDingbats (F5) do PDF.</summary>
    private static readonly Dictionary<char, (string Fonte, char Codigo, int Largura)> Simbolos = new()
    {
        ['↑'] = ("F4", '\u00AD', 603), ['↓'] = ("F4", '\u00AF', 603), ['→'] = ("F4", '\u00AE', 987),
        ['−'] = ("F4", '-', 549), ['♥'] = ("F4", '©', 753), ['✓'] = ("F5", '3', 755), ['✕'] = ("F5", '6', 776)
    };

    private static void Escrever(StringBuilder s, double x, double yDoTopo, string texto, bool negrito, double tamanho, string cor, bool fixa = false) =>
        EscreverEm(s, x, Altura - yDoTopo, texto, negrito, tamanho, cor, fixa);

    /// <summary>Escreve com y em coordenadas do PDF (de baixo para cima); fontes F1-F5 como em <see cref="Gerar"/>.</summary>
    internal static void EscreverEm(StringBuilder s, double x, double yPdf, string texto, bool negrito, double tamanho, string cor, bool fixa = false)
    {
        var normal = fixa ? "F3" : negrito ? "F2" : "F1";
        s.Append(cor).Append(" rg BT ").Append(Num(x)).Append(' ').Append(Num(yPdf)).Append(" Td");
        var i = 0;
        while (i < texto.Length)
        {
            var j = i;
            if (Simbolos.TryGetValue(texto[i], out var sim))
            {
                while (j < texto.Length && Simbolos.TryGetValue(texto[j], out var o) && o.Fonte == sim.Fonte) j++;
                s.Append(" /").Append(sim.Fonte).Append(' ').Append(Num(tamanho)).Append(" Tf (")
                    .Append(Escapar(new string(texto[i..j].Select(c => Simbolos[c].Codigo).ToArray()))).Append(") Tj");
            }
            else
            {
                while (j < texto.Length && !Simbolos.ContainsKey(texto[j])) j++;
                s.Append(" /").Append(normal).Append(' ').Append(Num(tamanho)).Append(" Tf (").Append(Escapar(texto[i..j])).Append(") Tj");
            }
            i = j;
        }
        s.Append(" ET\n");
    }

    private void Celula(double x, double y, double largura, string texto, bool negrito, double tamanho, AlinhamentoPdf alinhamento, string cor, bool fixa = false)
    {
        var w = fixa ? texto.Length * 0.6 * tamanho : Medir(texto, negrito, tamanho);
        var px = alinhamento switch
        {
            AlinhamentoPdf.Direita => x + largura - 6 - w,
            AlinhamentoPdf.Centro => x + (largura - w) / 2,
            _ => x + 6
        };
        Escrever(Atual, px, y, texto, negrito, tamanho, cor, fixa);
    }

    /// <summary>Escreve uma célula com as marcas §selo, §barra, §caixa, §b, §c e §m.</summary>
    private void Marcado(double x, double y, double largura, string texto, bool negrito, AlinhamentoPdf alinhamento)
    {
        if (!texto.StartsWith('§')) { Celula(x, y, largura, texto, negrito, 9, alinhamento, Escuro); return; }
        var barra = texto.IndexOf('|');
        var marca = barra < 0 ? texto[1..] : texto[1..barra];
        var resto = barra < 0 ? "" : texto[(barra + 1)..];
        if (marca.StartsWith("selo:"))
        {
            var w = Medir(resto, true, 7.2) + 12;
            var px = alinhamento switch { AlinhamentoPdf.Direita => x + largura - 6 - w, AlinhamentoPdf.Centro => x + (largura - w) / 2, _ => x + 6 };
            Selo(px, y, resto, marca[5..], 7.2);
        }
        else if (marca.StartsWith("vs:"))
        {
            // "§vs:v|R$ 0,00|✓ Bateu": valor em negrito seguido de um selo, alinhados à direita.
            var partes = resto.Split('|', 2);
            var selo = partes.Length > 1 ? partes[1] : "";
            var ws = Medir(selo, true, 7.2) + 12;
            var wv = Medir(partes[0], true, 9);
            var px = x + largura - 6 - ws;
            Selo(px, y, selo, marca[3..], 7.2);
            Escrever(Atual, px - 6 - wv, y, partes[0], true, 9, Escuro);
        }
        else if (marca.StartsWith("barra:"))
        {
            var f = double.TryParse(marca[6..].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? Math.Clamp(v, 0, 1) : 0;
            var lb = Math.Max(20, Math.Min(60, largura - 46));
            RetArredondado(x + 6, y - 7, lb, 6, 3, BarraFundo, null);
            if (f > 0) RetArredondado(x + 6, y - 7, Math.Max(4, lb * f), 6, 3, Azul, null);
            Escrever(Atual, x + 6 + lb + 6, y, resto, false, 9, Cinza);
        }
        else if (marca == "caixa")
            RetArredondado(x + (largura - 54) / 2, y - 12.5, 54, 19, 3, null, "0.58 0.64 0.72");
        else if (marca == "b") Celula(x, y, largura, resto, true, 9, alinhamento, Escuro);
        else if (marca == "c") Celula(x, y, largura, resto, false, 9, alinhamento, Cinza);
        else if (marca == "m") Celula(x, y, largura, resto, false, 8.5, alinhamento, Cinza, fixa: true);
        else if (marca == "verm") Celula(x, y, largura, resto, true, 9, alinhamento, Vermelho);
        else Celula(x, y, largura, resto, negrito, 9, alinhamento, Escuro);
    }

    internal void Selo(double x, double yBase, string texto, string cor, double tam)
    {
        var (fundo, letra) = CoresDoSelo(cor);
        var w = Medir(texto, true, tam) + 12;
        RetArredondado(x, yBase - tam - 2.5, w, tam + 6.5, 3, fundo, null);
        Escrever(Atual, x + 6, yBase, texto, true, tam, letra);
    }

    internal static (string Fundo, string Letra) CoresDoSelo(string cor) => cor switch
    {
        "v" => ("0.863 0.988 0.906", "0.082 0.502 0.239"),
        "a" => ("0.996 0.953 0.78", "0.573 0.251 0.055"),
        "r" => ("0.996 0.886 0.886", "0.725 0.11 0.11"),
        "z" => ("0.859 0.918 0.996", "0.118 0.251 0.686"),
        _ => ("0.945 0.961 0.976", Cinza)
    };

    private void Check(double x, double yTopo, bool sim)
    {
        if (sim)
            Atual.Append(Verde).Append(" RG 1.4 w 1 J 1 j ").Append(Num(x + 1)).Append(' ').Append(Num(Altura - yTopo - 4.5)).Append(" m ")
                .Append(Num(x + 3.8)).Append(' ').Append(Num(Altura - yTopo - 7.5)).Append(" l ")
                .Append(Num(x + 9)).Append(' ').Append(Num(Altura - yTopo - 0.5)).Append(" l S 0 J 0 j\n");
        else
            Atual.Append(Vermelho).Append(" RG 1.3 w 1 J ").Append(Num(x + 1.5)).Append(' ').Append(Num(Altura - yTopo)).Append(" m ")
                .Append(Num(x + 8.5)).Append(' ').Append(Num(Altura - yTopo - 7)).Append(" l ").Append(Num(x + 8.5)).Append(' ').Append(Num(Altura - yTopo))
                .Append(" m ").Append(Num(x + 1.5)).Append(' ').Append(Num(Altura - yTopo - 7)).Append(" l S 0 J\n");
    }

    private void Qr(double x, double yTopo, double lado, bool[,] m)
    {
        var n = m.GetLength(0);
        var c = lado / n;
        var sb = Atual.Append("0 g\n");
        for (var i = 0; i < n; i++)
            for (var j = 0; j < m.GetLength(1); j++)
                if (m[i, j]) sb.Append(Ret(x + j * c, yTopo + i * c, c + 0.05, c + 0.05)).Append(" re\n");
        sb.Append("f\n");
    }

    private void Circulo(double cx, double cyTopo, double r, string cor)
    {
        const double k = 0.5523;
        var cy = Altura - cyTopo;
        Atual.Append(cor).Append(" rg ")
            .Append($"{Num(cx + r)} {Num(cy)} m ")
            .Append($"{Num(cx + r)} {Num(cy + k * r)} {Num(cx + k * r)} {Num(cy + r)} {Num(cx)} {Num(cy + r)} c ")
            .Append($"{Num(cx - k * r)} {Num(cy + r)} {Num(cx - r)} {Num(cy + k * r)} {Num(cx - r)} {Num(cy)} c ")
            .Append($"{Num(cx - r)} {Num(cy - k * r)} {Num(cx - k * r)} {Num(cy - r)} {Num(cx)} {Num(cy - r)} c ")
            .Append($"{Num(cx + k * r)} {Num(cy - r)} {Num(cx + r)} {Num(cy - k * r)} {Num(cx + r)} {Num(cy)} c f\n");
    }

    private void Traco(double x1, double y1, double x2, double y2, string cor, double espessura) =>
        Atual.Append(cor).Append(" RG ").Append(Num(espessura)).Append(" w ").Append(Num(x1)).Append(' ').Append(Num(Altura - y1)).Append(" m ")
            .Append(Num(x2)).Append(' ').Append(Num(Altura - y2)).Append(" l S\n");

    internal void RetArredondado(double x, double yTopo, double w, double h, double r, string? preenche, string? contorno, bool soTopo = false) =>
        Atual.Append(Arredondado(x, Altura - yTopo - h, w, h, r, preenche, contorno, soTopo));

    /// <summary>Retângulo de cantos redondos em coordenadas do PDF (y de baixo para cima).</summary>
    internal static string Arredondado(double x, double y, double w, double h, double r, string? preenche, string? contorno, bool soTopo = false)
    {
        r = Math.Max(0, Math.Min(r, Math.Min(w, h) / 2));
        const double k = 0.5523;
        var rb = soTopo ? 0 : r;
        var s = new StringBuilder();
        if (preenche is not null) s.Append(preenche).Append(" rg ");
        if (contorno is not null) s.Append(contorno).Append(" RG 0.8 w ");
        s.Append($"{Num(x + rb)} {Num(y)} m {Num(x + w - rb)} {Num(y)} l ");
        if (rb > 0) s.Append($"{Num(x + w - rb + k * rb)} {Num(y)} {Num(x + w)} {Num(y + rb - k * rb)} {Num(x + w)} {Num(y + rb)} c ");
        s.Append($"{Num(x + w)} {Num(y + h - r)} l ");
        s.Append($"{Num(x + w)} {Num(y + h - r + k * r)} {Num(x + w - r + k * r)} {Num(y + h)} {Num(x + w - r)} {Num(y + h)} c ");
        s.Append($"{Num(x + r)} {Num(y + h)} l ");
        s.Append($"{Num(x + r - k * r)} {Num(y + h)} {Num(x)} {Num(y + h - r + k * r)} {Num(x)} {Num(y + h - r)} c ");
        s.Append($"{Num(x)} {Num(y + rb)} l ");
        if (rb > 0) s.Append($"{Num(x)} {Num(y + rb - k * rb)} {Num(x + rb - k * rb)} {Num(y)} {Num(x + rb)} {Num(y)} c ");
        s.Append(preenche is not null && contorno is not null ? "B\n" : preenche is not null ? "f\n" : "S\n");
        return s.ToString();
    }

    private static string Ret(double x, double yTopo, double w, double h) => $"{Num(x)} {Num(Altura - yTopo - h)} {Num(w)} {Num(h)}";

    /// <summary>Quebra texto com trechos **negrito** em linhas; cada linha é uma lista de (texto, negrito).</summary>
    internal static List<List<(string T, bool N)>> QuebrarRico(string texto, double larguraMax, double tamanho)
    {
        var linhas = new List<List<(string T, bool N)>>();
        foreach (var paragrafo in (texto ?? "").ReplaceLineEndings("\n").Split('\n'))
        {
            // Cola = sem espaço antes ("**Contado**." não vira "Contado .").
            var palavras = new List<(string T, bool N, bool Cola)>();
            var negrito = false;
            var anterior = " ";
            foreach (var parte in paragrafo.Split("**"))
            {
                var ps = parte.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                for (var k = 0; k < ps.Length; k++)
                    palavras.Add((ps[k], negrito, k == 0 && palavras.Count > 0 && !parte.StartsWith(' ') && !anterior.EndsWith(' ')));
                if (parte.Length > 0) anterior = parte;
                negrito = !negrito;
            }
            var atual = new List<(string T, bool N)>();
            double w = 0;
            foreach (var (t, n, cola) in palavras)
            {
                var comEspaco = atual.Count == 0 || cola ? t : " " + t;
                var mw = Medir(comEspaco, n, tamanho);
                if (atual.Count > 0 && w + mw > larguraMax) { linhas.Add(atual); atual = new(); comEspaco = t; mw = Medir(t, n, tamanho); w = 0; }
                if (atual.Count > 0 && atual[^1].N == n) atual[^1] = (atual[^1].T + comEspaco, n); else atual.Add((comEspaco, n));
                w += mw;
            }
            linhas.Add(atual);
        }
        return linhas;
    }

    // ---------------------------------------------------------------- texto e medidas

    internal static List<string> Quebrar(string texto, double larguraMax, bool negrito, double tamanho)
    {
        var resultado = new List<string>();
        foreach (var paragrafo in (texto ?? "").ReplaceLineEndings("\n").Split('\n'))
        {
            var atual = "";
            foreach (var palavra in paragrafo.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var tentativa = atual.Length == 0 ? palavra : atual + " " + palavra;
                if (Medir(tentativa, negrito, tamanho) <= larguraMax || atual.Length == 0)
                {
                    atual = tentativa;
                    while (Medir(atual, negrito, tamanho) > larguraMax && atual.Length > 1) // palavra maior que a coluna: corta
                    {
                        var corte = atual.Length - 1;
                        while (corte > 1 && Medir(atual[..corte], negrito, tamanho) > larguraMax) corte--;
                        resultado.Add(atual[..corte]);
                        atual = atual[corte..];
                    }
                }
                else { resultado.Add(atual); atual = palavra; }
            }
            resultado.Add(atual);
        }
        return resultado;
    }

    public static double Medir(string texto, bool negrito, double tamanho)
    {
        var tabela = negrito ? LarguraNegrito : LarguraNormal;
        double soma = 0;
        foreach (var c in texto)
        {
            if (Simbolos.TryGetValue(c, out var sim)) { soma += sim.Largura; continue; }
            var b = Base(c);
            soma += b is >= (char)32 and <= (char)126 ? tabela[b - 32] : 556;
        }
        return soma * tamanho / 1000.0;
    }

    /// <summary>Letra acentuada mede como a letra sem acento.</summary>
    private static char Base(char c)
    {
        if (c < 128) return c;
        var d = c.ToString().Normalize(NormalizationForm.FormD);
        return d.Length > 0 && d[0] < 128 ? d[0] : '?';
    }

    private static readonly Dictionary<char, char> Windows1252 = new()
    {
        ['–'] = '\u0096', ['—'] = '\u0097', ['‘'] = '\u0091', ['’'] = '\u0092',
        ['“'] = '\u0093', ['”'] = '\u0094', ['•'] = '\u0095', ['€'] = '\u0080', ['…'] = '\u0085'
    };

    internal static string Escapar(string linha)
    {
        var sb = new StringBuilder();
        foreach (var c in linha)
        {
            if (c is '\\' or '(' or ')') sb.Append('\\').Append(c);
            else if (Windows1252.TryGetValue(c, out var b)) sb.Append(b);
            else if (c < 32) sb.Append(' ');
            else if (c > 255) sb.Append('?');
            else sb.Append(c);
        }
        return sb.ToString();
    }

    // ---------------------------------------------------------------- utilidades

    internal static string Num(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    internal static byte[] Ascii(string s) => Encoding.Latin1.GetBytes(s);
    internal static byte[] Concat(params byte[][] partes) => partes.SelectMany(p => p).ToArray();

    internal static byte[] Comprimir(byte[] dados)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(dados, 0, dados.Length);
        return ms.ToArray();
    }

    /// <summary>Lê a largura e a altura de um JPEG (marcador SOF). Só aceita JPEG de 3 componentes (colorido).</summary>
    internal static bool TentarLerJpeg(byte[] d, out int w, out int h)
    {
        w = h = 0;
        if (d.Length < 4 || d[0] != 0xFF || d[1] != 0xD8) return false;
        var i = 2;
        while (i + 9 < d.Length)
        {
            if (d[i] != 0xFF) { i++; continue; }
            var m = d[i + 1];
            if (m is 0xC0 or 0xC1 or 0xC2)
            {
                h = d[i + 5] << 8 | d[i + 6];
                w = d[i + 7] << 8 | d[i + 8];
                return d[i + 9] == 3 && w > 0 && h > 0;
            }
            if (m == 0xD8 || (m >= 0xD0 && m <= 0xD7) || m == 0x01) { i += 2; continue; }
            i += 2 + (d[i + 2] << 8 | d[i + 3]);
        }
        return false;
    }

    // Larguras da Helvetica (AFM) para os caracteres 32..126, em milésimos de em.
    private static readonly int[] LarguraNormal =
    {
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584
    };

    private static readonly int[] LarguraNegrito =
    {
        278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 333, 333, 584, 584, 584, 611,
        975, 722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778,
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 333, 278, 333, 584, 556,
        333, 556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889, 611, 611,
        611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500, 389, 280, 389, 584
    };
}
