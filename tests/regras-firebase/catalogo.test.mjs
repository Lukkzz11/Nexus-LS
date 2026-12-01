import { test, before, after, beforeEach } from 'node:test';
import { assertFails, assertSucceeds } from '@firebase/rules-unit-testing';
import { doc, getDoc, setDoc, deleteDoc } from 'firebase/firestore';
import { ambiente, regras, com, DONO, OUTRO } from './ajuda.mjs';

let env;
const produto = { origem: 'nexus-ls', nome: 'Camiseta', precoVendaCentavos: 5990 };

before(async () => {
  env = await ambiente('demo-catalogo', {
    firestore: regras('firestore.rules', {
      'TROQUE-PELO-EMAIL-DA-LICENCA@exemplo.com': DONO,
      'TROQUE-PELO-EMAIL-DO-USUARIO@exemplo.com': 'outro-usuario@loja.com',
    }),
  });
});
after(() => env.cleanup());
beforeEach(() => env.clearFirestore());

test('visitante sem login le o catalogo', async () => {
  await env.withSecurityRulesDisabled(c => setDoc(doc(c.firestore(), 'produtos/p1'), produto));
  await assertSucceeds(getDoc(doc(env.unauthenticatedContext().firestore(), 'produtos/p1')));
  await assertSucceeds(getDoc(doc(env.unauthenticatedContext().firestore(), 'meta/x')));
});

test('visitante nao grava', async () => {
  await assertFails(setDoc(doc(env.unauthenticatedContext().firestore(), 'produtos/p1'), produto));
});

test('dono grava produto valido', async () => {
  await assertSucceeds(setDoc(doc(com(env, DONO).firestore(), 'produtos/p1'), produto));
});

test('dono nao grava produto sem origem, sem nome ou com preco invalido', async () => {
  const db = com(env, DONO).firestore();
  await assertFails(setDoc(doc(db, 'produtos/p1'), { ...produto, origem: 'outro' }));
  await assertFails(setDoc(doc(db, 'produtos/p2'), { origem: 'nexus-ls', precoVendaCentavos: 100 }));
  await assertFails(setDoc(doc(db, 'produtos/p3'), { ...produto, precoVendaCentavos: -1 }));
  await assertFails(setDoc(doc(db, 'produtos/p4'), { ...produto, precoVendaCentavos: 59.9 }));
});

test('outro usuario logado nao grava', async () => {
  await assertFails(setDoc(doc(com(env, OUTRO).firestore(), 'produtos/p1'), produto));
});

test('ninguem apaga, nem o dono', async () => {
  await env.withSecurityRulesDisabled(c => setDoc(doc(c.firestore(), 'produtos/p1'), produto));
  await assertFails(deleteDoc(doc(com(env, DONO).firestore(), 'produtos/p1')));
});

test('o resto fica fechado', async () => {
  const db = com(env, DONO).firestore();
  await assertFails(getDoc(doc(db, 'vendas/v1')));
  await assertFails(setDoc(doc(db, 'vendas/v1'), { a: 1 }));
});
