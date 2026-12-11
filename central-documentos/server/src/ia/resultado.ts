import { CATEGORIAS, categoriaPorId, comporNome, type Campos, type Categoria } from "./categorias.js";

export type Analise = {
  categoria: string; categoriaNome: string; confianca: number; legivel: boolean;
  campos: Campos; resumo: string; nomeSugerido: string;
};

const dataIso = (v: unknown): string | null => {
  if (typeof v !== "string" || !/^\d{4}-\d{2}-\d{2}$/.test(v)) return null;
  const d = new Date(v + "T00:00:00Z");
  if (Number.isNaN(d.getTime()) || d.toISOString().slice(0, 10) !== v) return null;
  const a = d.getUTCFullYear();
  return a >= 1990 && a <= 2100 ? v : null;
};
const texto = (v: unknown, max = 120): string | null => (typeof v === "string" && v.trim() && !/^(null|desconhecido|n\/a|nao identificado|não identificado)$/i.test(v.trim()) ? v.trim().slice(0, max) : null);
const numero = (v: unknown): number | null => {
  const n = typeof v === "number" ? v : typeof v === "string" ? Number(v.replace(/\./g, "").replace(",", ".")) : NaN;
  return Number.isFinite(n) && n >= 0 && n < 1e12 ? Math.round(n * 100) / 100 : null;
};

export function sanearCampos(c: any = {}): Campos {
  c = c ?? {};
  return {
    emissor: texto(c.emissor), pessoa: texto(c.pessoa), data: dataIso(c.data), vencimento: dataIso(c.vencimento),
    valor: numero(c.valor), numero: texto(c.numero, 60), descricao: texto(c.descricao, 60),
  };
}

/** Valida a resposta do modelo: tudo fora do esperado vira "desconhecido" em vez de entrar no nome. */
export function interpretar(bruto: string, ext: string, categorias: Categoria[] = CATEGORIAS): Analise {
  const ini = bruto.indexOf("{"), fim = bruto.lastIndexOf("}");
  if (ini < 0 || fim <= ini) throw new Error("A IA não devolveu uma resposta no formato esperado.");
  let j: any;
  try { j = JSON.parse(bruto.slice(ini, fim + 1)); } catch { throw new Error("A IA devolveu uma resposta ilegível."); }
  const legivel = j.legivel !== false;
  const cat = categoriaPorId(String(j.categoria ?? ""), categorias);
  const campos = sanearCampos(j.campos);
  let confianca = typeof j.confianca === "number" ? Math.max(0, Math.min(1, j.confianca)) : 0.5;
  if (!legivel) confianca = Math.min(confianca, 0.2);
  const categoriaValida = categorias.some((x) => x.id === j.categoria);
  if (!categoriaValida) confianca = Math.min(confianca, 0.4);
  return {
    categoria: cat.id, categoriaNome: cat.nome, confianca: Math.round(confianca * 100) / 100, legivel, campos,
    resumo: texto(j.resumo, 200) ?? "", nomeSugerido: comporNome(cat, campos, ext),
  };
}
