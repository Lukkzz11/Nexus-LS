export type VersaoPublicada = { versionCode: number; versionName: string; apk: string; sha256: string; novidades?: string };
/** Pura (testável): há versão publicada mais nova que a instalada? Valida o formato antes de confiar. */
export function precisaAtualizar(instalada: number, v: unknown): v is VersaoPublicada {
  const x = v as Partial<VersaoPublicada> | null;
  return !!x && Number.isInteger(x.versionCode) && (x.versionCode as number) > instalada
    && typeof x.apk === "string" && x.apk.startsWith("https://") && typeof x.sha256 === "string" && /^[0-9a-f]{64}$/i.test(x.sha256);
}

