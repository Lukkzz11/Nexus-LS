export const TAMANHO_MAX = 25 * 1024 * 1024;

const eq = (b: Uint8Array, a: number[], off = 0) => a.every((v, i) => b[off + i] === v);

/** Confere o formato real pelos bytes iniciais (espelha a validação do servidor). */
export async function validarArquivo(f: File): Promise<{ ok: true; mime: string } | { ok: false; erro: string }> {
  if (f.size === 0) return { ok: false, erro: "Arquivo vazio." };
  if (f.size > TAMANHO_MAX) return { ok: false, erro: "Maior que 25 MB." };
  const b = new Uint8Array(await f.slice(0, 12).arrayBuffer());
  if (eq(b, [0x25, 0x50, 0x44, 0x46, 0x2d])) {
    const fim = new TextDecoder("latin1").decode(await f.slice(Math.max(0, f.size - 2048)).arrayBuffer());
    return fim.includes("%%EOF") ? { ok: true, mime: "application/pdf" } : { ok: false, erro: "PDF incompleto ou corrompido." };
  }
  if (eq(b, [0xff, 0xd8, 0xff])) return { ok: true, mime: "image/jpeg" };
  if (eq(b, [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a])) return { ok: true, mime: "image/png" };
  if (eq(b, [0x52, 0x49, 0x46, 0x46]) && eq(b, [0x57, 0x45, 0x42, 0x50], 8)) return { ok: true, mime: "image/webp" };
  return { ok: false, erro: "Formato não aceito. Use PDF, JPG, PNG ou WEBP." };
}

export async function hashArquivo(f: File): Promise<string> {
  const d = await crypto.subtle.digest("SHA-256", await f.arrayBuffer());
  return [...new Uint8Array(d)].map((x) => x.toString(16).padStart(2, "0")).join("");
}

export const formatarTamanho = (n: number) => n < 1024 * 1024 ? `${Math.max(1, Math.round(n / 1024))} KB` : `${(n / 1048576).toFixed(1)} MB`;
