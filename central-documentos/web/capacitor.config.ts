import type { CapacitorConfig } from "@capacitor/cli";

const config: CapacitorConfig = {
  appId: "com.nexusls.centraldocumentos",
  appName: "Central de Documentos",
  webDir: "dist",
  server: { androidScheme: "https" }, // origem https://localhost (já autorizada no Firebase)
  android: { allowMixedContent: false },
};
export default config;
