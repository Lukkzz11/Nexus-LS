import { useCallback, useEffect, useState } from "react";
import { api, type StatusDrive } from "./api";
import { App } from "@capacitor/app";
import { ehApp } from "./nativo";

export function useDrive() {
  const [status, setStatus] = useState<StatusDrive | null>(null);
  const [erro, setErro] = useState("");
  const recarregar = useCallback(async () => {
    try { setStatus(await api<StatusDrive>("/api/drive/status")); setErro(""); }
    catch (e) { setErro((e as Error).message); }
  }, []);
  useEffect(() => { void recarregar(); }, [recarregar]);
  // No app, a autorização do Google acontece no navegador do celular; ao voltar, atualiza o status.
  useEffect(() => {
    if (!ehApp) return;
    const h = App.addListener("appStateChange", (s) => { if (s.isActive) void recarregar(); });
    return () => { void h.then((x) => x.remove()); };
  }, [recarregar]);
  return { status, erro, recarregar };
}
