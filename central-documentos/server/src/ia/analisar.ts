import { detectarTipo } from "../arquivos.js";
import { interpretar, type Analise } from "./resultado.js";
import { promptDoSistema, type ProvedorIA } from "./provedores.js";

export const LIMITE_ANALISE = 20 * 1024 * 1024;

export async function analisarDocumento(p: ProvedorIA, bytes: Buffer): Promise<Analise & { provedor: string }> {
  const tipo = detectarTipo(bytes);
  if (!tipo) throw new Error("Formato não aceito para análise.");
  if (bytes.length > LIMITE_ANALISE) throw new Error("Arquivo grande demais para a análise por IA (máx. 20 MB).");
  const { sistema, usuario } = promptDoSistema();
  const bruto = await p.extrair({ bytes, mime: tipo.mime }, sistema, usuario);
  return { ...interpretar(bruto, tipo.ext), provedor: p.nome };
}

/** Limite simples por usuário para controlar custo (janela de 1 hora). */
export function criarLimitador(max = 40, janelaMs = 3_600_000, agora = () => Date.now()) {
  const m = new Map<string, number[]>();
  return (uid: string): boolean => {
    const t = agora(), l = (m.get(uid) ?? []).filter((x) => t - x < janelaMs);
    if (l.length >= max) { m.set(uid, l); return false; }
    l.push(t); m.set(uid, l); return true;
  };
}

type Item = { id: string; categoria?: string; dataDocumento?: string | null; valor?: number | null; emissor?: string | null; nomeFinal?: string; link?: string; status?: string };
const norm = (s?: string | null) => (s ?? "").normalize("NFD").replace(/[̀-ͯ]/g, "").toLowerCase().trim();

/** Procura no histórico do usuário documentos que parecem o mesmo (mesma categoria + data/valor/emissor). */
export function acharSemelhantes(analise: Analise, historico: Item[]): Item[] {
  const c = analise.campos;
  return historico.filter((h) => {
    if (h.status !== "enviado" || h.categoria !== analise.categoria) return false;
    let pontos = 0, sinais = 0;
    if (c.valor != null && h.valor != null) { sinais++; if (Math.abs(c.valor - h.valor) < 0.005) pontos++; }
    if (c.data && h.dataDocumento) { sinais++; if (c.data === h.dataDocumento) pontos++; }
    if (c.emissor && h.emissor) { sinais++; if (norm(c.emissor) === norm(h.emissor)) pontos++; }
    return sinais >= 2 && pontos === sinais;
  }).slice(0, 5);
}
