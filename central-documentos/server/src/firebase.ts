import { applicationDefault, cert, getApps, initializeApp } from "firebase-admin/app";
import { getAuth } from "firebase-admin/auth";
import { getFirestore } from "firebase-admin/firestore";
import type { NextFunction, Request, Response } from "express";

if (!getApps().length) {
  const json = process.env.FIREBASE_SERVICE_ACCOUNT_JSON;
  initializeApp({
    projectId: process.env.FIREBASE_PROJECT_ID,
    credential: json ? cert(JSON.parse(json)) : applicationDefault(),
  });
}
export const db = getFirestore();

export type ReqUsuario = Request & { uid: string; email?: string };

/** Exige "Authorization: Bearer <ID token do Firebase>" e identifica o usuário. */
export async function exigirLogin(req: Request, res: Response, next: NextFunction) {
  const m = /^Bearer (.+)$/.exec(req.headers.authorization ?? "");
  if (!m) return void res.status(401).json({ erro: "Não autenticado." });
  try {
    const t = await getAuth().verifyIdToken(m[1]);
    (req as ReqUsuario).uid = t.uid;
    (req as ReqUsuario).email = t.email;
    next();
  } catch {
    res.status(401).json({ erro: "Sessão inválida ou expirada." });
  }
}
