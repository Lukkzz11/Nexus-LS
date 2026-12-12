import { expect, test } from "@playwright/test";

test("PWA: manifest válido e ícones acessíveis", async ({ page, request }) => {
  await page.goto("/entrar");
  await expect(page.locator('link[rel="manifest"]')).toHaveAttribute("href", "/manifest.webmanifest");
  const m = await (await request.get("/manifest.webmanifest")).json();
  expect(m.display).toBe("standalone"); expect(m.start_url).toBe("/"); expect(m.lang).toBe("pt-BR");
  const tamanhos = m.icons.map((i: { sizes: string }) => i.sizes);
  expect(tamanhos).toContain("192x192"); expect(tamanhos).toContain("512x512");
  expect(m.icons.some((i: { purpose: string }) => i.purpose === "maskable")).toBe(true);
  for (const i of m.icons) {
    const r = await request.get(i.src);
    expect(r.ok()).toBe(true); expect(r.headers()["content-type"]).toContain("image/png");
  }
});

test("service worker nunca guarda /api nem documentos", async ({ request }) => {
  const sw = await (await request.get("/sw.js")).text();
  expect(sw).toContain('startsWith("/api")');
  expect(sw).not.toMatch(/put\(.*api/);
});
