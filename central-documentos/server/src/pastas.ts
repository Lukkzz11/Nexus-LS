import { google, type drive_v3 } from "googleapis";
import { db } from "./firebase.js";
import { ErroDrive, clienteDoUsuario } from "./drive.js";

export type Pasta = { id: string; nome: string; caminho: string };
const FOLDER = "application/vnd.google-apps.folder";
const COL_PASTAS = "documentos_pastas";
const COL_CONF = "documentos_configuracoes";
const ID_OK = /^[\w-]{10,}$/;

const escaparQ = (s: string) => s.replace(/\\/g, "\\\\").replace(/'/g, "\\'");

async function filhas(drive: drive_v3.Drive, paiId: string): Promise<{ id: string; name: string }[]> {
  const out: { id: string; name: string }[] = [];
  let token: string | undefined;
  do {
    const r = await drive.files.list({
      q: `'${escaparQ(paiId)}' in parents and mimeType='${FOLDER}' and trashed=false`,
      fields: "nextPageToken, files(id,name)", pageSize: 100, pageToken: token, orderBy: "name", supportsAllDrives: true, includeItemsFromAllDrives: true,
    });
    out.push(...((r.data.files ?? []) as { id: string; name: string }[]));
    token = r.data.nextPageToken ?? undefined;
  } while (token && out.length < 300);
  return out;
}

/**
 * Pastas que o app enxerga: a principal + as escolhidas no Picker + as subpastas de cada uma (até 3 níveis).
 * Com o escopo drive.file o Google só mostra o que o app criou ou o que o usuário escolheu; o resto não aparece.
 */
export async function listarPastas(uid: string): Promise<Pasta[]> {
  const { auth, dados } = await clienteDoUsuario(uid);
  const drive = google.drive({ version: "v3", auth });
  const raizes: { id: string; nome: string }[] = [];
  if (dados.pastaPrincipal?.id) raizes.push({ id: dados.pastaPrincipal.id, nome: dados.pastaPrincipal.nome });
  const reg = await db.collection(COL_PASTAS).where("uid", "==", uid).limit(100).get();
  for (const d of reg.docs) { const x = d.data(); if (!raizes.some((r) => r.id === x.pastaId)) raizes.push({ id: x.pastaId, nome: x.nome }); }

  const vistos = new Map<string, Pasta>();
  for (const r of raizes) {
    if (vistos.has(r.id)) continue;
    vistos.set(r.id, { id: r.id, nome: r.nome, caminho: r.nome });
    let nivel = [{ id: r.id, caminho: r.nome }];
    for (let prof = 0; prof < 3 && nivel.length && vistos.size < 400; prof++) {
      const prox: typeof nivel = [];
      for (const pai of nivel) {
        let fs: { id: string; name: string }[] = [];
        try { fs = await filhas(drive, pai.id); } catch { continue; } // pasta sem acesso: ignora
        for (const f of fs) {
          if (vistos.has(f.id)) continue;
          const caminho = `${pai.caminho} / ${f.name}`;
          vistos.set(f.id, { id: f.id, nome: f.name, caminho });
          prox.push({ id: f.id, caminho });
        }
      }
      nivel = prox;
    }
  }
  return [...vistos.values()];
}

export async function registrarPasta(uid: string, pastaId: string): Promise<Pasta> {
  if (!ID_OK.test(pastaId)) throw new ErroDrive("PASTA_INVALIDA", "ID de pasta inválido.");
  const { auth } = await clienteDoUsuario(uid);
  const f = (await google.drive({ version: "v3", auth }).files.get({ fileId: pastaId, fields: "id,name,mimeType,trashed,capabilities(canAddChildren)", supportsAllDrives: true })).data;
  if (f.mimeType !== FOLDER || f.trashed) throw new ErroDrive("PASTA_INVALIDA", "O item escolhido não é uma pasta válida.");
  if (!f.capabilities?.canAddChildren) throw new ErroDrive("PASTA_SEM_PERMISSAO", "Você não tem permissão para gravar nessa pasta.");
  await db.collection(COL_PASTAS).doc(`${uid}_${f.id}`).set({ uid, pastaId: f.id, nome: f.name, registradoEm: new Date().toISOString() }, { merge: true });
  return { id: f.id!, nome: f.name!, caminho: f.name! };
}

export const nomePastaValido = (n: string) => n.trim().length >= 1 && n.trim().length <= 100 && !/[\\/:*?"<>|\u0000-\u001f]/.test(n);

/** Cria subpasta só quando pedido, e antes procura uma com o mesmo nome para não duplicar. */
export async function criarSubpasta(uid: string, paiId: string, nome: string): Promise<Pasta & { jaExistia: boolean }> {
  const n = nome.trim();
  if (!nomePastaValido(n)) throw new ErroDrive("NOME_INVALIDO", "Nome de pasta inválido.");
  const permitidas = await listarPastas(uid);
  const pai = permitidas.find((p) => p.id === paiId);
  if (!pai) throw new ErroDrive("PASTA_DESCONHECIDA", "A pasta de origem não é uma das pastas do app.");
  const { auth } = await clienteDoUsuario(uid);
  const drive = google.drive({ version: "v3", auth });
  const ja = await drive.files.list({
    q: `'${escaparQ(paiId)}' in parents and name='${escaparQ(n)}' and mimeType='${FOLDER}' and trashed=false`,
    fields: "files(id,name)", pageSize: 1, supportsAllDrives: true, includeItemsFromAllDrives: true,
  });
  const existente = ja.data.files?.[0];
  if (existente?.id) return { id: existente.id, nome: n, caminho: `${pai.caminho} / ${n}`, jaExistia: true };
  const c = await drive.files.create({ requestBody: { name: n, mimeType: FOLDER, parents: [paiId] }, fields: "id,name", supportsAllDrives: true });
  if (!c.data.id) throw new ErroDrive("PASTA_NAO_CRIADA", "O Drive não confirmou a criação da pasta.");
  return { id: c.data.id, nome: n, caminho: `${pai.caminho} / ${n}`, jaExistia: false };
}

export type Regras = Record<string, string>; // categoriaId -> pastaId

export async function lerRegras(uid: string): Promise<Regras> {
  const d = (await db.collection(COL_CONF).doc(uid).get()).data();
  return (d?.regras ?? {}) as Regras;
}
export async function salvarRegras(uid: string, regras: Regras, pastas: Pasta[], categorias: string[]) {
  const ok: Regras = {};
  for (const [cat, pasta] of Object.entries(regras)) {
    if (categorias.includes(cat) && pastas.some((p) => p.id === pasta)) ok[cat] = pasta;
  }
  await db.collection(COL_CONF).doc(uid).set({ uid, regras: ok, atualizadoEm: new Date().toISOString() }, { merge: true });
  return ok;
}

/** O destino enviado pelo navegador só vale se for uma pasta conhecida do usuário (nunca um ID arbitrário). */
export async function pastaPermitida(uid: string, pastaId: string): Promise<Pasta | null> {
  if (!ID_OK.test(pastaId)) return null;
  return (await listarPastas(uid)).find((p) => p.id === pastaId) ?? null;
}
