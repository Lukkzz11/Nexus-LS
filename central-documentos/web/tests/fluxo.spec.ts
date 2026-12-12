import { expect, test, type Page } from "@playwright/test";

// Fluxo completo com a API simulada: arquivo -> IA -> conferência -> envio -> aparece no histórico.
const CATS = [{ id: "nota_fiscal", nome: "Nota fiscal" }, { id: "outros", nome: "Outros" }];
const analise = {
  categoria: "nota_fiscal", categoriaNome: "Nota fiscal", confianca: 0.91, legivel: true, resumo: "",
  campos: { emissor: "ACME Ltda", pessoa: null, data: "2026-12-11", vencimento: null, valor: 120.5, numero: null, descricao: null },
  nomeSugerido: "NF_ACME_Ltda_2026-12-11.pdf", semelhantes: [], pastaSugerida: { id: "nf000000000", caminho: "Documentos / Notas Fiscais", motivo: "nome" },
};
async function api(page: Page) {
  const enviados: { nome: string; pasta: string; temPdf: boolean }[] = [];
  await page.route("**/api/documentos/categorias", (r) => r.fulfill({ json: CATS }));
  await page.route("**/api/pastas", (r) => r.fulfill({ json: { pastas: [{ id: "nf000000000", nome: "Notas Fiscais", caminho: "Documentos / Notas Fiscais" }], regras: {} } }));
  await page.route("**/api/documentos/analisar", (r) => r.fulfill({ json: analise }));
  await page.route("**/api/documentos/enviar", async (r) => {
    const corpo = r.request().postDataBuffer()?.toString("latin1") ?? "";
    enviados.push({ nome: /name="nome"\r\n\r\n([^\r]+)/.exec(corpo)?.[1] ?? "", pasta: /name="pastaId"\r\n\r\n([^\r]+)/.exec(corpo)?.[1] ?? "", temPdf: corpo.includes("%PDF-1.4") });
    await r.fulfill({ json: { id: "u_1", status: "enviado", nome: enviados.at(-1)!.nome, driveId: "d1", link: "https://drive.google.com/file/d/d1/view" } });
  });
  await page.route("**/api/historico**", (r) => r.fulfill({ json: {
    itens: enviados.map((e, i) => ({ id: `u_${i}`, nomeFinal: e.nome, categoria: "nota_fiscal", status: "enviado", enviadoEm: new Date().toISOString(), pastaCaminho: "Documentos / Notas Fiscais", usuarioEmail: "teste@x.com", link: "https://drive.google.com/file/d/d1/view" })),
    resumo: { enviados: enviados.length, erros: 0, total: enviados.length } } }));
  return enviados;
}

test("fluxo completo: arquivo -> IA -> conferência -> Drive -> histórico (câmera e PDF: scanner.spec)", async ({ page }) => {
  const enviados = await api(page);
  await page.goto("/dev/fila");
  const pdf = Buffer.from("%PDF-1.4\n1 0 obj<<>>endobj\n%%EOF\n");
  await page.getByTestId("entrada-arquivos").setInputFiles({ name: "scan.pdf", mimeType: "application/pdf", buffer: pdf });
  await page.getByRole("button", { name: "Conferir" }).click();
  const dlg = page.getByRole("dialog", { name: "Conferência do documento" });
  await expect(dlg.getByLabel(/Nome sugerido/)).toHaveValue("NF_ACME_Ltda_2026-12-11.pdf");
  await dlg.getByRole("button", { name: "Confirmar e enviar" }).click();
  await expect(page.getByRole("link", { name: "Abrir no Drive" })).toBeVisible();
  expect(enviados).toEqual([{ nome: "NF_ACME_Ltda_2026-12-11.pdf", pasta: "nf000000000", temPdf: true }]);
  await page.goto("/dev/historico");
  await expect(page.getByText("NF_ACME_Ltda_2026-12-11.pdf")).toBeVisible();
  await expect(page.getByText("Documentos / Notas Fiscais")).toBeVisible();
});

test("nada é enviado sem confirmação", async ({ page }) => {
  const enviados = await api(page);
  await page.goto("/dev/fila");
  await page.getByTestId("entrada-arquivos").setInputFiles({ name: "scan.pdf", mimeType: "application/pdf", buffer: Buffer.from("%PDF-1.4\n%%EOF\n") });
  await page.getByRole("button", { name: "Conferir" }).click();
  await page.getByRole("button", { name: "Fechar" }).click();
  await page.waitForTimeout(400);
  expect(enviados).toHaveLength(0);
});

for (const [nome, w, h] of [["mobile", 390, 780], ["desktop", 1280, 800]] as const) {
  test(`visual ${nome}: fila, histórico e configurações sem estouro horizontal`, async ({ page }) => {
    await page.setViewportSize({ width: w, height: h });
    const enviados = await api(page);
    for (const rota of ["/dev/fila", "/dev/historico", "/dev/pastas"]) {
      await page.goto(rota);
      await page.waitForTimeout(500);
      const estouro = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
      expect(estouro, `${rota} em ${nome}`).toBeLessThanOrEqual(1);
      await page.screenshot({ path: `test-results/visual-${nome}-${rota.split("/").pop()}.png`, fullPage: true });
    }
    void enviados;
  });
}
