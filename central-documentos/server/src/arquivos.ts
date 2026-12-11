import { createHash } from "node:crypto";

export const TAMANHO_MAX = 25 * 1024 * 1024;
export type TipoArquivo = { mime: string; ext: string };

/** Identifica o tipo pelos bytes iniciais (não confia na extensão nem no Content-Type enviado). */
export function detectarTipo(b: Buffer): TipoArquivo | null {
  if (b.length >= 5 && b.subarray(0, 5).toString("latin1") === "%PDF-") return { mime: "application/pdf", ext: "pdf" };
  if (b.length >= 3 && b[0] === 0xff && b[1] === 0xd8 && b[2] === 0xff) return { mime: "image/jpeg", ext: "jpg" };
  if (b.length >= 8 && b.subarray(0, 8).equals(Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]))) return { mime: "image/png", ext: "png" };
  if (b.length >= 12 && b.subarray(0, 4).toString("latin1") === "RIFF" && b.subarray(8, 12).toString("latin1") === "WEBP") return { mime: "image/webp", ext: "webp" };
  return null;
}

export function validar(b: Buffer): { ok: true; tipo: TipoArquivo } | { ok: false; erro: string } {
  if (b.length === 0) return { ok: false, erro: "Arquivo vazio." };
  if (b.length > TAMANHO_MAX) return { ok: false, erro: "Arquivo maior que 25 MB." };
  const tipo = detectarTipo(b);
  if (!tipo) return { ok: false, erro: "Formato não aceito. Use PDF, JPG, PNG ou WEBP." };
  // PDF íntegro deve terminar com %%EOF (tolerando bytes finais)
  if (tipo.ext === "pdf" && !b.subarray(Math.max(0, b.length - 2048)).toString("latin1").includes("%%EOF"))
    return { ok: false, erro: "PDF incompleto ou corrompido." };
  return { ok: true, tipo };
}

export const sha256 = (b: Buffer) => createHash("sha256").update(b).digest("hex");
export const md5 = (b: Buffer) => createHash("md5").update(b).digest("hex");

/** Nome seguro para o Drive: sem separadores/controle, tamanho limitado, extensão garantida. */
export function nomeSeguro(nome: string, ext: string): string {
  const base = nome.replace(/\.[^.]*$/, "").replace(/[\\/:*?"<>|\u0000-\u001f]/g, " ").replace(/\s+/g, " ").trim().slice(0, 120) || "documento";
  return `${base}.${ext}`;
}
