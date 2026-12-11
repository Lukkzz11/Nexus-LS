import { expect, test } from "@playwright/test";

// Desenha uma "foto" de folha inclinada sobre fundo escuro, como se fosse tirada de lado.
async function fotoDeFolha(page: import("@playwright/test").Page) {
  const b64 = await page.evaluate(() => {
    const c = document.createElement("canvas"); c.width = 1200; c.height = 900;
    const x = c.getContext("2d")!;
    x.fillStyle = "#2b2f33"; x.fillRect(0, 0, 1200, 900);
    x.fillStyle = "#e9e6dc"; x.beginPath(); x.moveTo(260, 120); x.lineTo(960, 170); x.lineTo(920, 800); x.lineTo(200, 740); x.closePath(); x.fill();
    x.fillStyle = "#222"; x.font = "28px sans-serif"; for (let i = 0; i < 9; i++) x.fillText("NOTA FISCAL linha " + i, 330, 260 + i * 55);
    return c.toDataURL("image/jpeg", 0.92).split(",")[1];
  });
  return Buffer.from(b64, "base64");
}

test("câmera: fotografa, revisa e gera PDF", async ({ page }) => {
  await page.goto("/dev/scanner");
  await page.click("#abrir");
  const obturador = page.getByRole("button", { name: "Fotografar" });
  await expect(obturador).toBeEnabled({ timeout: 15000 });
  await obturador.click();
  await expect(page.getByRole("button", { name: /Criar PDF \(1\)/ })).toBeVisible({ timeout: 15000 });
  await expect(page.locator(".sc-previa img")).toBeVisible({ timeout: 15000 });
  // segunda página pela câmera
  await page.getByRole("button", { name: /Adicionar/ }).click();
  await expect(obturador).toBeEnabled({ timeout: 15000 });
  await obturador.click();
  await expect(page.getByRole("button", { name: /Criar PDF \(2\)/ })).toBeVisible({ timeout: 15000 });
  await page.getByRole("button", { name: /Criar PDF/ }).click();
  await expect(page.locator("#resultado")).not.toBeEmpty({ timeout: 20000 });
  const r = JSON.parse((await page.locator("#resultado").textContent()) || "{}");
  expect(r.inicio).toBe("%PDF-1.4"); expect(r.fim).toBe("%%EOF"); expect(r.paginas).toBe("2"); expect(r.originais).toBe(2);
  expect(r.nome).toMatch(/^Documento_\d{4}-\d{2}-\d{2}_\d{6}\.pdf$/);
});

test("foto do aparelho: recorta a folha, troca modo, gira e remove página", async ({ page }) => {
  await page.goto("/dev/scanner");
  await page.click("#abrir");
  const foto = await fotoDeFolha(page);
  await page.getByTestId("entrada-camera").setInputFiles([
    { name: "a.jpg", mimeType: "image/jpeg", buffer: foto }, { name: "b.jpg", mimeType: "image/jpeg", buffer: foto },
  ]);
  await expect(page.getByRole("button", { name: /Criar PDF \(2\)/ })).toBeVisible({ timeout: 15000 });
  const recorte = page.getByLabel(/Recortar e endireitar/);
  await expect(recorte).toBeChecked(); await expect(recorte).toBeEnabled(); // folha encontrada
  const antes = await page.locator(".sc-previa img").getAttribute("src");
  await page.getByRole("button", { name: "P&B" }).click();
  await expect.poll(() => page.locator(".sc-previa img").getAttribute("src")).not.toBe(antes);
  await page.getByRole("button", { name: /Girar ⟳/ }).click();
  const dim = await page.locator(".sc-previa img").evaluate((i: HTMLImageElement) => [i.naturalWidth, i.naturalHeight]);
  expect(dim[1]).toBeGreaterThan(0);
  await page.getByRole("button", { name: "Remover página" }).click();
  await expect(page.getByRole("button", { name: /Criar PDF \(1\)/ })).toBeVisible();
  await page.screenshot({ path: "test-results/scanner-revisao.png" });
  await page.getByRole("button", { name: /Criar PDF/ }).click();
  await expect(page.locator("#resultado")).not.toBeEmpty({ timeout: 20000 });
  const r = JSON.parse((await page.locator("#resultado").textContent()) || "{}");
  expect(r.paginas).toBe("1");
});

test("rotas internas exigem login", async ({ page }) => {
  await page.goto("/configuracoes");
  await expect(page).toHaveURL(/\/entrar$/);
  await expect(page.getByRole("heading", { name: "Entrar" })).toBeVisible();
});
