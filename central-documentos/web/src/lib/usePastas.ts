import { useCallback, useEffect, useState } from "react";
import { api } from "./api";

export type Pasta = { id: string; nome: string; caminho: string };
export type Categoria = { id: string; nome: string };

export function usePastas() {
  const [pastas, setPastas] = useState<Pasta[]>([]);
  const [regras, setRegras] = useState<Record<string, string>>({});
  const [categorias, setCategorias] = useState<Categoria[]>([]);
  const [erro, setErro] = useState("");
  const recarregar = useCallback(async () => {
    try {
      const [a, c] = await Promise.all([api<{ pastas: Pasta[]; regras: Record<string, string> }>("/api/pastas"), api<Categoria[]>("/api/documentos/categorias")]);
      setPastas(a.pastas); setRegras(a.regras); setCategorias(c); setErro("");
    } catch (e) { setErro((e as Error).message); }
  }, []);
  useEffect(() => { void recarregar(); }, [recarregar]);
  return { pastas, regras, categorias, erro, recarregar };
}
