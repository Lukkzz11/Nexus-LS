// Service worker: guarda só o "casco" do app para abrir offline. NUNCA guarda /api nem documentos.
const VERSAO = "cd-v1";
const CASCO = ["/", "/manifest.webmanifest", "/icone-192.png"];
self.addEventListener("install", (e) => { e.waitUntil(caches.open(VERSAO).then((c) => c.addAll(CASCO)).then(() => self.skipWaiting())); });
self.addEventListener("activate", (e) => { e.waitUntil(caches.keys().then((ks) => Promise.all(ks.filter((k) => k !== VERSAO).map((k) => caches.delete(k)))).then(() => self.clients.claim())); });
self.addEventListener("fetch", (e) => {
  const req = e.request, url = new URL(req.url);
  if (req.method !== "GET" || url.origin !== location.origin || url.pathname.startsWith("/api")) return; // API, Google e Firebase passam direto
  if (req.mode === "navigate") { // páginas: rede primeiro, casco offline se cair
    e.respondWith(fetch(req).catch(() => caches.match("/")));
    return;
  }
  e.respondWith(caches.match(req).then((hit) => hit || fetch(req).then((res) => { if (res.ok && url.pathname.startsWith("/assets/")) { const c = res.clone(); caches.open(VERSAO).then((x) => x.put(req, c)); } return res; })));
});
