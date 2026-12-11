// Núcleo do scanner: funções puras sobre pixels RGBA (rodam no navegador e nos testes em Node).
export type Pt = { x: number; y: number };
export type Quad = [Pt, Pt, Pt, Pt]; // topo-esq, topo-dir, baixo-dir, baixo-esq
export type Imagem = { data: Uint8ClampedArray; width: number; height: number };
export type Modo = "original" | "cor" | "documento" | "pb";

const lum = (d: Uint8ClampedArray, i: number) => (d[i] * 299 + d[i + 1] * 587 + d[i + 2] * 114) / 1000;

export function cinza(img: Imagem): Uint8Array {
  const g = new Uint8Array(img.width * img.height);
  for (let i = 0, p = 0; p < g.length; p++, i += 4) g[p] = lum(img.data, i);
  return g;
}

function desfocar(g: Uint8Array, w: number, h: number, r: number): Uint8Array {
  // média por caixa, separável
  const tmp = new Float32Array(w * h), out = new Uint8Array(w * h);
  for (let y = 0; y < h; y++) {
    let soma = 0;
    for (let x = -r; x <= r; x++) soma += g[y * w + Math.min(w - 1, Math.max(0, x))];
    for (let x = 0; x < w; x++) {
      tmp[y * w + x] = soma / (2 * r + 1);
      soma += g[y * w + Math.min(w - 1, x + r + 1)] - g[y * w + Math.max(0, x - r)];
    }
  }
  for (let x = 0; x < w; x++) {
    let soma = 0;
    for (let y = -r; y <= r; y++) soma += tmp[Math.min(h - 1, Math.max(0, y)) * w + x];
    for (let y = 0; y < h; y++) {
      out[y * w + x] = soma / (2 * r + 1);
      soma += tmp[Math.min(h - 1, y + r + 1) * w + x] - tmp[Math.max(0, y - r) * w + x];
    }
  }
  return out;
}

export function otsu(g: Uint8Array): number {
  const hist = new Array(256).fill(0);
  for (const v of g) hist[v]++;
  const total = g.length;
  let soma = 0;
  for (let i = 0; i < 256; i++) soma += i * hist[i];
  let somaB = 0, wB = 0, melhor = 0, limiar = 128;
  for (let t = 0; t < 256; t++) {
    wB += hist[t];
    if (!wB) continue;
    const wF = total - wB;
    if (!wF) break;
    somaB += t * hist[t];
    const d = somaB / wB - (soma - somaB) / wF;
    const v = wB * wF * d * d;
    if (v > melhor) { melhor = v; limiar = t; }
  }
  return limiar;
}

/** Maior região conexa (4 vizinhos) da máscara; devolve área, cantos e lados da borda que ela toca. */
function maiorRegiao(mask: Uint8Array, w: number, h: number) {
  const visto = new Uint8Array(w * h);
  const pilha = new Int32Array(w * h);
  let melhor: { area: number; q: Quad; lados: number } | null = null;
  for (let s = 0; s < mask.length; s++) {
    if (!mask[s] || visto[s]) continue;
    let topo = 0, area = 0, lados = 0;
    const tocou = [false, false, false, false];
    let tl = { x: 0, y: 0, v: Infinity }, br = { x: 0, y: 0, v: -Infinity }, tr = { x: 0, y: 0, v: -Infinity }, bl = { x: 0, y: 0, v: Infinity };
    pilha[topo++] = s; visto[s] = 1;
    while (topo) {
      const p = pilha[--topo]; const x = p % w, y = (p / w) | 0;
      area++;
      const a = x + y, b = x - y;
      if (a < tl.v) tl = { x, y, v: a };
      if (a > br.v) br = { x, y, v: a };
      if (b > tr.v) tr = { x, y, v: b };
      if (b < bl.v) bl = { x, y, v: b };
      if (x === 0) tocou[0] = true; if (x === w - 1) tocou[1] = true;
      if (y === 0) tocou[2] = true; if (y === h - 1) tocou[3] = true;
      if (x > 0 && mask[p - 1] && !visto[p - 1]) { visto[p - 1] = 1; pilha[topo++] = p - 1; }
      if (x < w - 1 && mask[p + 1] && !visto[p + 1]) { visto[p + 1] = 1; pilha[topo++] = p + 1; }
      if (y > 0 && mask[p - w] && !visto[p - w]) { visto[p - w] = 1; pilha[topo++] = p - w; }
      if (y < h - 1 && mask[p + w] && !visto[p + w]) { visto[p + w] = 1; pilha[topo++] = p + w; }
    }
    lados = tocou.filter(Boolean).length;
    if (!melhor || area > melhor.area) melhor = { area, q: [tl, tr, br, bl], lados };
  }
  return melhor;
}

/**
 * Encontra a folha (região clara maior que contrasta com o fundo). Recebe imagem reduzida (~320 px).
 * Devolve os 4 cantos ou null quando a folha ocupa o quadro todo / não foi encontrada.
 */
export function detectarCantos(img: Imagem): Quad | null {
  const { width: w, height: h } = img;
  const g = desfocar(cinza(img), w, h, 2);
  const t = otsu(g);
  const total = w * h;
  let escolhido: { area: number; q: Quad } | null = null;
  for (const inverter of [false, true]) {
    const mask = new Uint8Array(total);
    for (let i = 0; i < total; i++) mask[i] = (g[i] > t) !== inverter ? 1 : 0;
    const r = maiorRegiao(mask, w, h);
    if (!r) continue;
    const fr = r.area / total;
    if (fr < 0.12 || fr > 0.97 || r.lados > 2) continue;
    if (!escolhido || r.area > escolhido.area) escolhido = r;
  }
  if (!escolhido) return null;
  const q = escolhido.q;
  const dist = (a: Pt, b: Pt) => Math.hypot(a.x - b.x, a.y - b.y);
  if (Math.min(dist(q[0], q[1]), dist(q[1], q[2]), dist(q[2], q[3]), dist(q[3], q[0])) < Math.min(w, h) * 0.15) return null;
  return q.map((p) => ({ x: p.x, y: p.y })) as Quad;
}

export const escalarQuad = (q: Quad, f: number): Quad => q.map((p) => ({ x: p.x * f, y: p.y * f })) as Quad;

/** Resolve o sistema 8x8 da homografia dst(retângulo) -> src(quad). */
function homografia(dst: Pt[], src: Pt[]): number[] {
  const A: number[][] = [];
  for (let i = 0; i < 4; i++) {
    const { x, y } = dst[i], { x: u, y: v } = src[i];
    A.push([x, y, 1, 0, 0, 0, -u * x, -u * y, u]);
    A.push([0, 0, 0, x, y, 1, -v * x, -v * y, v]);
  }
  for (let c = 0; c < 8; c++) {
    let m = c;
    for (let r = c + 1; r < 8; r++) if (Math.abs(A[r][c]) > Math.abs(A[m][c])) m = r;
    [A[c], A[m]] = [A[m], A[c]];
    for (let r = c + 1; r < 8; r++) {
      const f = A[r][c] / A[c][c];
      for (let k = c; k < 9; k++) A[r][k] -= f * A[c][k];
    }
  }
  const x = new Array(8).fill(0);
  for (let r = 7; r >= 0; r--) {
    let s = A[r][8];
    for (let k = r + 1; k < 8; k++) s -= A[r][k] * x[k];
    x[r] = s / A[r][r];
  }
  return x;
}

/** Endireita a folha: recorta o quad e corrige a perspectiva (amostragem bilinear). */
export function corrigirPerspectiva(img: Imagem, q: Quad, maxLado = 2200): Imagem {
  const d = (a: Pt, b: Pt) => Math.hypot(a.x - b.x, a.y - b.y);
  let W = Math.max(d(q[0], q[1]), d(q[3], q[2])), H = Math.max(d(q[0], q[3]), d(q[1], q[2]));
  const k = Math.min(1, maxLado / Math.max(W, H));
  W = Math.max(2, Math.round(W * k)); H = Math.max(2, Math.round(H * k));
  const c = homografia([{ x: 0, y: 0 }, { x: W - 1, y: 0 }, { x: W - 1, y: H - 1 }, { x: 0, y: H - 1 }], q);
  const out = new Uint8ClampedArray(W * H * 4);
  const { data, width: sw, height: sh } = img;
  for (let y = 0; y < H; y++) {
    for (let x = 0; x < W; x++) {
      const z = c[6] * x + c[7] * y + 1;
      const u = (c[0] * x + c[1] * y + c[2]) / z, v = (c[3] * x + c[4] * y + c[5]) / z;
      const x0 = Math.max(0, Math.min(sw - 2, Math.floor(u))), y0 = Math.max(0, Math.min(sh - 2, Math.floor(v)));
      const fx = Math.max(0, Math.min(1, u - x0)), fy = Math.max(0, Math.min(1, v - y0));
      const o = (y * W + x) * 4;
      for (let ch = 0; ch < 4; ch++) {
        const a = data[(y0 * sw + x0) * 4 + ch], b = data[(y0 * sw + x0 + 1) * 4 + ch];
        const cc = data[((y0 + 1) * sw + x0) * 4 + ch], dd = data[((y0 + 1) * sw + x0 + 1) * 4 + ch];
        out[o + ch] = a * (1 - fx) * (1 - fy) + b * fx * (1 - fy) + cc * (1 - fx) * fy + dd * fx * fy;
      }
    }
  }
  return { data: out, width: W, height: H };
}

export function rotacionar(img: Imagem, quartos: number): Imagem {
  const n = ((quartos % 4) + 4) % 4;
  if (n === 0) return img;
  const { width: w, height: h, data } = img;
  const W = n === 2 ? w : h, H = n === 2 ? h : w;
  const out = new Uint8ClampedArray(W * H * 4);
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
    const [nx, ny] = n === 1 ? [h - 1 - y, x] : n === 2 ? [w - 1 - x, h - 1 - y] : [y, w - 1 - x];
    const s = (y * w + x) * 4, o = (ny * W + nx) * 4;
    out[o] = data[s]; out[o + 1] = data[s + 1]; out[o + 2] = data[s + 2]; out[o + 3] = data[s + 3];
  }
  return { data: out, width: W, height: H };
}

/** Estima a iluminação do fundo (máximo por bloco + suavização) para tirar sombras e fundo cinza. */
function fundo(img: Imagem): { bg: Float32Array; bw: number; bh: number; f: number } {
  const f = 8, bw = Math.ceil(img.width / f), bh = Math.ceil(img.height / f);
  const max = new Uint8Array(bw * bh);
  for (let y = 0; y < img.height; y++) for (let x = 0; x < img.width; x++) {
    const v = lum(img.data, (y * img.width + x) * 4), b = ((y / f) | 0) * bw + ((x / f) | 0);
    if (v > max[b]) max[b] = v;
  }
  const sm = desfocar(max, bw, bh, 2);
  return { bg: Float32Array.from(sm), bw, bh, f };
}

function bgEm(b: ReturnType<typeof fundo>, x: number, y: number) {
  const gx = Math.min(b.bw - 1, Math.max(0, x / b.f - 0.5)), gy = Math.min(b.bh - 1, Math.max(0, y / b.f - 0.5));
  const x0 = Math.floor(gx), y0 = Math.floor(gy), x1 = Math.min(b.bw - 1, x0 + 1), y1 = Math.min(b.bh - 1, y0 + 1);
  const fx = gx - x0, fy = gy - y0;
  return b.bg[y0 * b.bw + x0] * (1 - fx) * (1 - fy) + b.bg[y0 * b.bw + x1] * fx * (1 - fy) + b.bg[y1 * b.bw + x0] * (1 - fx) * fy + b.bg[y1 * b.bw + x1] * fx * fy;
}

/** Melhora o contraste do documento. "cor" mantém cores; "documento" clareia o papel; "pb" deixa preto e branco. */
export function melhorar(img: Imagem, modo: Modo): Imagem {
  if (modo === "original") return img;
  const b = fundo(img);
  const out = new Uint8ClampedArray(img.data.length);
  const { width: w, height: h, data } = img;
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
    const i = (y * w + x) * 4, bg = Math.max(40, bgEm(b, x, y)), k = 255 / bg;
    if (modo === "pb") {
      const v = (lum(data, i) * k) / 255; // 1 = papel
      const s = Math.max(0, Math.min(1, (v - 0.5) / 0.4));
      const o = s * s * (3 - 2 * s) * 255;
      out[i] = out[i + 1] = out[i + 2] = o;
    } else if (modo === "documento") {
      const v = Math.max(0, Math.min(1, ((lum(data, i) * k) / 255 - 0.2) / 0.7));
      out[i] = out[i + 1] = out[i + 2] = Math.pow(v, 1.4) * 255;
    } else {
      for (let c = 0; c < 3; c++) {
        const v = Math.max(0, Math.min(1, (data[i + c] * k / 255 - 0.08) / 0.9));
        out[i + c] = Math.pow(v, 1.15) * 255;
      }
    }
    out[i + 3] = 255;
  }
  return { data: out, width: w, height: h };
}
