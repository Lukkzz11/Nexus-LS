import test from "node:test";
import assert from "node:assert/strict";
import { sugerirPasta } from "./sugestao.js";
import { nomePastaValido } from "./pastas.js";

const pastas = [
  { id: "raiz0000000", nome: "Documentos", caminho: "Documentos" },
  { id: "fin00000000", nome: "Financeiro", caminho: "Documentos / Financeiro" },
  { id: "nf000000000", nome: "Notas Fiscais", caminho: "Documentos / Financeiro / Notas Fiscais" },
  { id: "bol0000000", nome: "Boletos", caminho: "Documentos / Financeiro / Boletos" },
  { id: "contr000000", nome: "Contratos", caminho: "Documentos / Contratos" },
];
test("usa pasta existente pelo nome e devolve o ID real", () => {
  assert.equal(sugerirPasta("nota_fiscal", pastas, {}, "raiz0000000")?.id, "nf000000000");
  assert.equal(sugerirPasta("boleto", pastas, {}, "raiz0000000")?.id, "bol0000000");
  assert.equal(sugerirPasta("contrato", pastas, {}, "raiz0000000")?.id, "contr000000");
});
test("regra do usuário vence a sugestão por nome", () => {
  const s = sugerirPasta("nota_fiscal", pastas, { nota_fiscal: "fin00000000" }, "raiz0000000");
  assert.deepEqual([s?.id, s?.motivo], ["fin00000000", "regra"]);
});
test("regra apontando para pasta que não existe mais é ignorada", () => {
  assert.equal(sugerirPasta("nota_fiscal", pastas, { nota_fiscal: "sumiu0000000" }, "raiz0000000")?.id, "nf000000000");
});
test("sem pasta compatível cai na principal (e não inventa pasta)", () => {
  const s = sugerirPasta("orcamento", pastas, {}, "raiz0000000");
  assert.deepEqual([s?.id, s?.motivo], ["raiz0000000", "principal"]);
  assert.equal(sugerirPasta("orcamento", [], {}, null), null);
});
test("acentos e plural não atrapalham", () => {
  const p = [{ id: "orc00000000", nome: "Orçamentos 2026", caminho: "Orçamentos 2026" }];
  assert.equal(sugerirPasta("orcamento", p, {}, null)?.id, "orc00000000");
});
test("nome de pasta: recusa caracteres proibidos e vazio", () => {
  assert.ok(nomePastaValido("Notas Fiscais")); assert.ok(!nomePastaValido("a/b")); assert.ok(!nomePastaValido("  ")); assert.ok(!nomePastaValido("x".repeat(101)));
});
