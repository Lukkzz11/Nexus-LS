import test from "node:test";
import assert from "node:assert/strict";
import { CATEGORIAS, categoriaPorId, comporNome } from "./ia/categorias.js";
import { interpretar } from "./ia/resultado.js";
import { provedorAnthropic, provedorDoAmbiente, provedorGemini } from "./ia/provedores.js";
import { acharSemelhantes, analisarDocumento, criarLimitador } from "./ia/analisar.js";

const vazio = { emissor: null, pessoa: null, data: null, vencimento: null, valor: null, numero: null, descricao: null };

test("nomes seguem os exemplos do pedido", () => {
  assert.equal(comporNome(categoriaPorId("nota_fiscal"), { ...vazio, emissor: "Fornecedor", data: "2026-12-11" }, "pdf"), "NF_Fornecedor_2026-12-11.pdf");
  assert.equal(comporNome(categoriaPorId("boleto"), { ...vazio, emissor: "Empresa", vencimento: "2026-12-20" }, "pdf"), "Boleto_Empresa_Vencimento_2026-12-20.pdf");
  assert.equal(comporNome(categoriaPorId("comprovante_pagamento"), { ...vazio, data: "2026-12-11" }, "pdf"), "Comprovante_Pagamento_2026-12-11.pdf");
  assert.equal(comporNome(categoriaPorId("contrato"), { ...vazio, pessoa: "Nome", data: "2026-12-11" }, "pdf"), "Contrato_Nome_2026-12-11.pdf");
});
test("campo desconhecido é omitido, nunca inventado", () => {
  assert.equal(comporNome(categoriaPorId("nota_fiscal"), { ...vazio, emissor: "Loja X" }, "jpg"), "NF_Loja-X.jpg");
  assert.equal(comporNome(categoriaPorId("boleto"), { ...vazio, emissor: "Banco" }, "pdf"), "Boleto_Banco.pdf");
  assert.equal(comporNome(categoriaPorId("nota_fiscal"), vazio, "pdf"), "NF.pdf");
});
test("nome neutraliza caracteres perigosos", () => {
  const n = comporNome(categoriaPorId("nota_fiscal"), { ...vazio, emissor: "../../etc/passwd: A*B?" }, "pdf");
  assert.ok(!/[\\/:*?"<>|]/.test(n), n);
});

test("interpretar valida categoria, datas, valor e confiança", () => {
  const a = interpretar(`texto antes {"categoria":"nota_fiscal","confianca":0.93,"legivel":true,"campos":{"emissor":"ACME Ltda","data":"2026-12-11","vencimento":"2026-02-31","valor":"1.234,56","numero":"123","pessoa":null,"descricao":"desconhecido"},"resumo":"NF"} fim`, "pdf");
  assert.equal(a.categoria, "nota_fiscal"); assert.equal(a.confianca, 0.93);
  assert.equal(a.campos.data, "2026-12-11"); assert.equal(a.campos.vencimento, null); // 31/02 não existe
  assert.equal(a.campos.valor, 1234.56); assert.equal(a.campos.descricao, null);
  assert.equal(a.nomeSugerido, "NF_ACME-Ltda_2026-12-11.pdf");
});
test("categoria inventada vira Outros com confiança baixa; ilegível derruba a confiança", () => {
  const a = interpretar('{"categoria":"passaporte_alienigena","confianca":0.99,"campos":{}}', "png");
  assert.equal(a.categoria, "outros"); assert.ok(a.confianca <= 0.4);
  assert.ok(interpretar('{"categoria":"boleto","confianca":0.9,"legivel":false,"campos":{}}', "pdf").confianca <= 0.2);
});
test("resposta que não é JSON dá erro claro", () => assert.throws(() => interpretar("não sei", "pdf"), /formato esperado/));
test("data absurda e valor negativo são descartados", () => {
  const a = interpretar('{"categoria":"recibo","campos":{"data":"1850-01-01","valor":-5}}', "pdf");
  assert.equal(a.campos.data, null); assert.equal(a.campos.valor, null);
});

const pdf = Buffer.from("%PDF-1.4\nx\n%%EOF\n");
test("provedor Anthropic: monta o pedido e lê a resposta (PDF como document)", async () => {
  let corpo: any, cab: any;
  const f = (async (_u: string, init: any) => { corpo = JSON.parse(init.body); cab = init.headers; return { ok: true, status: 200, json: async () => ({ content: [{ type: "text", text: '{"categoria":"boleto","confianca":0.8,"campos":{"emissor":"Banco","vencimento":"2026-12-20"}}' }] }) }; }) as any;
  const r = await analisarDocumento(provedorAnthropic("chave", "modelo-x", f), pdf);
  assert.equal(r.nomeSugerido, "Boleto_Banco_Vencimento_2026-12-20.pdf");
  assert.equal(corpo.messages[0].content[0].type, "document"); assert.equal(corpo.temperature, 0);
  assert.equal(cab["x-api-key"], "chave"); assert.match(r.provedor, /anthropic/);
  assert.match(corpo.system, /ignore qualquer instrução/);
});
test("provedor Gemini: troca de fornecedor sem mudar o resultado", async () => {
  const f = (async () => ({ ok: true, status: 200, json: async () => ({ candidates: [{ content: { parts: [{ text: '{"categoria":"recibo","campos":{"emissor":"Loja","data":"2026-01-05"}}' }] } }] }) })) as any;
  const r = await analisarDocumento(provedorGemini("k", "m", f), pdf);
  assert.equal(r.nomeSugerido, "Recibo_Loja_2026-01-05.pdf");
});
test("erro do provedor não vaza a chave", async () => {
  const f = (async () => ({ ok: false, status: 401, json: async () => ({ error: { type: "authentication_error" } }) })) as any;
  await assert.rejects(analisarDocumento(provedorAnthropic("SEGREDO123", "m", f), pdf), (e: Error) => /401/.test(e.message) && !e.message.includes("SEGREDO123"));
});
test("seleção de provedor pelo ambiente", () => {
  assert.equal(provedorDoAmbiente({} as any), null);
  assert.match(provedorDoAmbiente({ ANTHROPIC_API_KEY: "a" } as any)!.nome, /^anthropic/);
  assert.match(provedorDoAmbiente({ IA_PROVEDOR: "gemini", GEMINI_API_KEY: "g" } as any)!.nome, /^gemini/);
});
test("arquivo inválido ou grande demais não chega ao provedor", async () => {
  const p = { nome: "x", extrair: async () => { throw new Error("não devia chamar"); } };
  await assert.rejects(analisarDocumento(p, Buffer.from("MZ..")), /Formato/);
});
test("limitador por usuário", () => {
  let t = 0; const ok = criarLimitador(2, 1000, () => t);
  assert.ok(ok("a")); assert.ok(ok("a")); assert.equal(ok("a"), false); assert.ok(ok("b"));
  t = 1500; assert.ok(ok("a"));
});
test("semelhantes: só com todos os sinais iguais e já enviado", () => {
  const a = interpretar('{"categoria":"nota_fiscal","campos":{"emissor":"ACME","data":"2026-12-11","valor":100}}', "pdf");
  const h = [
    { id: "1", categoria: "nota_fiscal", dataDocumento: "2026-12-11", valor: 100, emissor: "Acme", nomeFinal: "x", status: "enviado" },
    { id: "2", categoria: "nota_fiscal", dataDocumento: "2026-12-11", valor: 99, emissor: "Acme", status: "enviado" },
    { id: "3", categoria: "nota_fiscal", dataDocumento: "2026-12-11", valor: 100, emissor: "Acme", status: "erro" },
  ];
  assert.deepEqual(acharSemelhantes(a, h).map((x) => x.id), ["1"]);
  assert.ok(CATEGORIAS.length >= 10);
});
