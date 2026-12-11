import test from "node:test";
import assert from "node:assert/strict";
import { detectarTipo, nomeSeguro, validar } from "./arquivos.js";

const pdf = Buffer.from("%PDF-1.4\nconteudo\n%%EOF\n");
test("detecta pdf, jpg, png, webp", () => {
  assert.equal(detectarTipo(pdf)?.ext, "pdf");
  assert.equal(detectarTipo(Buffer.from([0xff, 0xd8, 0xff, 0xe0]))?.ext, "jpg");
  assert.equal(detectarTipo(Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]))?.ext, "png");
  assert.equal(detectarTipo(Buffer.from("RIFF\0\0\0\0WEBPVP8 "))?.ext, "webp");
});
test("recusa executável disfarçado, vazio e pdf truncado", () => {
  assert.equal(validar(Buffer.from("MZ\x90\x00")).ok, false);
  assert.equal(validar(Buffer.alloc(0)).ok, false);
  assert.equal(validar(Buffer.from("%PDF-1.4\ncortado")).ok, false);
  assert.equal(validar(pdf).ok, true);
});
test("nome seguro", () => assert.equal(nomeSeguro("a/b:c*.exe", "pdf"), "a b c.pdf"));
