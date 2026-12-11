import test from "node:test";
import assert from "node:assert/strict";
import { corrigirPerspectiva, detectarCantos, melhorar, rotacionar, type Imagem, type Pt } from "../../web/src/lib/scanner.js";
import { montarPdf } from "../../web/src/lib/pdf.js";

function dentro(p: Pt, q: Pt[]) {
  let s = 0;
  for (let i = 0; i < 4; i++) { const a = q[i], b = q[(i + 1) % 4]; s += Math.sign((b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x)); }
  return Math.abs(s) === 4;
}
function cena(q: Pt[], w = 320, h = 240): Imagem {
  const data = new Uint8ClampedArray(w * h * 4);
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
    const v = dentro({ x, y }, q) ? 235 : 45, i = (y * w + x) * 4;
    data[i] = data[i + 1] = data[i + 2] = v; data[i + 3] = 255;
  }
  return { data, width: w, height: h };
}
const perto = (a: Pt, b: Pt, tol = 6) => Math.hypot(a.x - b.x, a.y - b.y) <= tol;

test("acha os 4 cantos de uma folha girada e em perspectiva", () => {
  const folha = [{ x: 60, y: 30 }, { x: 270, y: 50 }, { x: 255, y: 215 }, { x: 45, y: 190 }];
  const q = detectarCantos(cena(folha));
  assert.ok(q);
  folha.forEach((p, i) => assert.ok(perto(q![i], p), `canto ${i}: ${JSON.stringify(q![i])}`));
});

test("folha ocupando o quadro todo não é recortada", () => {
  assert.equal(detectarCantos(cena([{ x: 0, y: 0 }, { x: 319, y: 0 }, { x: 319, y: 239 }, { x: 0, y: 239 }])), null);
});

test("correção de perspectiva devolve folha reta, clara e com proporção certa", () => {
  const folha = [{ x: 60, y: 30 }, { x: 270, y: 50 }, { x: 255, y: 215 }, { x: 45, y: 190 }];
  const img = cena(folha);
  const r = corrigirPerspectiva(img, detectarCantos(img)!);
  assert.ok(r.width > 180 && r.width < 230 && r.height > 150 && r.height < 190, `${r.width}x${r.height}`);
  const claro = (x: number, y: number) => r.data[(y * r.width + x) * 4];
  assert.ok(claro(5, 5) > 200 && claro(r.width - 6, r.height - 6) > 200 && claro(r.width >> 1, r.height >> 1) > 200);
});

test("rotação de 90° troca largura e altura e leva o pixel certo", () => {
  const d = new Uint8ClampedArray(2 * 3 * 4); d[0] = 200; // pixel (0,0) da imagem 2x3
  const r = rotacionar({ data: d, width: 2, height: 3 }, 1);
  assert.equal(r.width, 3); assert.equal(r.height, 2);
  assert.equal(r.data[(0 * 3 + 2) * 4], 200); // vai para o canto superior direito
  assert.equal(rotacionar({ data: d, width: 2, height: 3 }, 4).width, 2);
});

test("modo documento clareia papel acinzentado e mantém o texto escuro", () => {
  const w = 64, h = 64, data = new Uint8ClampedArray(w * h * 4);
  for (let i = 0; i < w * h; i++) { data[i * 4] = data[i * 4 + 1] = data[i * 4 + 2] = 150; data[i * 4 + 3] = 255; }
  for (let x = 10; x < 50; x++) { const i = (30 * w + x) * 4; data[i] = data[i + 1] = data[i + 2] = 30; }
  const r = melhorar({ data, width: w, height: h }, "documento");
  assert.ok(r.data[(5 * w + 5) * 4] > 220, "papel deveria ficar branco");
  assert.ok(r.data[(30 * w + 30) * 4] < 80, "texto deveria continuar escuro");
});

test("PDF multipágina tem estrutura e offsets válidos", () => {
  const jpeg = Uint8Array.from([0xff, 0xd8, 0xff, 0xe0, 1, 2, 3, 0xff, 0xd9]);
  const pdf = montarPdf([{ jpeg, largura: 300, altura: 400 }, { jpeg, largura: 400, altura: 300 }]);
  const txt = Buffer.from(pdf).toString("latin1");
  assert.ok(txt.startsWith("%PDF-1.4") && txt.trimEnd().endsWith("%%EOF"));
  assert.match(txt, /\/Count 2/);
  const xrefPos = Number(/startxref\n(\d+)/.exec(txt)![1]);
  assert.ok(txt.slice(xrefPos).startsWith("xref"));
  const linhas = txt.slice(xrefPos).split("\n").slice(3).filter((l) => /^\d{10} 00000 n/.test(l));
  assert.equal(linhas.length, 8);
  linhas.forEach((l, i) => assert.ok(txt.slice(Number(l.slice(0, 10))).startsWith(`${i + 1} 0 obj`), `objeto ${i + 1}`));
});
