import { test, before, after } from 'node:test';
import { assertFails, assertSucceeds } from '@firebase/rules-unit-testing';
import { ref, uploadBytes, getBytes, deleteObject } from 'firebase/storage';
import { ambiente, regras, com, DONO, OUTRO } from './ajuda.mjs';

let env;
const jpeg = { contentType: 'image/jpeg' };
const bytes = n => new Uint8Array(n);

before(async () => {
  env = await ambiente('demo-storage', {
    storage: regras('storage.rules', { 'TROQUE-PELO-EMAIL-DA-LICENCA@exemplo.com': DONO }),
  });
});
after(() => env.cleanup());

test('dono envia JPEG pequeno em produtos/', async () => {
  await assertSucceeds(uploadBytes(ref(com(env, DONO).storage(), 'produtos/a.jpg'), bytes(1000), jpeg));
});

test('dono nao envia outro tipo, arquivo grande ou fora de produtos/', async () => {
  const s = com(env, DONO).storage();
  await assertFails(uploadBytes(ref(s, 'produtos/a.png'), bytes(10), { contentType: 'image/png' }));
  await assertFails(uploadBytes(ref(s, 'produtos/grande.jpg'), bytes(2 * 1024 * 1024 + 1), jpeg));
  await assertFails(uploadBytes(ref(s, 'outros/a.jpg'), bytes(10), jpeg));
});

test('outro usuario e visitante nao enviam', async () => {
  await assertFails(uploadBytes(ref(com(env, OUTRO).storage(), 'produtos/b.jpg'), bytes(10), jpeg));
  await assertFails(uploadBytes(ref(env.unauthenticatedContext().storage(), 'produtos/b.jpg'), bytes(10), jpeg));
});

test('qualquer um le as fotos de produtos/, mas nao o resto', async () => {
  await env.withSecurityRulesDisabled(async c => {
    await uploadBytes(ref(c.storage(), 'produtos/c.jpg'), bytes(10), jpeg);
    await uploadBytes(ref(c.storage(), 'privado/c.jpg'), bytes(10), jpeg);
  });
  const visitante = env.unauthenticatedContext().storage();
  await assertSucceeds(getBytes(ref(visitante, 'produtos/c.jpg')));
  await assertFails(getBytes(ref(visitante, 'privado/c.jpg')));
});

test('ninguem apaga', async () => {
  await env.withSecurityRulesDisabled(c => uploadBytes(ref(c.storage(), 'produtos/d.jpg'), bytes(10), jpeg));
  await assertFails(deleteObject(ref(com(env, DONO).storage(), 'produtos/d.jpg')));
});
