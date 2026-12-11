import test from "node:test";
import assert from "node:assert/strict";
import { filtrar, ordenar, resumir, statusEfetivo, type Registro } from "./historico.js";

const agora = Date.parse("2026-12-11T20:00:00Z");
const base: Registro[] = [
  { id: "1", nomeFinal: "NF_ACME_2026-12-01.pdf", categoria: "nota_fiscal", emissor: "ACME", status: "enviado", enviadoEm: "2026-12-01T10:00:00Z", criadoEm: "2026-12-01T09:59:00Z", atualizadoEm: "2026-12-01T10:00:00Z", pastaCaminho: "Docs / NF", usuarioEmail: "a@x.com" },
  { id: "2", nomeFinal: "Boleto_Água_2026-12-10.pdf", categoria: "boleto", emissor: "Águas do Sul", status: "erro", criadoEm: "2026-12-10T08:00:00Z", atualizadoEm: "2026-12-10T08:01:00Z" },
  { id: "3", nomeFinal: "Recibo_X.pdf", categoria: "recibo", status: "enviando", criadoEm: "2026-12-11T19:50:00Z", atualizadoEm: "2026-12-11T19:50:00Z" },
  { id: "4", nomeFinal: "Recibo_Y.pdf", categoria: "recibo", status: "enviando", criadoEm: "2026-12-11T19:59:30Z", atualizadoEm: "2026-12-11T19:59:30Z" },
];
test("enviando parado vira interrompido; recente continua enviando", () => {
  assert.equal(statusEfetivo(base[2], agora), "interrompido");
  assert.equal(statusEfetivo(base[3], agora), "enviando");
});
test("filtra por categoria, status, data e nome (sem acento/caixa)", () => {
  assert.deepEqual(filtrar(base, { categoria: "boleto" }, agora).map((r) => r.id), ["2"]);
  assert.deepEqual(filtrar(base, { status: "interrompido" }, agora).map((r) => r.id), ["3"]);
  assert.deepEqual(filtrar(base, { de: "2026-12-05", ate: "2026-12-10" }, agora).map((r) => r.id), ["2"]);
  assert.deepEqual(filtrar(base, { q: "agua" }, agora).map((r) => r.id), ["2"]);
  assert.deepEqual(filtrar(base, { q: "docs / nf" }, agora).map((r) => r.id), ["1"]);
  assert.deepEqual(filtrar(base, { q: "ACME", categoria: "nota_fiscal", status: "enviado" }, agora).map((r) => r.id), ["1"]);
});
test("resumo conta enviados e erros (interrompido conta como erro)", () => {
  assert.deepEqual(resumir(base, agora), { enviados: 1, erros: 2, total: 4 });
});
test("ordena do mais recente para o mais antigo", () => assert.deepEqual(ordenar(base).map((r) => r.id), ["4", "3", "2", "1"]));
