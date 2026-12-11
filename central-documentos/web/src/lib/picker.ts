// Google Picker: o usuário escolhe a pasta; com o escopo drive.file isso concede ao app acesso a ela.
declare global { interface Window { gapi?: any; google?: any } }

function carregarScript(src: string) {
  return new Promise<void>((ok, falha) => {
    if (document.querySelector(`script[src="${src}"]`)) return ok();
    const s = document.createElement("script");
    s.src = src; s.onload = () => ok(); s.onerror = () => falha(new Error("Falha ao carregar o Google Picker."));
    document.head.appendChild(s);
  });
}

export async function escolherPasta(p: { accessToken: string; apiKey: string; appId: string }): Promise<{ id: string; nome: string } | null> {
  await carregarScript("https://apis.google.com/js/api.js");
  await new Promise<void>((ok) => window.gapi.load("picker", () => ok()));
  const g = window.google.picker;
  return new Promise((resolve) => {
    const visao = new g.DocsView(g.ViewId.FOLDERS).setSelectFolderEnabled(true).setIncludeFolders(true).setMimeTypes("application/vnd.google-apps.folder");
    new g.PickerBuilder()
      .addView(visao).setOAuthToken(p.accessToken).setDeveloperKey(p.apiKey).setAppId(p.appId)
      .setTitle("Escolha a pasta principal")
      .setCallback((d: any) => {
        if (d.action === g.Action.PICKED) resolve({ id: d.docs[0].id, nome: d.docs[0].name });
        else if (d.action === g.Action.CANCEL) resolve(null);
      })
      .build().setVisible(true);
  });
}

/** Escolha de várias pastas de destino de uma vez (o app passa a enxergar cada uma delas). */
export async function escolherPastas(p: { accessToken: string; apiKey: string; appId: string }): Promise<{ id: string; nome: string }[]> {
  await carregarScript("https://apis.google.com/js/api.js");
  await new Promise<void>((ok) => window.gapi.load("picker", () => ok()));
  const g = window.google.picker;
  return new Promise((resolve) => {
    const visao = new g.DocsView(g.ViewId.FOLDERS).setSelectFolderEnabled(true).setIncludeFolders(true).setMimeTypes("application/vnd.google-apps.folder");
    new g.PickerBuilder()
      .addView(visao).enableFeature(g.Feature.MULTISELECT_ENABLED).setOAuthToken(p.accessToken).setDeveloperKey(p.apiKey).setAppId(p.appId)
      .setTitle("Escolha as pastas de destino")
      .setCallback((d: any) => {
        if (d.action === g.Action.PICKED) resolve(d.docs.map((x: any) => ({ id: x.id, nome: x.name })));
        else if (d.action === g.Action.CANCEL) resolve([]);
      })
      .build().setVisible(true);
  });
}
