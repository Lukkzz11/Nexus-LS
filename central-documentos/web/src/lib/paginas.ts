import { corrigirPerspectiva, detectarCantos, escalarQuad, melhorar, rotacionar, type Imagem, type Modo, type Quad } from "./scanner";
import { montarPdf } from "./pdf";

export type Pagina = {
  id: string;
  original: Blob; // preservado sem alterações até o envio ser confirmado
  quad?: Quad | null; // undefined = ainda não analisada; null = folha não encontrada
  recorte: boolean;
  modo: Modo;
  giro: number; // quartos de volta
};

const MAX_LADO = 2400;

async function bitmapDe(b: Blob) {
  return createImageBitmap(b, { imageOrientation: "from-image" });
}
function pixels(src: CanvasImageSource, w: number, h: number): Imagem {
  const c = document.createElement("canvas");
  c.width = w; c.height = h;
  const ctx = c.getContext("2d", { willReadFrequently: true })!;
  ctx.drawImage(src, 0, 0, w, h);
  const d = ctx.getImageData(0, 0, w, h);
  return { data: d.data, width: w, height: h };
}
function paraCanvas(img: Imagem): HTMLCanvasElement {
  const c = document.createElement("canvas");
  c.width = img.width; c.height = img.height;
  c.getContext("2d")!.putImageData(new ImageData(new Uint8ClampedArray(img.data), img.width, img.height), 0, 0);
  return c;
}

export async function analisar(p: Pagina): Promise<Quad | null> {
  const bmp = await bitmapDe(p.original);
  const f = 320 / Math.max(bmp.width, bmp.height);
  const pequena = pixels(bmp, Math.max(1, Math.round(bmp.width * f)), Math.max(1, Math.round(bmp.height * f)));
  const q = detectarCantos(pequena);
  const r = q ? escalarQuad(q, 1 / f) : null; // cantos em pixels da imagem original
  bmp.close();
  return r;
}

/** Aplica recorte, correção de perspectiva, contraste e giro. Devolve a imagem pronta (canvas). */
export async function processar(p: Pagina): Promise<HTMLCanvasElement> {
  const bmp = await bitmapDe(p.original);
  const k = Math.min(1, MAX_LADO / Math.max(bmp.width, bmp.height));
  const w = Math.round(bmp.width * k), h = Math.round(bmp.height * k);
  let img = pixels(bmp, w, h);
  bmp.close();
  if (p.recorte && p.quad) img = corrigirPerspectiva(img, escalarQuad(p.quad, k));
  img = melhorar(img, p.modo);
  img = rotacionar(img, p.giro);
  return paraCanvas(img);
}

const paraJpeg = (c: HTMLCanvasElement, q = 0.85) => new Promise<Blob>((ok, falha) => c.toBlob((b) => (b ? ok(b) : falha(new Error("Falha ao gerar a imagem."))), "image/jpeg", q));

export async function gerarPdf(paginas: Pagina[]): Promise<File> {
  const itens = [];
  for (const p of paginas) {
    const c = await processar(p);
    itens.push({ jpeg: new Uint8Array(await (await paraJpeg(c)).arrayBuffer()), largura: c.width, altura: c.height });
  }
  const d = new Date(), z = (n: number) => String(n).padStart(2, "0");
  const nome = `Documento_${d.getFullYear()}-${z(d.getMonth() + 1)}-${z(d.getDate())}_${z(d.getHours())}${z(d.getMinutes())}${z(d.getSeconds())}.pdf`;
  return new File([montarPdf(itens) as BlobPart], nome, { type: "application/pdf" });
}

export async function miniatura(p: Pagina): Promise<string> {
  const c = await processar(p);
  const f = 900 / Math.max(c.width, c.height), s = document.createElement("canvas");
  s.width = Math.round(c.width * Math.min(1, f)); s.height = Math.round(c.height * Math.min(1, f));
  s.getContext("2d")!.drawImage(c, 0, 0, s.width, s.height);
  return s.toDataURL("image/jpeg", 0.8);
}
