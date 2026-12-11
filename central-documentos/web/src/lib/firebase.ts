import { initializeApp, getApps, getApp } from "firebase/app";
import { getAuth, browserLocalPersistence, setPersistence } from "firebase/auth";
import { getFirestore } from "firebase/firestore";

// Tolera colagem errada no Vercel: remove o nome da variável, aspas e espaços do valor.
const limpa = (v: unknown) => String(v ?? "").replace(/^\s*VITE_[A-Z_]+\s*=\s*/, "").replace(/^["']|["']$/g, "").trim();

// Mesmo projeto Firebase do Life (variáveis copiadas do .env do Life; nada é alterado lá).
const config = {
  apiKey: limpa(import.meta.env.VITE_FIREBASE_API_KEY),
  authDomain: limpa(import.meta.env.VITE_FIREBASE_AUTH_DOMAIN),
  projectId: limpa(import.meta.env.VITE_FIREBASE_PROJECT_ID),
  storageBucket: limpa(import.meta.env.VITE_FIREBASE_STORAGE_BUCKET),
  messagingSenderId: limpa(import.meta.env.VITE_FIREBASE_MESSAGING_SENDER_ID),
  appId: limpa(import.meta.env.VITE_FIREBASE_APP_ID),
};

export const app = getApps().length ? getApp() : initializeApp(config);
export const auth = getAuth(app);
export const db = getFirestore(app);
void setPersistence(auth, browserLocalPersistence);
