import { useCallback, useEffect, useState } from "react";
import { api } from "./api";

export type Registro = {
  id: string; hash?: string; nomeOriginal?: string; nomeFinal?: string; categoria?: string | null; emissor?: string | null; valor?: number | null;
  dataDocumento?: string | null; pastaId?: string; pastaCaminho?: string; usuarioEmail?: string; status: string; erro?: string; tentativas?: number;
  link?: string; criadoEm?: string; enviadoEm?: string; atualizadoEm?: string;
};
export type Resposta = { itens: Registro[]; resumo: { enviados: number; erros: number; total: number } };
export type Filtros = { q?: string; categoria?: string; status?: string; de?: string; ate?: string; limite?: number };

export function useHistorico(f: Filtros) {
  const [dados, setDados] = useState<Resposta | null>(null);
  const [erro, setErro] = useState("");
  const [carregando, setCarregando] = useState(true);
  const chave = JSON.stringify(f);
  const recarregar = useCallback(async () => {
    const p = new URLSearchParams();
    for (const [k, v] of Object.entries(JSON.parse(chave))) if (v) p.set(k, String(v));
    try { setDados(await api<Resposta>(`/api/historico?${p}`)); setErro(""); } catch (e) { setErro((e as Error).message); } finally { setCarregando(false); }
  }, [chave]);
  useEffect(() => { const t = setTimeout(() => void recarregar(), 250); return () => clearTimeout(t); }, [recarregar]);
  return { dados, erro, carregando, recarregar };
}

export const ROTULO_STATUS: Record<string, string> = { enviado: "Enviado", erro: "Erro", enviando: "Enviando", interrompido: "Interrompido" };
export const dataHora = (iso?: string) => (iso ? new Date(iso).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" }) : "—");
