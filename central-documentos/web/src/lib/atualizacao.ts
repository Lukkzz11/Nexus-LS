import { App } from "@capacitor/app";
import { registerPlugin } from "@capacitor/core";
import { useCallback, useEffect, useState } from "react";
import { ehApp } from "./nativo";
import { precisaAtualizar, type VersaoPublicada } from "./versao";

type PluginAtualizador = {
  baixarEInstalar(o: { url: string; sha256: string }): Promise<void>;
  addListener(ev: "progresso", f: (e: { percentual: number }) => void): Promise<{ remove: () => Promise<void> }>;
};
const Atualizador = registerPlugin<PluginAtualizador>("Atualizador");

/** O APK novo fica no próprio site; o arquivo versao.json diz qual é a versão mais recente. */
export const SITE = ((import.meta.env.VITE_SITE_URL as string | undefined) ?? "https://central-documentos-gamma.vercel.app").replace(/\/+$/, "");

export function useAtualizacao() {
  const [nova, setNova] = useState<VersaoPublicada | null>(null);
  const [estado, setEstado] = useState<"idle" | "baixando" | "erro">("idle");
  const [percentual, setPercentual] = useState(0);
  const [erro, setErro] = useState("");

  const verificar = useCallback(async () => {
    if (!ehApp) return;
    try {
      const info = await App.getInfo();
      const r = await fetch(`${SITE}/app/versao.json?t=${Date.now()}`, { cache: "no-store" });
      if (!r.ok) return;
      const v = await r.json();
      if (precisaAtualizar(Number(info.build), v)) setNova(v);
    } catch { /* sem internet: tenta na próxima vez */ }
  }, []);

  useEffect(() => {
    if (!ehApp) return;
    void verificar();
    const h = App.addListener("appStateChange", (s) => { if (s.isActive) void verificar(); });
    return () => { void h.then((x) => x.remove()); };
  }, [verificar]);

  const atualizar = useCallback(async () => {
    if (!nova) return;
    setEstado("baixando"); setErro(""); setPercentual(0);
    const l = await Atualizador.addListener("progresso", (e) => setPercentual(e.percentual));
    try { await Atualizador.baixarEInstalar({ url: nova.apk, sha256: nova.sha256 }); setEstado("idle"); }
    catch (e) { setEstado("erro"); setErro((e as Error).message || "Não foi possível atualizar."); }
    finally { void l.remove(); }
  }, [nova]);

  return { nova, estado, percentual, erro, atualizar };
}
