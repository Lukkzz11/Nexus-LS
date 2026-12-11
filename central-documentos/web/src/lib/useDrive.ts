import { useCallback, useEffect, useState } from "react";
import { api, type StatusDrive } from "./api";

export function useDrive() {
  const [status, setStatus] = useState<StatusDrive | null>(null);
  const [erro, setErro] = useState("");
  const recarregar = useCallback(async () => {
    try { setStatus(await api<StatusDrive>("/api/drive/status")); setErro(""); }
    catch (e) { setErro((e as Error).message); }
  }, []);
  useEffect(() => { void recarregar(); }, [recarregar]);
  return { status, erro, recarregar };
}
