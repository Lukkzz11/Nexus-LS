import "dotenv/config";
import cors from "cors";
import express from "express";
import multer from "multer";
import { TAMANHO_MAX, validar } from "./arquivos.js";
import { enviarAoDrive } from "./envio.js";
import { db, exigirLogin, type ReqUsuario } from "./firebase.js";
import { ErroDrive, clienteDoUsuario, desconectar, lerState, salvarConexao, urlDeAutorizacao, validarPastaPrincipal } from "./drive.js";

const app = express();
const WEB = process.env.WEB_ORIGIN ?? "http://localhost:5180";
app.use(cors({ origin: WEB }));
app.use(express.json({ limit: "1mb" }));

const erro = (res: express.Response, e: unknown) => {
  if (e instanceof ErroDrive) return void res.status(["DRIVE_DESCONECTADO","DRIVE_REVOGADO"].includes(e.codigo) ? 409 : e.codigo === "ENVIO_FALHOU" ? 502 : 400).json({ codigo: e.codigo, erro: e.message });
  console.error(e);
  res.status(500).json({ erro: "Erro interno." });
};

app.get("/api/saude", (_q, r) => r.json({ ok: true }));

app.get("/api/drive/status", exigirLogin, async (req, res) => {
  const d = (await db.collection("documentos_usuarios").doc((req as ReqUsuario).uid).get()).data();
  res.json({
    conectado: !!d?.driveConectado, email: d?.driveEmail ?? null,
    pastaPrincipal: d?.pastaPrincipal ?? null, motivo: d?.driveMotivo ?? null,
  });
});

app.post("/api/drive/conectar", exigirLogin, (req, res) => {
  try { res.json({ url: urlDeAutorizacao((req as ReqUsuario).uid) }); } catch (e) { erro(res, e); }
});

// Retorno do Google (navegador do usuário): sem login Firebase; confiança vem do "state" assinado.
app.get("/api/drive/callback", async (req, res) => {
  const destino = (q: string) => res.redirect(`${WEB}/configuracoes?${q}`);
  if (req.query.error) return destino("drive=negado");
  const uid = lerState(String(req.query.state ?? ""));
  if (!uid) return destino("drive=state_invalido");
  try { await salvarConexao(uid, String(req.query.code)); destino("drive=ok"); }
  catch (e) { console.error(e); destino("drive=falha"); }
});

app.post("/api/drive/desconectar", exigirLogin, async (req, res) => {
  try { await desconectar((req as ReqUsuario).uid); res.json({ ok: true }); } catch (e) { erro(res, e); }
});

// Token de acesso de curta duração (~1h) só para o Google Picker abrir no navegador. O refresh token nunca sai do servidor.
app.post("/api/drive/picker", exigirLogin, async (req, res) => {
  try {
    const { accessToken } = await clienteDoUsuario((req as ReqUsuario).uid);
    res.json({ accessToken, apiKey: process.env.GOOGLE_PICKER_API_KEY ?? "", appId: (process.env.GOOGLE_CLIENT_ID ?? "").split("-")[0] });
  } catch (e) { erro(res, e); }
});

app.post("/api/drive/pasta-principal", exigirLogin, async (req, res) => {
  const id = String(req.body?.id ?? "");
  if (!/^[\w-]{10,}$/.test(id)) return void res.status(400).json({ erro: "ID de pasta inválido." });
  try { res.json(await validarPastaPrincipal((req as ReqUsuario).uid, id)); } catch (e) { erro(res, e); }
});

const upload = multer({ storage: multer.memoryStorage(), limits: { fileSize: TAMANHO_MAX, files: 1 } });

// Validação no servidor antes de qualquer envio (formato real, tamanho, integridade básica).
app.post("/api/documentos/validar", exigirLogin, upload.single("arquivo"), (req, res) => {
  if (!req.file) return void res.status(400).json({ erro: "Nenhum arquivo recebido." });
  const v = validar(req.file.buffer);
  v.ok ? res.json({ ok: true, mime: v.tipo.mime }) : res.status(400).json({ ok: false, erro: v.erro });
});

app.post("/api/documentos/enviar", exigirLogin, upload.single("arquivo"), async (req, res) => {
  if (!req.file) return void res.status(400).json({ erro: "Nenhum arquivo recebido." });
  try {
    const nomeOriginal = Buffer.from(req.file.originalname, "latin1").toString("utf8");
    res.json(await enviarAoDrive((req as ReqUsuario).uid, { buffer: req.file.buffer, nomeOriginal }, { nome: req.body?.nome }));
  } catch (e) { erro(res, e); }
});

app.use((e: any, _q: express.Request, res: express.Response, next: express.NextFunction) => {
  if (e?.code === "LIMIT_FILE_SIZE") return void res.status(413).json({ erro: "Arquivo maior que 25 MB." });
  next(e);
});

app.listen(Number(process.env.PORT ?? 8787), () => console.log("API Central de Documentos ativa"));
