import { readFileSync } from 'node:fs';
import { initializeTestEnvironment } from '@firebase/rules-unit-testing';

export const DONO = 'dono@loja.com';
export const OUTRO = 'intruso@exemplo.com';

/** Le o arquivo de regras e troca os e-mails de exemplo pelos de teste. */
export function regras(arquivo, trocas) {
  let texto = readFileSync(new URL(`../../firebase/${arquivo}`, import.meta.url), 'utf8');
  for (const [de, para] of Object.entries(trocas)) {
    if (!texto.includes(de)) throw new Error(`"${de}" nao esta em ${arquivo}`);
    texto = texto.replaceAll(de, para);
  }
  return texto;
}

export function ambiente(projeto, config) {
  return initializeTestEnvironment({
    projectId: projeto,
    firestore: config.firestore && { host: '127.0.0.1', port: 8080, rules: config.firestore },
    storage: config.storage && { host: '127.0.0.1', port: 9199, rules: config.storage },
  });
}

export const com = (env, email) => env.authenticatedContext(email.split('@')[0], { email });
