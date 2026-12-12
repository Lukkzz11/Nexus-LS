// Gera os ícones PWA (PNG) sem dependências: fundo verde com uma folha branca de canto dobrado.
import { deflateSync } from "node:zlib";
import fs from "node:fs";
const crcT = Array.from({ length: 256 }, (_, n) => { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; return c >>> 0; });
const crc = (b) => { let c = 0xffffffff; for (const x of b) c = crcT[(c ^ x) & 255] ^ (c >>> 8); return (c ^ 0xffffffff) >>> 0; };
const chunk = (t, d) => { const l = Buffer.alloc(4); l.writeUInt32BE(d.length); const td = Buffer.concat([Buffer.from(t), d]); const c = Buffer.alloc(4); c.writeUInt32BE(crc(td)); return Buffer.concat([l, td, c]); };
function png(n, margem) {
  const raw = Buffer.alloc(n * (n * 3 + 1));
  const x0 = n * margem, x1 = n * (1 - margem), y0 = n * (margem * 0.8), y1 = n * (1 - margem * 0.8), dobra = (x1 - x0) * 0.28;
  for (let y = 0; y < n; y++) {
    raw[y * (n * 3 + 1)] = 0;
    for (let x = 0; x < n; x++) {
      let [r, g, b] = [0x1f, 0x6b, 0x56];
      const dentro = x >= x0 && x <= x1 && y >= y0 && y <= y1 && !(x > x1 - dobra && y < y0 + dobra && x - (x1 - dobra) > y - y0 === false ? false : x > x1 - dobra && y < y0 + dobra && (x - (x1 - dobra)) > (y - y0));
      if (dentro) [r, g, b] = [0xfd, 0xfb, 0xf5];
      const linha = dentro && x > x0 + (x1 - x0) * 0.2 && x < x1 - (x1 - x0) * 0.2 && [0.5, 0.62, 0.74].some((f) => Math.abs(y - (y0 + (y1 - y0) * f)) < n * 0.012);
      if (linha) [r, g, b] = [0x1f, 0x6b, 0x56];
      const o = y * (n * 3 + 1) + 1 + x * 3; raw[o] = r; raw[o + 1] = g; raw[o + 2] = b;
    }
  }
  const h = Buffer.alloc(13); h.writeUInt32BE(n, 0); h.writeUInt32BE(n, 4); h[8] = 8; h[9] = 2;
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk("IHDR", h), chunk("IDAT", deflateSync(raw)), chunk("IEND", Buffer.alloc(0))]);
}
fs.writeFileSync("public/icone-192.png", png(192, 0.26));
fs.writeFileSync("public/icone-512.png", png(512, 0.26));
fs.writeFileSync("public/icone-maskable-512.png", png(512, 0.34)); // folha menor: cabe na zona segura do ícone mascarado
