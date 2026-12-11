import test from "node:test";
import assert from "node:assert/strict";
import { randomBytes } from "node:crypto";
process.env.TOKEN_ENC_KEY = randomBytes(32).toString("base64");
const { cifrar, decifrar } = await import("./crypto.js");

test("cifra e decifra o refresh token", () => {
  const c = cifrar("1//refresh-token");
  assert.notEqual(c, "1//refresh-token");
  assert.equal(decifrar(c), "1//refresh-token");
});
test("adulteração é detectada", () => {
  const p = cifrar("abc").split(".");
  p[2] = Buffer.from("xxx").toString("base64");
  assert.throws(() => decifrar(p.join(".")));
});
