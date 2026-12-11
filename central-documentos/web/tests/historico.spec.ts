import { expect, test } from "@playwright/test";
import { createHash } from "node:crypto";

const pdf = Buffer.from("%PDF-1.4\n1 0 obj<<>>endobj\n%%EOF\n");
const outro = Buffer.from("%PDF-1.4\n2 0 obj<<>>endobj\n%%EOF\n");
const hash = createHash("sha256").update(pdf).digest("hex");
const itens = [
  { id: "u_1", nomeFinal: "NF_ACME_2026-12-01.pdf", categoria: "nota_fiscal", status: "enviado", enviadoEm: "2026-12-01T13:00:00Z", usuarioEmail: "lucas@x.com", pastaCaminho: "Documentos / Notas Fiscais", link: "https://drive.google.com/file/d/1/view" },
  { id: "u_2", nomeFinal: "Boleto_Agua.pdf", categoria: "boleto", status: "erro", erro: "Não foi possível enviar: cota do Drive", tentativas: 2, hash, pastaId: "bol0000000", emissor: "Águas", criadoEm: "2026-12-10T11:00:00Z" },
];
const resumo = { enviados: 1, erros: 1, total: 2 };

test("lista com status, usuário e pasta; filtros viram parâmetros da busca", async ({ page }) => {
  const urls: string[] = [];
  await page.route("**/api/documentos/categorias", (r) => r.fulfill({ json: [{ id: "nota_fiscal", nome: "Nota fiscal" }, { id: "boleto", nome: "Boleto" }] }));
  await page.route("**/api/pastas", (r) => r.fulfill({ json: { pastas: [], regras: {} } }));
  await page.route("**/api/historico**", (r) => { urls.push(r.request().url()); r.fulfill({ json: { itens, resumo } }); });
  await page.goto("/dev/historico");
  await expect(page.getByText("NF_ACME_2026-12-01.pdf")).toBeVisible();
  await expect(page.getByText("lucas@x.com")).toBeVisible();
  await expect(page.getByText("Documentos / Notas Fiscais")).toBeVisible();
  await expect(page.getByRole("link", { name: "Abrir no Google Drive" })).toHaveAttribute("href", /drive\.google\.com/);
  await expect(page.getByText("cota do Drive")).toBeVisible();
  await page.getByLabel("Buscar").fill("agua");
  await page.getByLabel("Status").selectOption("erro");
  await page.getByLabel("Categoria").selectOption("boleto");
  await page.getByLabel("De").fill("2026-12-01");
  await expect.poll(() => urls.at(-1) ?? "").toMatch(/q=agua/);
  const u = new URL(urls.at(-1)!);
  expect(u.searchParams.get("status")).toBe("erro"); expect(u.searchParams.get("categoria")).toBe("boleto"); expect(u.searchParams.get("de")).toBe("2026-12-01");
  await page.screenshot({ path: "test-results/historico.png" });
});

test("reenvio: arquivo diferente é recusado; o mesmo arquivo é reenviado ao mesmo destino", async ({ page }) => {
  await page.route("**/api/documentos/categorias", (r) => r.fulfill({ json: [] }));
  await page.route("**/api/pastas", (r) => r.fulfill({ json: { pastas: [], regras: {} } }));
  await page.route("**/api/historico**", (r) => r.fulfill({ json: { itens, resumo } }));
  let enviados = 0, corpo = "";
  await page.route("**/api/documentos/enviar", async (r) => { enviados++; corpo = r.request().postData() ?? ""; await r.fulfill({ json: { id: "u_2", status: "enviado", nome: "Boleto_Agua.pdf", driveId: "d", link: "https://drive.google.com/x" } }); });
  await page.goto("/dev/historico");
  const chooser = () => page.waitForEvent("filechooser");
  let c = chooser(); await page.getByRole("button", { name: "Tentar de novo" }).click();
  await (await c).setFiles({ name: "outro.pdf", mimeType: "application/pdf", buffer: outro });
  await expect(page.getByText("Este não é o mesmo arquivo")).toBeVisible();
  expect(enviados).toBe(0);
  c = chooser(); await page.getByRole("button", { name: "Tentar de novo" }).click();
  await (await c).setFiles({ name: "boleto.pdf", mimeType: "application/pdf", buffer: pdf });
  await expect(page.getByText("Enviado: Boleto_Agua.pdf")).toBeVisible();
  expect(enviados).toBe(1); expect(corpo).toContain("bol0000000"); expect(corpo).toContain("Boleto_Agua.pdf");
});

test("estado vazio e erro do servidor aparecem de forma clara", async ({ page }) => {
  await page.route("**/api/documentos/categorias", (r) => r.fulfill({ json: [] }));
  await page.route("**/api/pastas", (r) => r.fulfill({ json: { pastas: [], regras: {} } }));
  await page.route("**/api/historico**", (r) => r.fulfill({ json: { itens: [], resumo: { enviados: 0, erros: 0, total: 0 } } }));
  await page.goto("/dev/historico");
  await expect(page.getByText("Nenhum documento encontrado.")).toBeVisible();
  await page.unroute("**/api/historico**");
  await page.route("**/api/historico**", (r) => r.fulfill({ status: 500, json: { erro: "Erro interno." } }));
  await page.getByLabel("Buscar").fill("x");
  await expect(page.getByRole("alert")).toContainText("Erro interno.");
});
