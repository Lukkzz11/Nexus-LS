import { expect, test, type Page } from "@playwright/test";

const pdf = Buffer.from("%PDF-1.4\n1 0 obj<<>>endobj\n%%EOF\n");
const PASTAS = [
  { id: "raiz0000000", nome: "Documentos", caminho: "Documentos" },
  { id: "nf000000000", nome: "Notas Fiscais", caminho: "Documentos / Financeiro / Notas Fiscais" },
  { id: "bol0000000", nome: "Boletos", caminho: "Documentos / Financeiro / Boletos" },
];
const CATS = [{ id: "nota_fiscal", nome: "Nota fiscal" }, { id: "boleto", nome: "Boleto" }, { id: "outros", nome: "Outros" }];
const analise = {
  categoria: "nota_fiscal", categoriaNome: "Nota fiscal", confianca: 0.9, legivel: true, resumo: "",
  campos: { emissor: "ACME", pessoa: null, data: "2026-12-11", vencimento: null, valor: 50, numero: null, descricao: null },
  nomeSugerido: "NF_ACME_2026-12-11.pdf", semelhantes: [], pastaSugerida: { id: "nf000000000", caminho: PASTAS[1].caminho, motivo: "nome" },
};
async function mocks(page: Page, regras: Record<string, string> = {}) {
  await page.route("**/api/pastas", (r) => r.fulfill({ json: { pastas: PASTAS, regras } }));
  await page.route("**/api/documentos/categorias", (r) => r.fulfill({ json: CATS }));
}

test("conferência: prévia, troca de tipo recompõe nome e pasta, e envia ao destino escolhido", async ({ page }) => {
  await mocks(page);
  let corpo = "";
  await page.route("**/api/documentos/analisar", (r) => r.fulfill({ json: analise }));
  await page.route("**/api/documentos/reclassificar", (r) => r.fulfill({ json: { categoria: "boleto", categoriaNome: "Boleto", nomeSugerido: "Boleto_ACME.pdf", pastaSugerida: { id: "bol0000000", caminho: PASTAS[2].caminho, motivo: "nome" } } }));
  await page.route("**/api/documentos/enviar", async (r) => { corpo = r.request().postData() ?? ""; await r.fulfill({ json: { id: "1", status: "enviado", nome: "x", driveId: "d", link: "https://drive.google.com/x" } }); });
  await page.goto("/dev/fila");
  await page.getByTestId("entrada-arquivos").setInputFiles({ name: "scan.pdf", mimeType: "application/pdf", buffer: pdf });
  await page.getByRole("button", { name: "Conferir" }).click();
  const dlg = page.getByRole("dialog", { name: "Conferência do documento" });
  await expect(dlg.locator("iframe")).toBeVisible(); // prévia do PDF
  await expect(dlg).toContainText("scan.pdf"); await expect(dlg).toContainText("90%"); await expect(dlg).toContainText("ACME");
  await expect(dlg.getByLabel("Pasta de destino")).toHaveValue("nf000000000");
  await dlg.getByLabel("Tipo identificado").selectOption("boleto");
  await expect(dlg.getByLabel(/Nome sugerido/)).toHaveValue("Boleto_ACME.pdf");
  await expect(dlg.getByLabel("Pasta de destino")).toHaveValue("bol0000000");
  await page.screenshot({ path: "test-results/conferencia.png" });
  await dlg.getByLabel(/Nome sugerido/).fill("Boleto_ACME_dezembro.pdf");
  await dlg.getByRole("button", { name: "Confirmar e enviar" }).click();
  await expect(page.getByRole("link", { name: "Abrir no Drive" })).toBeVisible();
  expect(corpo).toContain("Boleto_ACME_dezembro.pdf"); expect(corpo).toContain("bol0000000"); expect(corpo).toContain('"categoria":"boleto"');
});

test("conferência: repetir análise e cancelar documento", async ({ page }) => {
  await mocks(page);
  let n = 0;
  await page.route("**/api/documentos/analisar", (r) => { n++; return r.fulfill({ json: analise }); });
  await page.goto("/dev/fila");
  await page.getByTestId("entrada-arquivos").setInputFiles({ name: "a.pdf", mimeType: "application/pdf", buffer: pdf });
  await page.getByRole("button", { name: "Conferir" }).click();
  await page.getByRole("button", { name: "Repetir análise" }).click();
  await expect.poll(() => n).toBe(2);
  await page.getByRole("button", { name: "Cancelar documento" }).click();
  await expect(page.getByText("a.pdf")).toHaveCount(0);
});

test("configurações: lista pastas, regra salva e criação só com confirmação", async ({ page }) => {
  await mocks(page);
  let regraEnviada = "", criou = "";
  await page.route("**/api/regras", async (r) => { regraEnviada = r.request().postData() ?? ""; await r.fulfill({ json: { regras: {} } }); });
  await page.route("**/api/pastas/criar", async (r) => { criou = r.request().postData() ?? ""; await r.fulfill({ json: { id: "novo0000000", nome: "Recibos", caminho: "Documentos / Recibos", jaExistia: false } }); });
  await page.goto("/dev/pastas");
  await expect(page.getByText("Documentos / Financeiro / Notas Fiscais").first()).toBeVisible();
  await page.getByLabel("Nota fiscal").selectOption("nf000000000");
  await expect.poll(() => regraEnviada).toContain('"nota_fiscal":"nf000000000"');
  const criar = page.getByRole("button", { name: "Criar pasta" });
  await page.getByLabel("Dentro de").selectOption("raiz0000000");
  await page.getByLabel("Nome da nova pasta").fill("Recibos");
  await expect(criar).toBeDisabled(); // falta confirmar
  await page.getByLabel(/Confirmo a criação/).check();
  await criar.click();
  await expect(page.getByText("Pasta criada: Documentos / Recibos")).toBeVisible();
  expect(criou).toContain('"paiId":"raiz0000000"');
});
