import { test, before, after, beforeEach } from 'node:test';
import { assertFails, assertSucceeds } from '@firebase/rules-unit-testing';
import { doc, getDoc, setDoc, deleteDoc } from 'firebase/firestore';
import { ambiente, regras, com, DONO, OUTRO } from './ajuda.mjs';

const ADMIN = 'admin@loja.com';
const LOJA2 = 'loja2@loja.com';
let env;
const dia = { origem: 'nexus-ls', total: 100 };

before(async () => {
  env = await ambiente('demo-lojas', {
    firestore: regras('firestore.lojas.rules', {
      'TROQUE-PELO-EMAIL-DA-LICENCA@exemplo.com': DONO,
      'admin@exemplo.com': ADMIN,
      'loja2@exemplo.com': LOJA2,
      'TROQUE-EMPRESA': 'acme',
      'TROQUE-CODIGO-DA-LOJA-2': 'l2',
    }),
  });
});
after(() => env.cleanup());
beforeEach(() => env.clearFirestore());

const semRegras = (caminho, dados) => env.withSecurityRulesDisabled(c => setDoc(doc(c.firestore(), caminho), dados));

test('catalogo continua publico e so o dono grava', async () => {
  await semRegras('produtos/p1', { origem: 'nexus-ls', nome: 'A', precoVendaCentavos: 1 });
  await assertSucceeds(getDoc(doc(env.unauthenticatedContext().firestore(), 'produtos/p1')));
  await assertSucceeds(setDoc(doc(com(env, DONO).firestore(), 'produtos/p2'), { origem: 'nexus-ls', nome: 'B', precoVendaCentavos: 2 }));
  await assertFails(setDoc(doc(com(env, LOJA2).firestore(), 'produtos/p3'), { origem: 'nexus-ls', nome: 'C', precoVendaCentavos: 3 }));
});

test('administrador le e grava em qualquer loja da empresa', async () => {
  const db = com(env, ADMIN).firestore();
  await assertSucceeds(setDoc(doc(db, 'empresas/acme/lojas/l1/dias/d1'), dia));
  await assertSucceeds(setDoc(doc(db, 'empresas/acme/lojas/l2/dias/d1'), dia));
  await assertSucceeds(getDoc(doc(db, 'empresas/acme/lojas/l1/dias/d1')));
});

test('a loja so enxerga e grava a propria', async () => {
  await semRegras('empresas/acme/lojas/l1/dias/d1', dia);
  const db = com(env, LOJA2).firestore();
  await assertSucceeds(setDoc(doc(db, 'empresas/acme/lojas/l2/dias/d1'), dia));
  await assertSucceeds(getDoc(doc(db, 'empresas/acme/lojas/l2/dias/d1')));
  await assertFails(getDoc(doc(db, 'empresas/acme/lojas/l1/dias/d1')));
  await assertFails(setDoc(doc(db, 'empresas/acme/lojas/l1/dias/d2'), dia));
});

test('so as colecoes dias, estoque e lancamentos aceitam gravacao', async () => {
  const db = com(env, ADMIN).firestore();
  for (const c of ['dias', 'estoque', 'lancamentos'])
    await assertSucceeds(setDoc(doc(db, `empresas/acme/lojas/l1/${c}/x`), dia));
  await assertFails(setDoc(doc(db, 'empresas/acme/lojas/l1/vendas/x'), dia));
});

test('outra empresa e quem nao esta na lista ficam de fora', async () => {
  await semRegras('empresas/acme/lojas/l1/dias/d1', dia);
  await assertFails(getDoc(doc(com(env, OUTRO).firestore(), 'empresas/acme/lojas/l1/dias/d1')));
  await assertFails(getDoc(doc(env.unauthenticatedContext().firestore(), 'empresas/acme/lojas/l1/dias/d1')));
  await assertFails(getDoc(doc(com(env, ADMIN).firestore(), 'empresas/outra/lojas/l1/dias/d1')));
});

test('ninguem apaga', async () => {
  await semRegras('empresas/acme/lojas/l1/dias/d1', dia);
  await assertFails(deleteDoc(doc(com(env, ADMIN).firestore(), 'empresas/acme/lojas/l1/dias/d1')));
});

test('preco por loja: so o administrador define, a loja le o dela', async () => {
  await semRegras('empresas/acme/precos/p1/lojas/l2', { v: 1 });
  await assertSucceeds(getDoc(doc(com(env, LOJA2).firestore(), 'empresas/acme/precos/p1/lojas/l2')));
  await assertFails(setDoc(doc(com(env, LOJA2).firestore(), 'empresas/acme/precos/p1/lojas/l2'), { v: 2 }));
  await assertSucceeds(setDoc(doc(com(env, ADMIN).firestore(), 'empresas/acme/precos/p1/lojas/l2'), { v: 3 }));
});
