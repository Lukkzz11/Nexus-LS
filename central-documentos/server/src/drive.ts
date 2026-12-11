import { google } from "googleapis";
import { createHmac, timingSafeEqual } from "node:crypto";
import { cifrar, decifrar } from "./crypto.js";
import { db } from "./firebase.js";

// Escopo mínimo: só arquivos criados pelo app ou escolhidos pelo usuário (Picker).
export const ESCOPOS = ["https://www.googleapis.com/auth/drive.file"];
const COL = "documentos_usuarios";

export function clienteOAuth() {
  const { GOOGLE_CLIENT_ID, GOOGLE_CLIENT_SECRET, GOOGLE_REDIRECT_URI } = process.env;
  if (!GOOGLE_CLIENT_ID || !GOOGLE_CLIENT_SECRET || !GOOGLE_REDIRECT_URI)
    throw new Error("Credenciais OAuth do Google não configuradas no servidor.");
  return new google.auth.OAuth2(GOOGLE_CLIENT_ID, GOOGLE_CLIENT_SECRET, GOOGLE_REDIRECT_URI);
}

// "state" assinado: liga o retorno do Google ao usuário que iniciou, com validade de 10 min.
function assinar(p: string) { return createHmac("sha256", process.env.TOKEN_ENC_KEY ?? "").update(p).digest("base64url"); }
export function criarState(uid: string): string {
  const p = Buffer.from(JSON.stringify({ uid, exp: Date.now() + 600_000 })).toString("base64url");
  return `${p}.${assinar(p)}`;
}
export function lerState(state: string): string | null {
  const [p, s] = state.split(".");
  if (!p || !s) return null;
  const esperado = Buffer.from(assinar(p)), recebido = Buffer.from(s);
  if (esperado.length !== recebido.length || !timingSafeEqual(esperado, recebido)) return null;
  const { uid, exp } = JSON.parse(Buffer.from(p, "base64url").toString());
  return Date.now() < exp ? uid : null;
}

export function urlDeAutorizacao(uid: string): string {
  return clienteOAuth().generateAuthUrl({
    access_type: "offline", prompt: "consent", scope: ESCOPOS, state: criarState(uid),
    include_granted_scopes: false,
  });
}

export async function salvarConexao(uid: string, codigo: string) {
  const o = clienteOAuth();
  const { tokens } = await o.getToken(codigo);
  if (!tokens.refresh_token) throw new Error("O Google não devolveu autorização permanente. Tente conectar de novo.");
  o.setCredentials(tokens);
  const info = await google.oauth2({ version: "v2", auth: o }).userinfo.get();
  await db.collection(COL).doc(uid).set({
    uid, driveConectado: true, driveEmail: info.data.email ?? null,
    refreshTokenCifrado: cifrar(tokens.refresh_token), conectadoEm: new Date().toISOString(),
  }, { merge: true });
}

/** Cliente autenticado do usuário; trata token revogado/expirado marcando a conexão como inválida. */
export async function clienteDoUsuario(uid: string) {
  const snap = await db.collection(COL).doc(uid).get();
  const d = snap.data();
  if (!d?.driveConectado || !d.refreshTokenCifrado) throw new ErroDrive("DRIVE_DESCONECTADO", "Google Drive não conectado.");
  const o = clienteOAuth();
  o.setCredentials({ refresh_token: decifrar(d.refreshTokenCifrado) });
  try {
    const { token } = await o.getAccessToken();
    if (!token) throw new Error("sem token");
    return { auth: o, accessToken: token, dados: d };
  } catch (e) {
    if (/invalid_grant/.test(String((e as Error).message))) {
      await db.collection(COL).doc(uid).set({ driveConectado: false, driveMotivo: "autorizacao_revogada" }, { merge: true });
      throw new ErroDrive("DRIVE_REVOGADO", "A autorização do Google expirou ou foi revogada. Conecte novamente.");
    }
    throw e;
  }
}

export class ErroDrive extends Error { constructor(public codigo: string, msg: string) { super(msg); } }

export async function desconectar(uid: string) {
  const snap = await db.collection(COL).doc(uid).get();
  const d = snap.data();
  if (d?.refreshTokenCifrado) {
    try { await clienteOAuth().revokeToken(decifrar(d.refreshTokenCifrado)); } catch { /* já revogado */ }
  }
  const { FieldValue } = await import("firebase-admin/firestore");
  await db.collection(COL).doc(uid).set({
    driveConectado: false, refreshTokenCifrado: FieldValue.delete(), pastaPrincipal: FieldValue.delete(), driveEmail: FieldValue.delete(),
  }, { merge: true });
}

export async function validarPastaPrincipal(uid: string, pastaId: string) {
  const { auth } = await clienteDoUsuario(uid);
  const r = await google.drive({ version: "v3", auth }).files.get({ fileId: pastaId, fields: "id,name,mimeType,trashed,capabilities(canAddChildren)", supportsAllDrives: true });
  const f = r.data;
  if (f.mimeType !== "application/vnd.google-apps.folder" || f.trashed) throw new ErroDrive("PASTA_INVALIDA", "O item escolhido não é uma pasta válida.");
  if (!f.capabilities?.canAddChildren) throw new ErroDrive("PASTA_SEM_PERMISSAO", "Você não tem permissão para gravar nessa pasta.");
  await db.collection(COL).doc(uid).set({ pastaPrincipal: { id: f.id, nome: f.name } }, { merge: true });
  return { id: f.id!, nome: f.name! };
}
