// Gera uma nova versão do app Android e a deixa pronta para os celulares se atualizarem sozinhos.
// Uso: node scripts/publicar-apk.mjs "o que mudou"   (depois: commit + push da main => o Vercel publica)
import { execSync } from "node:child_process";
import { createHash } from "node:crypto";
import fs from "node:fs";
import path from "node:path";

const SITE = (process.env.VITE_SITE_URL || "https://central-documentos-gamma.vercel.app").replace(/\/+$/, "");
const novidades = process.argv[2] || "";
const gradle = "android/app/build.gradle";
let g = fs.readFileSync(gradle, "utf8");
const code = Number(/versionCode (\d+)/.exec(g)[1]) + 1;
const nome = `1.${code - 1}`;
g = g.replace(/versionCode \d+/, `versionCode ${code}`).replace(/versionName "[^"]*"/, `versionName "${nome}"`);
fs.writeFileSync(gradle, g);
console.log(`Versão ${nome} (código ${code})`);

fs.mkdirSync("C:/gtmp", { recursive: true });
const env = { ...process.env, TEMP: "C:\\gtmp", TMP: "C:\\gtmp", GRADLE_USER_HOME: process.env.GRADLE_USER_HOME || "C:\\gh" };
const run = (cmd, cwd = ".") => execSync(cmd, { stdio: "inherit", cwd, env });
run("npm run build");
run("npx cap sync android");
run(".\\gradlew.bat assembleRelease", "android");

const saida = "public/app";
fs.mkdirSync(saida, { recursive: true });
for (const f of fs.readdirSync(saida)) if (f.endsWith(".apk")) fs.unlinkSync(path.join(saida, f)); // só a última versão fica
const arq = `Central-de-Documentos-v${code}.apk`;
fs.copyFileSync("android/app/build/outputs/apk/release/app-release.apk", path.join(saida, arq));
const sha256 = createHash("sha256").update(fs.readFileSync(path.join(saida, arq))).digest("hex");
fs.writeFileSync(path.join(saida, "versao.json"), JSON.stringify({ versionCode: code, versionName: nome, apk: `${SITE}/app/${arq}`, sha256, novidades }, null, 2) + "\n");
console.log(`Pronto: ${saida}/${arq}\nsha256 ${sha256}\nAgora faça commit e push da main: o Vercel publica e os celulares avisam "Nova versão".`);
