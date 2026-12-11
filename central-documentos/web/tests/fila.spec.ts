import { expect, test } from "@playwright/test";

const pdf = Buffer.from("%PDF-1.4\n1 0 obj<<>>endobj\n%%EOF\n");
const analise = {
  categoria: "nota_fiscal", categoriaNome: "Nota fiscal", confianca: 0.93, legivel: true, resumo: "NF de teste",
  campos: { emissor: "ACME Ltda", pessoa: null, data: "2026-12-11", vencimento: null, valor: 1234.56, numero: "987", descricao: null },
  nomeSugerido: "NF_ACME-Ltda_2026-12-11.pdf", semelhantes: [{ id: "x", nome: "NF_ACME-Ltda_2026-12-11.pdf", link: "https://drive.google.com/file/d/abc/view" }], provedor: "teste",
};

test("mostra tipo, dados e nome sugerido; envia com o nome editado e os metadados", async ({ page }) => {
  let enviado = "";
  await page.route("**/api/documentos/analisar", (r) => r.fulfill({ json: analise }));
  await page.route("**/api/documentos/enviar", async (r) => { enviado = r.request().postData() ?? ""; await r.fulfill({ json: { id: "1", status: "enviado", nome: "x.pdf", driveId: "d", link: "https://drive.google.com/file/d/novo/view" } }); });
  await page.goto("/dev/fila");
  await page.getByTestId("entrada-arquivos").setInputFiles({ name: "IMG_2034.pdf", mimeType: "application/pdf", buffer: pdf });
  await expect(page.locator(".ia-tipo")).toContainText("Nota fiscal");
  await expect(page.locator(".ia-tipo")).toContainText("93%");
  await expect(page.locator(".ia-dados").first()).toContainText("ACME Ltda");
  await expect(page.locator(".ia-dados").first()).toContainText("11/12/2026");
  await expect(page.locator(".ia-dados").first()).toContainText("R$");
  await expect(page.locator(".aviso-mini")).toContainText("Parece já enviado");
  const nome = page.getByLabel("Nome do arquivo");
  await expect(nome).toHaveValue("NF_ACME-Ltda_2026-12-11.pdf");
  await nome.fill("NF_ACME_corrigida.pdf");
  await page.screenshot({ path: "test-results/fila-ia.png" });
  await page.getByRole("button", { name: /Confirmar e enviar/ }).click();
  await expect(page.getByRole("link", { name: "Abrir no Drive" })).toBeVisible();
  expect(enviado).toContain("NF_ACME_corrigida.pdf");
  expect(enviado).toContain('"categoria":"nota_fiscal"');
  expect(enviado).toContain('"valor":1234.56');
});

test("IA não configurada: avisa e permite enviar com o nome original", async ({ page }) => {
  await page.route("**/api/documentos/analisar", (r) => r.fulfill({ status: 503, json: { codigo: "IA_NAO_CONFIGURADA", erro: "x" } }));
  await page.route("**/api/documentos/enviar", (r) => r.fulfill({ json: { id: "1", status: "enviado", nome: "a.pdf", driveId: "d", link: "https://drive.google.com/x" } }));
  await page.goto("/dev/fila");
  await page.getByTestId("entrada-arquivos").setInputFiles({ name: "a.pdf", mimeType: "application/pdf", buffer: pdf });
  await expect(page.getByText("Análise por IA indisponível")).toBeVisible();
  await page.getByRole("button", { name: /Confirmar e enviar/ }).click();
  await expect(page.getByRole("link", { name: "Abrir no Drive" })).toBeVisible();
});

test("confiança baixa pede conferência e falha de envio permite tentar de novo", async ({ page }) => {
  await page.route("**/api/documentos/analisar", (r) => r.fulfill({ json: { ...analise, confianca: 0.3, semelhantes: [] } }));
  let n = 0;
  await page.route("**/api/documentos/enviar", (r) => (++n === 1 ? r.fulfill({ status: 502, json: { erro: "Não foi possível enviar: instável" } }) : r.fulfill({ json: { id: "1", status: "enviado", nome: "a.pdf", driveId: "d", link: "https://drive.google.com/x" } })));
  await page.goto("/dev/fila");
  await page.getByTestId("entrada-arquivos").setInputFiles({ name: "b.pdf", mimeType: "application/pdf", buffer: pdf });
  await expect(page.getByText("Confiança baixa")).toBeVisible();
  await page.getByRole("button", { name: /Confirmar e enviar/ }).click();
  await expect(page.getByText("instável")).toBeVisible();
  await page.getByRole("button", { name: "Tentar de novo" }).click();
  await expect(page.getByRole("link", { name: "Abrir no Drive" })).toBeVisible();
  expect(n).toBe(2);
});
