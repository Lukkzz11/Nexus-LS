import test from "node:test";
import assert from "node:assert/strict";
import { precisaAtualizar } from "../../web/src/lib/versao.js";

const ok = { versionCode: 3, versionName: "1.2", apk: "https://x.app/app/a.apk", sha256: "a".repeat(64) };
test("atualiza só quando a versão publicada é maior e o manifesto é válido", () => {
  assert.equal(precisaAtualizar(2, ok), true);
  assert.equal(precisaAtualizar(3, ok), false);
  assert.equal(precisaAtualizar(4, ok), false);
});
test("recusa manifesto malformado ou inseguro", () => {
  assert.equal(precisaAtualizar(1, null), false);
  assert.equal(precisaAtualizar(1, { ...ok, apk: "http://x.app/a.apk" }), false); // sem https
  assert.equal(precisaAtualizar(1, { ...ok, sha256: "zz" }), false);
  assert.equal(precisaAtualizar(1, { ...ok, versionCode: "9" }), false);
  assert.equal(precisaAtualizar(1, { ...ok, apk: undefined }), false);
});
