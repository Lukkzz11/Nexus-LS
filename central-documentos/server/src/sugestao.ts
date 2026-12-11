import type { Pasta, Regras } from "./pastas.js";

// Palavras que, no nome da pasta/caminho, indicam cada categoria.
const PALAVRAS: Record<string, string[]> = {
  nota_fiscal: ["nota", "notas", "nf", "nfe", "fiscal", "fiscais"],
  boleto: ["boleto", "boletos", "cobranca", "cobrancas"],
  comprovante_pagamento: ["comprovante", "comprovantes", "pagamento", "pagamentos", "pix"],
  contrato: ["contrato", "contratos", "acordo", "termos"],
  documento_pessoal: ["pessoal", "pessoais", "rg", "cnh", "cpf", "identidade"],
  documento_empresarial: ["empresa", "empresarial", "empresariais", "cnpj", "societario"],
  recibo: ["recibo", "recibos"],
  orcamento: ["orcamento", "orcamentos", "proposta", "propostas"],
  documento_bancario: ["banco", "bancario", "bancarios", "extrato", "extratos", "fatura"],
  outros: ["outros", "diversos", "geral"],
};
const norm = (s: string) => s.normalize("NFD").replace(/[̀-ͯ]/g, "").toLowerCase();
const tokens = (s: string) => norm(s).split(/[^a-z0-9]+/).filter(Boolean);

export type Sugestao = { id: string; caminho: string; motivo: "regra" | "nome" | "principal" } | null;

/**
 * Escolhe o destino: 1) regra do usuário; 2) pasta existente cujo nome combina com a categoria
 * (a mais profunda ganha, pois é a mais específica); 3) a pasta principal. Sempre devolve IDs reais.
 */
export function sugerirPasta(categoria: string, pastas: Pasta[], regras: Regras, principalId: string | null): Sugestao {
  const regra = regras[categoria] && pastas.find((p) => p.id === regras[categoria]);
  if (regra) return { id: regra.id, caminho: regra.caminho, motivo: "regra" };
  const chaves = new Set(PALAVRAS[categoria] ?? []);
  let melhor: { p: Pasta; pontos: number; prof: number } | null = null;
  for (const p of pastas) {
    const pontos = tokens(p.nome).filter((t) => chaves.has(t)).length;
    if (!pontos) continue;
    const prof = p.caminho.split(" / ").length;
    if (!melhor || pontos > melhor.pontos || (pontos === melhor.pontos && prof > melhor.prof)) melhor = { p, pontos, prof };
  }
  if (melhor) return { id: melhor.p.id, caminho: melhor.p.caminho, motivo: "nome" };
  const raiz = principalId ? pastas.find((p) => p.id === principalId) : undefined;
  return raiz ? { id: raiz.id, caminho: raiz.caminho, motivo: "principal" } : null;
}
