import { test, before, after, beforeEach } from 'node:test';
import { assertFails, assertSucceeds } from '@firebase/rules-unit-testing';
import { doc, getDoc, setDoc, deleteDoc } from 'firebase/firestore';
import { ambiente, regras, com, DONO, OUTRO } from './ajuda.mjs';

let env;
const venda = id => ({ origem: 'nexus-ls', guid: id, totalCentavos: 1000 });

before(async () => {
  env = await ambiente('demo-operacional', {
    firestore: regras('firestore.operacional.rules', {
      'TROQUE-PELO-EMAIL-DO-USUARIO-1@exemplo.com': DONO,
      'TROQUE-PELO-EMAIL-DO-USUARIO-2@exemplo.com': 'segundo@loja.com',
    }),
  });
});
after(() => env.cleanup());
beforeEach(() => env.clearFirestore());

test('sem login nao le nem grava', async () => {
  const db = env.unauthenticatedContext().firestore();
  await assertFails(getDoc(doc(db, 'lojas/l1/vendas/a')));
  await assertFails(setDoc(doc(db, 'lojas/l1/vendas/a'), venda('a')));
});

test('usuario listado grava e le', async () => {
  const db = com(env, DONO).firestore();
  await assertSucceeds(setDoc(doc(db, 'lojas/l1/vendas/a'), venda('a')));
  await assertSucceeds(getDoc(doc(db, 'lojas/l1/vendas/a')));
});

test('usuario nao listado nao le nem grava', async () => {
  await env.withSecurityRulesDisabled(c => setDoc(doc(c.firestore(), 'lojas/l1/vendas/a'), venda('a')));
  const db = com(env, OUTRO).firestore();
  await assertFails(getDoc(doc(db, 'lojas/l1/vendas/a')));
  await assertFails(setDoc(doc(db, 'lojas/l1/vendas/b'), venda('b')));
});

test('documento precisa de origem e de guid igual ao id', async () => {
  const db = com(env, DONO).firestore();
  await assertFails(setDoc(doc(db, 'lojas/l1/vendas/a'), { ...venda('a'), origem: 'x' }));
  await assertFails(setDoc(doc(db, 'lojas/l1/vendas/a'), venda('outro')));
  await assertFails(setDoc(doc(db, 'lojas/l1/vendas/a'), { origem: 'nexus-ls', totalCentavos: 1 }));
});

test('ninguem apaga e o documento da loja nao e gravado', async () => {
  await env.withSecurityRulesDisabled(c => setDoc(doc(c.firestore(), 'lojas/l1/vendas/a'), venda('a')));
  const db = com(env, DONO).firestore();
  await assertFails(deleteDoc(doc(db, 'lojas/l1/vendas/a')));
  await assertFails(setDoc(doc(db, 'lojas/l1'), { nome: 'x' }));
});

test('fora de lojas fica fechado', async () => {
  const db = com(env, DONO).firestore();
  await assertFails(getDoc(doc(db, 'outra/x')));
});
