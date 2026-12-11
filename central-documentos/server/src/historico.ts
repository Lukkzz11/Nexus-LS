import { db } from "./firebase.js";

export type Registro = {
  id: string; uid?: string; usuarioEmail?: string; hash?: string; nomeOriginal?: string; nomeFinal?: string; categoria?: string | null;
  emissor?: string | null; valor?: number | null; dataDocumento?: string | null; pastaId?: string; pastaCaminho?: string;
  status?: string; erro?: string; tentativas?: number; link?: string; driveId?: string; criadoEm?: string; enviadoEm?: string; atualizadoEm?: string; tamanho?: number;
};
export type Filtros = { q?: string; categoria?: string; status?: string; de?: string; ate?: string };
export const ENVIANDO_EXPIRA_MS = 120_000;

/** "enviando" parado há mais de 2 min é uma operação interrompida (aba fechada, queda de rede): pode tentar de novo. */
export function statusEfetivo(r: Registro, agora = Date.now()): string {
  if (r.status === "enviando" && agora - Date.parse(r.atualizadoEm ?? "") > ENVIANDO_EXPIRA_MS) return "interrompido";
  return r.status ?? "desconhecido";
}
const norm = (s?: string | null) => (s ?? "").normalize("NFD").replace(/[̀-ͯ]/g, "").toLowerCase();
const dia = (r: Registro) => (r.enviadoEm ?? r.criadoEm ?? "").slice(0, 10);

export function filtrar(lista: Registro[], f: Filtros, agora = Date.now()): Registro[] {
  const q = norm(f.q).trim();
  return lista.filter((r) => {
    if (f.categoria && r.categoria !== f.categoria) return false;
    if (f.status && statusEfetivo(r, agora) !== f.status) return false;
    if (f.de && dia(r) < f.de) return false;
    if (f.ate && dia(r) > f.ate) return false;
    if (q && !norm([r.nomeFinal, r.nomeOriginal, r.emissor, r.pastaCaminho, r.usuarioEmail].filter(Boolean).join(" ")).includes(q)) return false;
    return true;
  });
}
export function resumir(lista: Registro[], agora = Date.now()) {
  let enviados = 0, erros = 0;
  for (const r of lista) { const s = statusEfetivo(r, agora); if (s === "enviado") enviados++; else if (s === "erro" || s === "interrompido") erros++; }
  return { enviados, erros, total: lista.length };
}
export const ordenar = (l: Registro[]) => [...l].sort((a, b) => (b.atualizadoEm ?? "").localeCompare(a.atualizadoEm ?? ""));

/** Somente os registros do próprio usuário (a consulta já filtra por uid; a checagem é redundante de propósito). */
export async function listarHistorico(uid: string, f: Filtros, limite = 100) {
  const snap = await db.collection("documentos_historico").where("uid", "==", uid).limit(1000).get();
  const todos = snap.docs.map((d) => ({ id: d.id, ...(d.data() as object) }) as Registro).filter((r) => r.uid === uid);
  const itens = ordenar(filtrar(todos, f)).slice(0, limite).map((r) => ({ ...r, status: statusEfetivo(r), hash: r.hash }));
  return { itens, resumo: resumir(todos) };
}

export type Operacao = "enviar" | "pasta_criada" | "drive_conectado" | "drive_desconectado" | "regras_salvas";
/** Registro de operações (auditoria simples por usuário). Nunca derruba a operação principal se falhar. */
export async function registrarOperacao(uid: string, tipo: Operacao, status: "ok" | "erro", detalhe: Record<string, unknown> = {}) {
  try { await db.collection("documentos_operacoes").add({ uid, tipo, status, detalhe, em: new Date().toISOString() }); } catch (e) { console.error("[operacoes]", (e as Error).message); }
}
