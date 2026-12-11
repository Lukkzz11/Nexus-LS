// Categorias e modelos de nome. Extensível: basta acrescentar uma linha (futuramente virá de documentos_configuracoes).
export type Categoria = { id: string; nome: string; descricao: string; modelo: string };

export const CATEGORIAS: Categoria[] = [
  { id: "nota_fiscal", nome: "Nota fiscal", descricao: "NF-e, NFC-e, DANFE, nota de serviço, cupom fiscal", modelo: "NF_{emissor}_{data}" },
  { id: "boleto", nome: "Boleto", descricao: "boleto bancário ou de cobrança com linha digitável", modelo: "Boleto_{emissor}_Vencimento_{vencimento}" },
  { id: "comprovante_pagamento", nome: "Comprovante de pagamento", descricao: "comprovante de Pix, TED, DOC, transferência ou pagamento", modelo: "Comprovante_Pagamento_{data}" },
  { id: "contrato", nome: "Contrato", descricao: "contrato, termo, aditivo ou acordo assinado ou a assinar", modelo: "Contrato_{pessoa}_{data}" },
  { id: "documento_pessoal", nome: "Documento pessoal", descricao: "RG, CNH, CPF, comprovante de residência, certidões", modelo: "DocPessoal_{pessoa}_{descricao}" },
  { id: "documento_empresarial", nome: "Documento empresarial", descricao: "CNPJ, contrato social, alvará, certidões da empresa", modelo: "DocEmpresa_{emissor}_{descricao}" },
  { id: "recibo", nome: "Recibo", descricao: "recibo de pagamento ou de recebimento", modelo: "Recibo_{emissor}_{data}" },
  { id: "orcamento", nome: "Orçamento", descricao: "orçamento, proposta comercial ou pedido de compra", modelo: "Orcamento_{emissor}_{data}" },
  { id: "documento_bancario", nome: "Documento bancário", descricao: "extrato, fatura de cartão, informe, comprovante de renda bancário", modelo: "Bancario_{emissor}_{data}" },
  { id: "outros", nome: "Outros", descricao: "qualquer documento que não se encaixe nas demais categorias", modelo: "Documento_{descricao}_{data}" },
];

export const categoriaPorId = (id: string, lista: Categoria[] = CATEGORIAS) => lista.find((c) => c.id === id) ?? lista.find((c) => c.id === "outros")!;

export type Campos = {
  emissor: string | null; // empresa/fornecedor/banco que emitiu
  pessoa: string | null; // pessoa ou parte principal (cliente, contratante, titular)
  data: string | null; // AAAA-MM-DD, data do documento
  vencimento: string | null; // AAAA-MM-DD
  valor: number | null;
  numero: string | null; // número da nota/boleto/contrato
  descricao: string | null; // 2 a 4 palavras sobre o conteúdo
};

const limpo = (s: string, max = 40) =>
  s.normalize("NFC").replace(/[\\/:*?"<>|\u0000-\u001f]/g, " ").replace(/[^\p{L}\p{N}\s.-]/gu, " ").trim().replace(/\s+/g, "-").replace(/-+/g, "-").replace(/^[-.]+|[-.]+$/g, "").slice(0, max);

/** Monta o nome a partir do modelo; campo desconhecido é omitido (nunca inventado). */
export function comporNome(cat: Categoria, c: Campos, ext: string): string {
  const partes = cat.modelo.split("_").flatMap((t) => {
    const m = /^\{(\w+)\}$/.exec(t);
    if (!m) return [t];
    const v = (c as Record<string, unknown>)[m[1]];
    const txt = v == null ? "" : limpo(String(v));
    return txt ? [txt] : [];
  });
  // "Vencimento_" sem data fica sem sentido: remove rótulos órfãos
  const limpas = partes.filter((p, i) => !(p === "Vencimento" && i === partes.length - 1));
  return `${limpas.join("_") || "Documento"}.${ext}`;
}
