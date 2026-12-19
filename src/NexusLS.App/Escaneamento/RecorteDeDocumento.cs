using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NexusLS.App.Escaneamento;

/// <summary>
/// "Digitaliza" a foto de uma folha: acha o papel na foto, recorta só ele, endireita (mesmo se a foto foi tirada torta)
/// e clareia o fundo do papel. Tudo no computador, sem internet e sem programa extra.
/// Se não achar o papel com segurança, devolve a foto como veio (nunca estraga a foto).
/// </summary>
public static class RecorteDeDocumento
{
    private const int LadoDeAnalise = 480;
    private const double AreaMinima = 0.08;   // o papel precisa ocupar pelo menos 8% da foto
    private const double AreaMaxima = 0.985;  // acima disso a foto já é só o papel (nada para recortar)

    /// <summary>Um ponto (x, y) em pixels da foto.</summary>
    public readonly record struct Ponto(double X, double Y);

    /// <summary>Os 4 cantos do papel: cima-esquerda, cima-direita, baixo-direita, baixo-esquerda.</summary>
    public readonly record struct Quadro(Ponto Ce, Ponto Cd, Ponto Bd, Ponto Be);

    /// <summary>Recorta o papel de uma foto JPEG. Devolve um JPEG novo, ou a própria foto se não achou o papel.</summary>
    public static byte[] Recortar(byte[] jpeg)
    {
        try
        {
            var (px, w, h) = Decodificar(jpeg);
            var quadro = Achar(px, w, h);
            if (quadro is null) return jpeg;
            var (saida, sw, sh) = Endireitar(px, w, h, quadro.Value);
            Clarear(saida);
            return Codificar(saida, sw, sh);
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or InvalidOperationException or ArgumentException or FileFormatException)
        {
            return jpeg;
        }
    }

    // ───────────── achar o papel ─────────────

    /// <summary>Acha os 4 cantos do papel numa imagem BGRA, ou nulo se não houver um papel claro.</summary>
    public static Quadro? Achar(byte[] bgra, int w, int h)
    {
        var escala = Math.Min(1.0, (double)LadoDeAnalise / Math.Max(w, h));
        var aw = Math.Max(8, (int)Math.Round(w * escala));
        var ah = Math.Max(8, (int)Math.Round(h * escala));
        var cinza = FecharCinza(Reduzir(bgra, w, h, aw, ah), aw, ah, 3);   // apaga as letras: o papel vira uma mancha clara só

        // Testa cortes cada vez mais claros: o primeiro em que sobra uma mancha BEM retangular é o papel
        // (cortes baixos misturam o papel com a mesa clara; os altos já separam).
        var baseLimiar = EscolherLimiar(cinza);
        Quadro? achado = null;
        for (var limiar = baseLimiar; limiar <= Math.Min(250, baseLimiar + 72); limiar += 8)
        {
            var q = TentarCorte(cinza, aw, ah, limiar);
            if (q is not null) { achado = q; break; }
        }
        if (achado is null) return null;
        var quad = achado.Value;

        double s = 1 / escala;
        Ponto Ampliar(Ponto p) => new(Math.Clamp((p.X + 0.5) * s, 0, w - 1), Math.Clamp((p.Y + 0.5) * s, 0, h - 1));
        return new Quadro(Ampliar(quad.Ce), Ampliar(quad.Cd), Ampliar(quad.Bd), Ampliar(quad.Be));
    }

    /// <summary>Corta no tom dado e vê se a maior mancha clara é um retângulo (papel). Devolve os cantos, ou nulo.</summary>
    private static Quadro? TentarCorte(byte[] cinza, int aw, int ah, int limiar)
    {
        var mascara = new bool[aw * ah];
        for (var i = 0; i < mascara.Length; i++) mascara[i] = cinza[i] > limiar;

        // abre (tira fiapos que ligam o papel ao resto) e pega o maior pedaço claro
        mascara = Dilatar(Erodir(mascara, aw, ah, 3), aw, ah, 3);
        var pedaco = MaiorPedaco(mascara, aw, ah);
        if (pedaco.Count < aw * ah * AreaMinima) return null;

        var casco = CascoConvexo(pedaco.Pontos);
        if (casco.Count < 3) return null;
        var fracao = AreaDoPoligono(casco) / (aw * (double)ah);
        if (fracao < AreaMinima || fracao > AreaMaxima) return null;

        var quad = QuatroCantos(casco);
        if (quad is null) return null;

        // o papel é um retângulo: a mancha tem que encher o quadrilátero (se sobra vazio, ainda tem mesa grudada)
        var areaQuad = AreaDoPoligono(new List<Ponto> { quad.Value.Ce, quad.Value.Cd, quad.Value.Bd, quad.Value.Be });
        if (areaQuad <= 0 || pedaco.Count < areaQuad * 0.88 || pedaco.Count > areaQuad * 1.1) return null;
        return quad;
    }

    /// <summary>Fechamento em tons de cinza (máximo e depois mínimo): some com o que é escuro e fino, como as letras do papel.</summary>
    private static byte[] FecharCinza(byte[] c, int w, int h, int r)
    {
        byte[] Filtro(byte[] a, bool maximo)
        {
            // separado em horizontal e vertical (equivale ao quadrado, bem mais rápido)
            var t = new byte[a.Length]; var o = new byte[a.Length];
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    int v = maximo ? 0 : 255;
                    for (var d = -r; d <= r; d++) { var xx = x + d; if (xx < 0 || xx >= w) continue; var q = a[y * w + xx]; v = maximo ? Math.Max(v, q) : Math.Min(v, q); }
                    t[y * w + x] = (byte)v;
                }
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                {
                    int v = maximo ? 0 : 255;
                    for (var d = -r; d <= r; d++) { var yy = y + d; if (yy < 0 || yy >= h) continue; var q = t[yy * w + x]; v = maximo ? Math.Max(v, q) : Math.Min(v, q); }
                    o[y * w + x] = (byte)v;
                }
            return o;
        }
        return Filtro(Filtro(c, true), false);
    }

    private static byte[] Reduzir(byte[] bgra, int w, int h, int aw, int ah)
    {
        var cinza = new byte[aw * ah];
        for (var y = 0; y < ah; y++)
        {
            var y0 = y * h / ah; var y1 = Math.Max(y0 + 1, (y + 1) * h / ah);
            for (var x = 0; x < aw; x++)
            {
                var x0 = x * w / aw; var x1 = Math.Max(x0 + 1, (x + 1) * w / aw);
                long soma = 0; var n = 0;
                for (var yy = y0; yy < y1; yy++)
                    for (var xx = x0; xx < x1; xx++)
                    {
                        var i = (yy * w + xx) * 4;
                        // luminância; o papel é claro e SEM cor forte, então a saturação baixa também conta a favor
                        int b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
                        var lum = (r * 299 + g * 587 + b * 114) / 1000;
                        var sat = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
                        soma += Math.Max(0, lum - sat / 3);
                        n++;
                    }
                cinza[y * aw + x] = (byte)(soma / n);
            }
        }
        return cinza;
    }

    /// <summary>
    /// Separa o papel do resto. O primeiro corte costuma separar o TEXTO escuro do resto; se o que sobrou ainda tem
    /// dois grupos bem diferentes (mesa e papel), corta de novo entre eles.
    /// </summary>
    private static int EscolherLimiar(byte[] cinza)
    {
        var t1 = Otsu(cinza, 0);
        var claros = cinza.Where(v => v > t1).ToArray();
        if (claros.Length < cinza.Length * 0.15) return t1;
        var t2 = Otsu(claros, t1 + 1);
        double somaB = 0, somaF = 0; long nB = 0, nF = 0;
        foreach (var v in claros) { if (v > t2) { somaF += v; nF++; } else { somaB += v; nB++; } }
        if (nB < cinza.Length * 0.08 || nF < cinza.Length * 0.08) return t1;
        return somaF / nF - somaB / nB >= 28 ? t2 : t1;
    }

    private static int Otsu(byte[] cinza, int minimo)
    {
        var hist = new int[256];
        foreach (var v in cinza) hist[v]++;
        long total = cinza.Length, somaTotal = 0;
        for (var i = 0; i < 256; i++) somaTotal += (long)i * hist[i];
        long somaF = 0, pesoF = 0; double melhor = -1; var limiar = 127;
        for (var t = 0; t < 256; t++)
        {
            pesoF += hist[t]; if (pesoF == 0) continue;
            var pesoB = total - pesoF; if (pesoB == 0) break;
            somaF += (long)t * hist[t];
            double mf = (double)somaF / pesoF, mb = (double)(somaTotal - somaF) / pesoB;
            var v = (double)pesoF * pesoB * (mf - mb) * (mf - mb);
            if (v > melhor) { melhor = v; limiar = t; }
        }
        return limiar;
    }

    private static bool[] Erodir(bool[] m, int w, int h, int r)
    {
        var o = new bool[m.Length];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var ok = m[y * w + x];
                for (var dy = -r; dy <= r && ok; dy++)
                    for (var dx = -r; dx <= r; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;   // fora da foto não conta contra o papel
                        if (!m[yy * w + xx]) { ok = false; break; }
                    }
                o[y * w + x] = ok;
            }
        return o;
    }

    private static bool[] Dilatar(bool[] m, int w, int h, int r)
    {
        var o = new bool[m.Length];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                if (!m[y * w + x]) continue;
                for (var dy = -r; dy <= r; dy++)
                    for (var dx = -r; dx <= r; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx >= 0 && yy >= 0 && xx < w && yy < h) o[yy * w + xx] = true;
                    }
            }
        return o;
    }

    private sealed class Pedaco { public int Count; public List<Ponto> Pontos = new(); }

    private static Pedaco MaiorPedaco(bool[] m, int w, int h)
    {
        var visto = new bool[m.Length];
        var melhor = new Pedaco();
        var fila = new Queue<int>();
        for (var ini = 0; ini < m.Length; ini++)
        {
            if (!m[ini] || visto[ini]) continue;
            var atual = new List<Ponto>(); var n = 0;
            visto[ini] = true; fila.Enqueue(ini);
            while (fila.Count > 0)
            {
                var p = fila.Dequeue(); int x = p % w, y = p / w; n++;
                // só guarda a borda do pedaço (basta para o casco e economiza memória)
                if (x == 0 || y == 0 || x == w - 1 || y == h - 1 || !m[p - 1] || !m[p + 1] || !m[p - w] || !m[p + w]) atual.Add(new Ponto(x, y));
                for (var k = 0; k < 4; k++)
                {
                    int xx = x + (k == 0 ? -1 : k == 1 ? 1 : 0), yy = y + (k == 2 ? -1 : k == 3 ? 1 : 0);
                    if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                    var q = yy * w + xx;
                    if (m[q] && !visto[q]) { visto[q] = true; fila.Enqueue(q); }
                }
            }
            if (n > melhor.Count) melhor = new Pedaco { Count = n, Pontos = atual };
        }
        return melhor;
    }

    private static List<Ponto> CascoConvexo(List<Ponto> pontos)
    {
        var p = pontos.Distinct().OrderBy(a => a.X).ThenBy(a => a.Y).ToList();
        if (p.Count < 3) return p;
        static double Cruz(Ponto o, Ponto a, Ponto b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        var casco = new List<Ponto>();
        foreach (var x in p) { while (casco.Count >= 2 && Cruz(casco[^2], casco[^1], x) <= 0) casco.RemoveAt(casco.Count - 1); casco.Add(x); }
        var baixo = casco.Count + 1;
        for (var i = p.Count - 2; i >= 0; i--) { while (casco.Count >= baixo && Cruz(casco[^2], casco[^1], p[i]) <= 0) casco.RemoveAt(casco.Count - 1); casco.Add(p[i]); }
        casco.RemoveAt(casco.Count - 1);
        return casco;
    }

    private static double AreaDoPoligono(List<Ponto> v)
    {
        double a = 0;
        for (var i = 0; i < v.Count; i++) { var p = v[i]; var q = v[(i + 1) % v.Count]; a += p.X * q.Y - q.X * p.Y; }
        return Math.Abs(a) / 2;
    }

    /// <summary>
    /// Os 4 cantos do papel a partir do casco: acha o retângulo girado de menor área (serve para qualquer ângulo)
    /// e, para cada canto dele, pega o ponto do casco mais perto. Assim a foto tirada de lado (perspectiva) também sai reta.
    /// </summary>
    private static Quadro? QuatroCantos(List<Ponto> casco)
    {
        double melhorArea = double.MaxValue, melhorAng = 0;
        double mx0 = 0, mx1 = 0, my0 = 0, my1 = 0;
        for (var i = 0; i < casco.Count; i++)
        {
            var a = casco[i]; var b = casco[(i + 1) % casco.Count];
            var ang = Math.Atan2(b.Y - a.Y, b.X - a.X);
            double c = Math.Cos(-ang), s = Math.Sin(-ang);
            double x0 = double.MaxValue, x1 = double.MinValue, y0 = double.MaxValue, y1 = double.MinValue;
            foreach (var p in casco)
            {
                var rx = p.X * c - p.Y * s; var ry = p.X * s + p.Y * c;
                x0 = Math.Min(x0, rx); x1 = Math.Max(x1, rx); y0 = Math.Min(y0, ry); y1 = Math.Max(y1, ry);
            }
            var area = (x1 - x0) * (y1 - y0);
            if (area < melhorArea) { melhorArea = area; melhorAng = ang; mx0 = x0; mx1 = x1; my0 = y0; my1 = y1; }
        }
        if (melhorArea <= 0 || double.IsInfinity(melhorArea)) return null;

        double cc = Math.Cos(melhorAng), ss = Math.Sin(melhorAng);
        Ponto Voltar(double rx, double ry) => new(rx * cc - ry * ss, rx * ss + ry * cc);
        var cantos = new[] { Voltar(mx0, my0), Voltar(mx1, my0), Voltar(mx1, my1), Voltar(mx0, my1) };
        var reais = cantos.Select(k => casco.OrderBy(p => (p.X - k.X) * (p.X - k.X) + (p.Y - k.Y) * (p.Y - k.Y)).First()).ToArray();
        if (reais.Distinct().Count() < 4) return null;

        // põe na ordem: cima-esquerda, cima-direita, baixo-direita, baixo-esquerda
        var ordenados = reais.OrderBy(p => p.Y).ToArray();
        var cima = ordenados.Take(2).OrderBy(p => p.X).ToArray();
        var baixo = ordenados.Skip(2).OrderBy(p => p.X).ToArray();
        return new Quadro(cima[0], cima[1], baixo[1], baixo[0]);
    }

    // ───────────── endireitar ─────────────

    private static double Dist(Ponto a, Ponto b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>Tira o papel do quadrilátero e o deixa como retângulo reto, na resolução da foto.</summary>
    public static (byte[] Bgra, int W, int H) Endireitar(byte[] bgra, int w, int h, Quadro q)
    {
        var sw = (int)Math.Round((Dist(q.Ce, q.Cd) + Dist(q.Be, q.Bd)) / 2);
        var sh = (int)Math.Round((Dist(q.Ce, q.Be) + Dist(q.Cd, q.Bd)) / 2);
        sw = Math.Clamp(sw, 16, 4000); sh = Math.Clamp(sh, 16, 6000);
        var saida = new byte[sw * sh * 4];
        for (var y = 0; y < sh; y++)
        {
            var v = (y + 0.5) / sh;
            Ponto esq = new(q.Ce.X + (q.Be.X - q.Ce.X) * v, q.Ce.Y + (q.Be.Y - q.Ce.Y) * v);
            Ponto dir = new(q.Cd.X + (q.Bd.X - q.Cd.X) * v, q.Cd.Y + (q.Bd.Y - q.Cd.Y) * v);
            for (var x = 0; x < sw; x++)
            {
                var u = (x + 0.5) / sw;
                Amostrar(bgra, w, h, esq.X + (dir.X - esq.X) * u, esq.Y + (dir.Y - esq.Y) * u, saida, (y * sw + x) * 4);
            }
        }
        return (saida, sw, sh);
    }

    private static void Amostrar(byte[] src, int w, int h, double fx, double fy, byte[] dst, int di)
    {
        fx = Math.Clamp(fx - 0.5, 0, w - 1); fy = Math.Clamp(fy - 0.5, 0, h - 1);
        int x0 = (int)fx, y0 = (int)fy, x1 = Math.Min(x0 + 1, w - 1), y1 = Math.Min(y0 + 1, h - 1);
        double tx = fx - x0, ty = fy - y0;
        for (var c = 0; c < 3; c++)
        {
            var a = src[(y0 * w + x0) * 4 + c] * (1 - tx) + src[(y0 * w + x1) * 4 + c] * tx;
            var b = src[(y1 * w + x0) * 4 + c] * (1 - tx) + src[(y1 * w + x1) * 4 + c] * tx;
            dst[di + c] = (byte)Math.Round(a * (1 - ty) + b * ty);
        }
        dst[di + 3] = 255;
    }

    /// <summary>Clareia o papel (o branco vira branco) sem estourar o texto: estica o claro até 255 e dá um pouco de contraste.</summary>
    private static void Clarear(byte[] bgra)
    {
        var hist = new int[256]; var n = bgra.Length / 4;
        for (var i = 0; i < bgra.Length; i += 4) hist[(bgra[i] * 114 + bgra[i + 1] * 587 + bgra[i + 2] * 299) / 1000]++;
        int Percentil(double f) { var alvo = (long)(n * f); long s = 0; for (var v = 0; v < 256; v++) { s += hist[v]; if (s >= alvo) return v; } return 255; }
        int preto = Percentil(0.01), branco = Percentil(0.80);
        if (branco - preto < 40) return;   // foto sem contraste: não mexe
        var tabela = new byte[256];
        for (var v = 0; v < 256; v++)
        {
            var t = Math.Clamp((v - preto) / (double)(branco - preto), 0, 1);
            tabela[v] = (byte)Math.Round(255 * Math.Pow(t, 1.15));
        }
        for (var i = 0; i < bgra.Length; i += 4) { bgra[i] = tabela[bgra[i]]; bgra[i + 1] = tabela[bgra[i + 1]]; bgra[i + 2] = tabela[bgra[i + 2]]; }
    }

    // ───────────── ler e gravar JPEG ─────────────

    private static (byte[] Bgra, int W, int H) Decodificar(byte[] jpeg)
    {
        using var ms = new MemoryStream(jpeg);
        var dec = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var conv = new FormatConvertedBitmap(dec.Frames[0], PixelFormats.Bgra32, null, 0);
        int w = conv.PixelWidth, h = conv.PixelHeight;
        var px = new byte[w * h * 4];
        conv.CopyPixels(px, w * 4, 0);
        return (px, w, h);
    }

    private static byte[] Codificar(byte[] bgra, int w, int h)
    {
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bgra, w * 4);
        var enc = new JpegBitmapEncoder { QualityLevel = 88 };
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }
}
