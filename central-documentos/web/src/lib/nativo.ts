import { Capacitor } from "@capacitor/core";

/** true quando roda dentro do app Android (e não no navegador). */
export const ehApp = Capacitor.isNativePlatform();

const CHAVE = "cd_api_url";
/** No app, o endereço do servidor pode ser trocado na tela de login (sem recompilar). */
export function enderecoApi(): string {
  const salvo = ehApp ? localStorage.getItem(CHAVE) : null;
  return (salvo || import.meta.env.VITE_API_URL || "http://localhost:8787").replace(/\/+$/, "");
}
export function salvarEnderecoApi(url: string): string {
  const u = url.trim().replace(/\/+$/, "");
  if (!/^https:\/\/[^\s/]+(\/\S*)?$/i.test(u)) throw new Error("Informe um endereço que comece com https://");
  localStorage.setItem(CHAVE, u);
  return u;
}
export const enderecoSalvo = () => localStorage.getItem(CHAVE) ?? "";
