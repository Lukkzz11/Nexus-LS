import "dotenv/config";
import cors from "cors";
import express from "express";
import multer from "multer";
import { TAMANHO_MAX, validar } from "./arquivos.js";
import { enviarAoDrive } from "./envio.js";
import { acharSemelhantes, analisarDocumento, criarLimitador } from "./ia/analisar.js";
import { provedorDoAmbiente } from "./ia/provedores.js";
import { CATEGORIAS, categoriaPorId, comporNome } from "./ia/categorias.js";
import { sanearCampos } from "./ia/resultado.js";
import { criarSubpasta, lerRegras, listarPastas, pastaPermitida, registrarPasta, salvarRegras } from "./pastas.js";
import { sugerirPasta } from "./sugestao.js";
import { listarHistorico, registrarOperacao } from "./historico.js";
import { db, exigirLogin, type ReqUsuario } from "./firebase.js";
import { ErroDrive, clienteDoUsuario, desconectar, lerState, salvarConexao, urlDeAutorizacao, validarPastaPrincipal } from "./drive.js";

const app = express();
const WEB = process.env.WEB_ORIGIN ?? "http://localhost:5180";
// Site (Vercel) + app Android (Capacitor usa https://localhost). WEB_ORIGIN aceita vários endereços separados por vírgula.
const ORIGENS = [...WEB.split(",").map((x) => x.trim()).filter(Boolean), "https://localhost", "capacitor://localhost"];
app.use(cors({ origin: ORIGENS }));
app.disable("x-powered-by");
app.use((_q, res, next) => { res.setHeader("X-Content-Type-Options", "nosniff"); res.setHeader("Referrer-Policy", "no-referrer"); res.setHeader("Cache-Control", "no-store"); next(); });
app.use(express.json({ limit: "1mb" }));
// Limite geral por usuário autenticado (além do limite específico das análises por IA).
const podeUsarApi = criarLimitador(Number(process.env.API_LIMITE_POR_MINUTO ?? 120), 60_000);
const limitarApi: express.RequestHandler = (req, res, next) => (podeUsarApi((req as ReqUsuario).uid) ? next() : void res.status(429).json({ erro: "Muitas requisições. Aguarde um instante." }));

const erro = (res: express.Response, e: unknown) => {
  if (e instanceof ErroDrive) return void res.status(["DRIVE_DESCONECTADO","DRIVE_REVOGADO"].includes(e.codigo) ? 409 : e.codigo === "ENVIO_FALHOU" ? 502 : 400).json({ codigo: e.codigo, erro: e.message });
  console.error(e);
  res.status(500).json({ erro: "Erro interno." });
};

app.get("/api/saude", (_q, r) => r.json({ ok: true }));

app.get("/api/drive/status", exigirLogin, limitarApi, async (req, res) => {
  const d = (await db.collection("documentos_usuarios").doc((req as ReqUsuario).uid).get()).data();
  res.json({
    conectado: !!d?.driveConectado, email: d?.driveEmail ?? null,
    pastaPrincipal: d?.pastaPrincipal ?? null, motivo: d?.driveMotivo ?? null,
  });
});

app.post("/api/drive/conectar", exigirLogin, limitarApi, (req, res) => {
  try { res.json({ url: urlDeAutorizacao((req as ReqUsuario).uid) }); } catch (e) { erro(res, e); }
});

// Retorno do Google (navegador do usuário): sem login Firebase; confiança vem do "state" assinado.
app.get("/api/drive/callback", async (req, res) => {
  const destino = (q: string) => res.redirect(`${ORIGENS[0]}/configuracoes?${q}`);
  if (req.query.error) return destino("drive=negado");
  const uid = lerState(String(req.query.state ?? ""));
  if (!uid) return destino("drive=state_invalido");
  try { await salvarConexao(uid, String(req.query.code)); destino("drive=ok"); }
  catch (e) { console.error(e); destino("drive=falha"); }
});

app.post("/api/drive/desconectar", exigirLogin, limitarApi, async (req, res) => {
  try { const uid = (req as ReqUsuario).uid; await desconectar(uid); await registrarOperacao(uid, "drive_desconectado", "ok"); res.json({ ok: true }); } catch (e) { erro(res, e); }
});

// Token de acesso de curta duração (~1h) só para o Google Picker abrir no navegador. O refresh token nunca sai do servidor.
app.post("/api/drive/picker", exigirLogin, limitarApi, async (req, res) => {
  try {
    const { accessToken } = await clienteDoUsuario((req as ReqUsuario).uid);
    res.json({ accessToken, apiKey: process.env.GOOGLE_PICKER_API_KEY ?? "", appId: (process.env.GOOGLE_CLIENT_ID ?? "").split("-")[0] });
  } catch (e) { erro(res, e); }
});

app.post("/api/drive/pasta-principal", exigirLogin, limitarApi, async (req, res) => {
  const id = String(req.body?.id ?? "");
  if (!/^[\w-]{10,}$/.test(id)) return void res.status(400).json({ erro: "ID de pasta inválido." });
  try { res.json(await validarPastaPrincipal((req as ReqUsuario).uid, id)); } catch (e) { erro(res, e); }
});

const lerMeta = (bruto: unknown) => {
  try {
    const m = JSON.parse(String(bruto ?? "{}"));
    const txt = (v: unknown) => (typeof v === "string" ? v.slice(0, 120) : null);
    return { categoria: CATEGORIAS.some((c) => c.id === m.categoria) ? m.categoria : null, dataDocumento: /^\d{4}-\d{2}-\d{2}$/.test(m.dataDocumento) ? m.dataDocumento : null, valor: typeof m.valor === "number" && Number.isFinite(m.valor) ? m.valor : null, emissor: txt(m.emissor) };
  } catch { return {}; }
};
const upload = multer({ storage: multer.memoryStorage(), limits: { fileSize: TAMANHO_MAX, files: 1 } });

// Validação no servidor antes de qualquer envio (formato real, tamanho, integridade básica).
app.post("/api/documentos/validar", exigirLogin, limitarApi, upload.single("arquivo"), (req, res) => {
  if (!req.file) return void res.status(400).json({ erro: "Nenhum arquivo recebido." });
  const v = validar(req.file.buffer);
  v.ok ? res.json({ ok: true, mime: v.tipo.mime }) : res.status(400).json({ ok: false, erro: v.erro });
});

/** Destino sugerido com IDs reais; se o Drive não estiver conectado, simplesmente não sugere. */
async function sugestaoPara(uid: string, categoria: string) {
  try {
    const [pastas, regras, perfil] = await Promise.all([listarPastas(uid), lerRegras(uid), db.collection("documentos_usuarios").doc(uid).get()]);
    return sugerirPasta(categoria, pastas, regras, perfil.data()?.pastaPrincipal?.id ?? null);
  } catch { return null; }
}

const podeAnalisar = criarLimitador(Number(process.env.IA_LIMITE_POR_HORA ?? 40));

app.get("/api/documentos/categorias", exigirLogin, limitarApi, (_q, res) => res.json(CATEGORIAS.map(({ id, nome }) => ({ id, nome }))));

// Lê o documento com IA: categoria, dados, nome sugerido e possíveis duplicatas. Não envia nada ao Drive.
app.post("/api/documentos/analisar", exigirLogin, limitarApi, upload.single("arquivo"), async (req, res) => {
  if (!req.file) return void res.status(400).json({ erro: "Nenhum arquivo recebido." });
  const v = validar(req.file.buffer);
  if (!v.ok) return void res.status(400).json({ erro: v.erro });
  const prov = provedorDoAmbiente();
  if (!prov) return void res.status(503).json({ codigo: "IA_NAO_CONFIGURADA", erro: "A análise por IA ainda não foi configurada no servidor." });
  const uid = (req as ReqUsuario).uid;
  if (!podeAnalisar(uid)) return void res.status(429).json({ erro: "Limite de análises por hora atingido. Tente mais tarde." });
  try {
    const a = await analisarDocumento(prov, req.file.buffer);
    const snap = await db.collection("documentos_historico").where("uid", "==", uid).where("categoria", "==", a.categoria).limit(200).get();
    const semelhantes = acharSemelhantes(a, snap.docs.map((d) => ({ id: d.id, ...(d.data() as object) })))
      .map((h) => ({ id: h.id, nome: h.nomeFinal, link: h.link }));
    res.json({ ...a, semelhantes, pastaSugerida: await sugestaoPara(uid, a.categoria) });
  } catch (e) { console.error("[ia]", (e as Error).message); res.status(502).json({ codigo: "IA_FALHOU", erro: (e as Error).message }); }
});

// Muda a categoria na conferência: recompõe o nome e o destino sem chamar a IA de novo.
app.post("/api/documentos/reclassificar", exigirLogin, limitarApi, async (req, res) => {
  const cat = categoriaPorId(String(req.body?.categoria ?? ""));
  const ext = ["pdf", "jpg", "png", "webp"].includes(req.body?.ext) ? req.body.ext : "pdf";
  res.json({ categoria: cat.id, categoriaNome: cat.nome, nomeSugerido: comporNome(cat, sanearCampos(req.body?.campos), ext), pastaSugerida: await sugestaoPara((req as ReqUsuario).uid, cat.id) });
});

app.get("/api/historico", exigirLogin, limitarApi, async (req, res) => {
  try {
    const q = req.query, t = (v: unknown) => (typeof v === "string" && v.length <= 100 ? v : undefined);
    const limite = Math.min(200, Math.max(1, Number(q.limite) || 100));
    res.json(await listarHistorico((req as ReqUsuario).uid, { q: t(q.q), categoria: t(q.categoria), status: t(q.status), de: t(q.de), ate: t(q.ate) }, limite));
  } catch (e) { erro(res, e); }
});

app.get("/api/pastas", exigirLogin, limitarApi, async (req, res) => {
  try { const uid = (req as ReqUsuario).uid; const [pastas, regras] = await Promise.all([listarPastas(uid), lerRegras(uid)]); res.json({ pastas, regras }); } catch (e) { erro(res, e); }
});
app.post("/api/pastas/registrar", exigirLogin, limitarApi, async (req, res) => {
  try { res.json(await registrarPasta((req as ReqUsuario).uid, String(req.body?.id ?? ""))); } catch (e) { erro(res, e); }
});
// Só cria quando o usuário pede (e confirma na tela); antes procura pasta de mesmo nome para não duplicar.
app.post("/api/pastas/criar", exigirLogin, limitarApi, async (req, res) => {
  try { const uid = (req as ReqUsuario).uid; const r = await criarSubpasta(uid, String(req.body?.paiId ?? ""), String(req.body?.nome ?? "")); await registrarOperacao(uid, "pasta_criada", "ok", { id: r.id, caminho: r.caminho, jaExistia: r.jaExistia }); res.json(r); } catch (e) { erro(res, e); }
});
app.put("/api/regras", exigirLogin, limitarApi, async (req, res) => {
  try {
    const uid = (req as ReqUsuario).uid;
    res.json({ regras: await salvarRegras(uid, req.body?.regras ?? {}, await listarPastas(uid), CATEGORIAS.map((c) => c.id)) });
  } catch (e) { erro(res, e); }
});

app.post("/api/documentos/enviar", exigirLogin, limitarApi, upload.single("arquivo"), async (req, res) => {
  if (!req.file) return void res.status(400).json({ erro: "Nenhum arquivo recebido." });
  try {
    const uid = (req as ReqUsuario).uid;
    const pastaId = req.body?.pastaId ? String(req.body.pastaId) : undefined;
    const pasta = pastaId ? await pastaPermitida(uid, pastaId) : null;
    if (pastaId && !pasta) return void res.status(400).json({ codigo: "PASTA_DESCONHECIDA", erro: "Pasta de destino inválida." });
    const nomeOriginal = Buffer.from(req.file.originalname, "latin1").toString("utf8");
    res.json(await enviarAoDrive(uid, { buffer: req.file.buffer, nomeOriginal }, { nome: req.body?.nome, pastaId, pastaCaminho: pasta?.caminho, usuarioEmail: (req as ReqUsuario).email, meta: lerMeta(req.body?.meta) }));
  } catch (e) { erro(res, e); }
});

app.use((e: any, _q: express.Request, res: express.Response, next: express.NextFunction) => {
  if (e?.code === "LIMIT_FILE_SIZE") return void res.status(413).json({ erro: "Arquivo maior que 25 MB." });
  next(e);
});

app.listen(Number(process.env.PORT ?? 8787), () => console.log("API Central de Documentos ativa"));
