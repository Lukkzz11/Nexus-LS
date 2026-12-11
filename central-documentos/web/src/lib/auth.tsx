import { createContext, useContext, useEffect, useState, type ReactNode } from "react";
import {
  GoogleAuthProvider, onAuthStateChanged, sendPasswordResetEmail,
  signInWithEmailAndPassword, signInWithPopup, signOut, type User,
} from "firebase/auth";
import { auth } from "./firebase";

type Ctx = {
  user: User | null;
  carregando: boolean;
  entrarEmail: (email: string, senha: string) => Promise<void>;
  entrarGoogle: () => Promise<void>;
  recuperarSenha: (email: string) => Promise<void>;
  sair: () => Promise<void>;
};
const AuthCtx = createContext<Ctx | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null>(null);
  const [carregando, setCarregando] = useState(true);
  useEffect(() => onAuthStateChanged(auth, (u) => { setUser(u); setCarregando(false); }), []);
  const value: Ctx = {
    user, carregando,
    entrarEmail: async (e, s) => { await signInWithEmailAndPassword(auth, e.trim(), s); },
    entrarGoogle: async () => { await signInWithPopup(auth, new GoogleAuthProvider()); },
    recuperarSenha: (e) => sendPasswordResetEmail(auth, e.trim()),
    sair: () => signOut(auth),
  };
  return <AuthCtx.Provider value={value}>{children}</AuthCtx.Provider>;
}
export function useAuth() {
  const c = useContext(AuthCtx);
  if (!c) throw new Error("AuthProvider ausente");
  return c;
}

export function mensagemErro(e: unknown): string {
  const code = (e as { code?: string })?.code ?? "";
  const mapa: Record<string, string> = {
    "auth/invalid-credential": "E-mail ou senha incorretos.",
    "auth/invalid-login-credentials": "E-mail ou senha incorretos.",
    "auth/popup-blocked": "O navegador bloqueou a janela do Google. Libere pop-ups para este site e tente de novo.",
    "auth/cancelled-popup-request": "Já existe uma janela de login aberta.",
    "auth/user-disabled": "Esta conta está desativada.",
    "auth/unauthorized-domain": "Este endereço do site não está autorizado no Firebase (Authorized domains).",
    "auth/wrong-password": "E-mail ou senha incorretos.",
    "auth/user-not-found": "Não existe conta com esse e-mail.",
    "auth/invalid-email": "E-mail inválido.",
    "auth/too-many-requests": "Muitas tentativas. Aguarde um pouco e tente de novo.",
    "auth/popup-closed-by-user": "Janela do Google fechada antes de concluir.",
    "auth/operation-not-allowed": "Este método de login não está habilitado no projeto.",
    "auth/network-request-failed": "Sem conexão com a internet.",
  };
  return mapa[code] ?? `Não foi possível entrar${code ? ` (${code})` : ""}. Tente novamente.`;
}
