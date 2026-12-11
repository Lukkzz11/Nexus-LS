import test from "node:test";
import assert from "node:assert/strict";
import { validarArquivo, hashArquivo } from "../../web/src/lib/arquivos.js";

const F = (c: BlobPart[], n: string) => new File(c, n);
test("web: aceita pdf/jpg/png/webp e recusa o resto", async () => {
  assert.equal((await validarArquivo(F(["%PDF-1.4\nx\n%%EOF"], "a.pdf"))).ok, true);
  assert.equal((await validarArquivo(F([new Uint8Array([0xff, 0xd8, 0xff, 0xe0])], "a.jpg"))).ok, true);
  assert.equal((await validarArquivo(F(["MZ.."], "virus.pdf"))).ok, false);
  assert.equal((await validarArquivo(F([], "v.pdf"))).ok, false);
  assert.equal((await validarArquivo(F(["%PDF-1.4 cortado"], "c.pdf"))).ok, false);
});
test("web: mesmo conteúdo, mesmo hash", async () =>
  assert.equal(await hashArquivo(F(["abc"], "1")), await hashArquivo(F(["abc"], "2"))));
