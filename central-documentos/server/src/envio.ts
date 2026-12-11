import { google } from "googleapis";
import { Readable } from "node:stream";
import { FieldValue } from "firebase-admin/firestore";
import { db } from "./firebase.js";
import { ErroDrive, clienteDoUsuario } from "./drive.js";
import { md5, nomeSeguro, sha256, validar } from "./arquivos.js";
import { registrarOperacao } from "./historico.js";

const HIST = "documentos_historico";
const MAX_TENTATIVAS = 5;

export type Resultado = { id: string; status: "enviado"; nome: string; driveId: string; link: string; duplicado?: boolean };

/**
 * Envia um arquivo ao Drive com idempotência: o registro é identificado por usuário+hash do conteúdo,
 * então reenviar o mesmo arquivo (ou repetir após falha) nunca cria cópia duplicada.
 * "enviado" só é gravado depois que o Drive devolve o arquivo e o MD5 confere.
 */
export async function enviarAoDrive(uid: string, arq: { buffer: Buffer; nomeOriginal: string }, opc: { nome?: string; pastaId?: string; pastaCaminho?: string; usuarioEmail?: string; meta?: { categoria?: string | null; dataDocumento?: string | null; valor?: number | null; emissor?: string | null } }): Promise<Resultado> {
  const v = validar(arq.buffer);
  if (!v.ok) throw new ErroDrive("ARQUIVO_INVALIDO", v.erro);
  const hash = sha256(arq.buffer);
  const id = `${uid}_${hash}`;
  const ref = db.collection(HIST).doc(id);

  const { auth, dados } = await clienteDoUsuario(uid);
  const pastaId = opc.pastaId ?? dados.pastaPrincipal?.id;
  if (!pastaId) throw new ErroDrive("SEM_PASTA", "Escolha a pasta principal em Configurações.");
  const nome = nomeSeguro(opc.nome || arq.nomeOriginal, v.tipo.ext);

  // Reserva atômica: impede dois envios simultâneos do mesmo arquivo e reconhece o que já foi enviado.
  const reserva = await db.runTransaction(async (t) => {
    const s = await t.get(ref);
    const d = s.data();
    if (d?.status === "enviado") return { duplicado: d };
    if (d?.status === "enviando" && Date.now() - Date.parse(d.atualizadoEm) < 120_000) return { emAndamento: true };
    if ((d?.tentativas ?? 0) >= MAX_TENTATIVAS) return { esgotado: true };
    t.set(ref, {
      uid, usuarioEmail: opc.usuarioEmail ?? null, pastaCaminho: opc.pastaCaminho ?? dados.pastaPrincipal?.nome ?? null, hash, nomeOriginal: arq.nomeOriginal, nomeFinal: nome, mime: v.tipo.mime, tamanho: arq.buffer.length,
      pastaId, ...(opc.meta ?? {}), status: "enviando", tentativas: (d?.tentativas ?? 0) + 1, erro: FieldValue.delete(),
      criadoEm: d?.criadoEm ?? new Date().toISOString(), atualizadoEm: new Date().toISOString(),
    }, { merge: true });
    return {};
  });
  if (reserva.duplicado) {
    const d = reserva.duplicado;
    return { id, status: "enviado", nome: d.nomeFinal, driveId: d.driveId, link: d.link, duplicado: true };
  }
  if (reserva.emAndamento) throw new ErroDrive("EM_ANDAMENTO", "Este arquivo já está sendo enviado.");
  if (reserva.esgotado) throw new ErroDrive("TENTATIVAS_ESGOTADAS", "Muitas tentativas falharam para este arquivo.");

  try {
    const drive = google.drive({ version: "v3", auth });
    const r = await drive.files.create({
      requestBody: { name: nome, parents: [pastaId], appProperties: { sha256: hash } },
      media: { mimeType: v.tipo.mime, body: Readable.from(arq.buffer) },
      fields: "id,name,webViewLink,md5Checksum,size", supportsAllDrives: true,
    });
    const f = r.data;
    if (!f.id) throw new Error("O Drive não confirmou o envio.");
    if (f.md5Checksum && f.md5Checksum !== md5(arq.buffer)) {
      await drive.files.delete({ fileId: f.id, supportsAllDrives: true }).catch(() => {});
      throw new Error("Falha de integridade: o arquivo no Drive difere do original.");
    }
    const link = f.webViewLink ?? `https://drive.google.com/file/d/${f.id}/view`;
    await ref.set({ status: "enviado", driveId: f.id, link, nomeFinal: f.name ?? nome, enviadoEm: new Date().toISOString(), atualizadoEm: new Date().toISOString() }, { merge: true });
    await registrarOperacao(uid, "enviar", "ok", { id, nome: f.name ?? nome, pastaId });
    return { id, status: "enviado", nome: f.name ?? nome, driveId: f.id, link };
  } catch (e) {
    const msg = (e as Error).message || "Erro desconhecido";
    await ref.set({ status: "erro", erro: msg.slice(0, 300), atualizadoEm: new Date().toISOString() }, { merge: true });
    await registrarOperacao(uid, "enviar", "erro", { id, erro: msg.slice(0, 200) });
    throw new ErroDrive("ENVIO_FALHOU", `Não foi possível enviar: ${msg}`);
  }
}
