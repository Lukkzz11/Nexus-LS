import { auth } from "./firebase";

const BASE = import.meta.env.VITE_API_URL ?? "http://localhost:8787";

export class ErroApi extends Error {
  constructor(public status: number, public codigo: string | undefined, msg: string) { super(msg); }
}

export async function api<T>(caminho: string, opcoes: { metodo?: string; corpo?: unknown } = {}): Promise<T> {
  const token = await auth.currentUser?.getIdToken();
  let r: Response;
  try {
    r = await fetch(BASE + caminho, {
      method: opcoes.metodo ?? (opcoes.corpo ? "POST" : "GET"),
      headers: { ...(opcoes.corpo instanceof FormData ? {} : { "Content-Type": "application/json" }), Authorization: `Bearer ${token}` },
      body: opcoes.corpo ? (opcoes.corpo instanceof FormData ? opcoes.corpo : JSON.stringify(opcoes.corpo)) : undefined,
    });
  } catch {
    throw new ErroApi(0, "REDE", "Não foi possível falar com o servidor.");
  }
  const j = await r.json().catch(() => ({}));
  if (!r.ok) throw new ErroApi(r.status, j.codigo, j.erro ?? "Erro inesperado.");
  return j as T;
}

export type StatusDrive = {
  conectado: boolean; email: string | null; motivo: string | null;
  pastaPrincipal: { id: string; nome: string } | null;
};
