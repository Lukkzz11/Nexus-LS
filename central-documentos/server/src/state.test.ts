import test from "node:test";
import assert from "node:assert/strict";
import { randomBytes } from "node:crypto";
process.env.TOKEN_ENC_KEY = randomBytes(32).toString("base64");
const { criarState, lerState } = await import("./drive.js");

test("state válido devolve o uid", () => assert.equal(lerState(criarState("u1")), "u1"));
test("state adulterado é recusado", () => {
  const [p, s] = criarState("u1").split(".");
  const falso = Buffer.from(JSON.stringify({ uid: "outro", exp: Date.now() + 1e6 })).toString("base64url");
  assert.equal(lerState(`${falso}.${s}`), null);
  assert.equal(lerState(`${p}.x`), null);
});
