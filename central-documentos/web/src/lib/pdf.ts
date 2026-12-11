// Gerador mínimo de PDF: uma imagem JPEG por página (sem biblioteca).
export type PaginaPdf = { jpeg: Uint8Array; largura: number; altura: number };

export function montarPdf(paginas: PaginaPdf[], dpi = 150): Uint8Array {
  if (!paginas.length) throw new Error("Nenhuma página para o PDF.");
  const enc = new TextEncoder();
  const partes: Uint8Array[] = [];
  const offsets: number[] = [];
  let pos = 0;
  const add = (b: Uint8Array | string) => { const u = typeof b === "string" ? enc.encode(b) : b; partes.push(u); pos += u.length; };
  const obj = (n: number) => { offsets[n] = pos; };

  add("%PDF-1.4\n%\xE2\xE3\xCF\xD3\n");
  const n = paginas.length;
  // 1 = catálogo, 2 = páginas; página i: 3+3i (página), 4+3i (conteúdo), 5+3i (imagem)
  obj(1); add("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
  obj(2); add(`2 0 obj\n<< /Type /Pages /Count ${n} /Kids [${paginas.map((_, i) => `${3 + 3 * i} 0 R`).join(" ")}] >>\nendobj\n`);
  paginas.forEach((p, i) => {
    const w = +(p.largura * 72 / dpi).toFixed(2), h = +(p.altura * 72 / dpi).toFixed(2);
    const pg = 3 + 3 * i, ct = pg + 1, im = pg + 2;
    obj(pg); add(`${pg} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 ${w} ${h}] /Resources << /XObject << /Im0 ${im} 0 R >> >> /Contents ${ct} 0 R >>\nendobj\n`);
    const conteudo = `q ${w} 0 0 ${h} 0 0 cm /Im0 Do Q`;
    obj(ct); add(`${ct} 0 obj\n<< /Length ${conteudo.length} >>\nstream\n${conteudo}\nendstream\nendobj\n`);
    obj(im); add(`${im} 0 obj\n<< /Type /XObject /Subtype /Image /Width ${p.largura} /Height ${p.altura} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length ${p.jpeg.length} >>\nstream\n`);
    add(p.jpeg); add("\nendstream\nendobj\n");
  });
  const total = 3 + 3 * n;
  const xref = pos;
  add(`xref\n0 ${total}\n0000000000 65535 f \n`);
  for (let i = 1; i < total; i++) add(`${String(offsets[i]).padStart(10, "0")} 00000 n \n`);
  add(`trailer\n<< /Size ${total} /Root 1 0 R >>\nstartxref\n${xref}\n%%EOF\n`);
  const saida = new Uint8Array(pos);
  let o = 0;
  for (const p of partes) { saida.set(p, o); o += p.length; }
  return saida;
}
