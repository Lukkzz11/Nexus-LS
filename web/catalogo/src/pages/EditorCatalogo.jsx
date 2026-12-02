import { useEffect, useMemo, useState } from "react";
import toast from "react-hot-toast";
import { Check, Copy, LayoutGrid, Loader2, Package, Settings, Store } from "lucide-react";
import VitrineEditor from "../components/catalog/VitrineEditor";
import MercadoriasCatalogo from "../components/catalog/MercadoriasCatalogo";
import AjustesCatalogo from "../components/catalog/AjustesCatalogo";
import { carregarTudo } from "../services/catalogService";
import { montarLinkCatalogo } from "../services/vitrineConfig";
import { cn } from "../utils/cn";

const ABAS = [
  { id: "editor", rotulo: "Editor visual", Icone: LayoutGrid },
  { id: "mercadorias", rotulo: "Produtos", Icone: Package },
  { id: "ajustes", rotulo: "Ajustes", Icone: Settings }
];

// Tela principal do Nexus Catálogo: barra superior limpa (estilo estúdio claro) com 3 abas:
// Editor visual | Produtos | Ajustes (link/domínio, WhatsApp e regras).
export default function EditorCatalogo() {
  const [dados, setDados] = useState(null);
  const [erro, setErro] = useState("");
  const [aba, setAba] = useState("editor");
  const [editorVisitado, setEditorVisitado] = useState(true);
  const [painelPedido, setPainelPedido] = useState(null);
  const [copiado, setCopiado] = useState(false);

  useEffect(() => {
    carregarTudo(true).then(setDados).catch((e) => setErro(e?.message || "Não foi possível carregar o catálogo."));
    const aoMudar = (e) => setDados((d) => (d ? { ...d, produtos: e.detail } : d));
    window.addEventListener("nexus:produtos", aoMudar);
    return () => window.removeEventListener("nexus:produtos", aoMudar);
  }, []);

  const produtos = useMemo(() => dados?.produtos ?? [], [dados]);
  const categorias = useMemo(() => [...new Set(produtos.map((p) => p.categoria).filter(Boolean))], [produtos]);
  const linkPublico = useMemo(() => montarLinkCatalogo(dados?.vitrine?.loja), [dados]);

  const irParaEditor = (painel) => {
    setAba("editor");
    setEditorVisitado(true);
    if (painel) setPainelPedido({ id: painel, n: (painelPedido?.n ?? 0) + 1 });
  };

  const copiarLinkTopo = async () => {
    if (!linkPublico) {
      setAba("ajustes");
      return;
    }
    try {
      await navigator.clipboard.writeText(linkPublico);
      setCopiado(true);
      toast.success("Link do catálogo copiado.");
      setTimeout(() => setCopiado(false), 1800);
    } catch {
      toast.error("Não foi possível copiar o link.");
    }
  };

  if (erro) {
    return (
      <div className="grid min-h-screen place-items-center bg-[#f8fafc] p-6">
        <div className="max-w-md rounded-xl border border-red-200 bg-white p-5 text-sm text-red-700 shadow-xs">
          {erro}
        </div>
      </div>
    );
  }

  if (!dados) {
    return (
      <div className="grid min-h-screen place-items-center bg-[#f8fafc] text-zinc-500">
        <div className="flex items-center gap-2.5 text-sm font-medium">
          <Loader2 className="h-4 w-4 animate-spin text-teal-600" />
          Carregando catálogo...
        </div>
      </div>
    );
  }

  const nomeLoja = dados.vitrine?.loja?.nome || dados.empresa?.nome || "Minha loja";

  return (
    <div className="min-h-screen w-full bg-[#f8fafc] text-zinc-900">
      {/* BARRA SUPERIOR LIMPA (56px) */}
      <header className="sticky top-0 z-20 border-b border-zinc-200 bg-white/95 backdrop-blur-xs">
        <div className="mx-auto flex h-14 max-w-[1600px] items-center justify-between gap-4 px-5">
          {/* Marca e loja */}
          <div className="flex min-w-0 items-center gap-3">
            <div className="grid h-8 w-8 shrink-0 place-items-center rounded-lg bg-zinc-900 text-white">
              <Store className="h-4 w-4" />
            </div>
            <div className="min-w-0 leading-tight">
              <h1 className="truncate text-sm font-semibold tracking-tight text-zinc-900">Nexus Catálogo</h1>
              <p className="truncate text-[11px] text-zinc-500">{nomeLoja}</p>
            </div>
          </div>

          {/* Navegação principal (3 abas limpas) */}
          <nav className="flex h-full items-center gap-1" role="tablist" aria-label="Seções do catálogo">
            {ABAS.map(({ id, rotulo, Icone }) => {
              const ativa = aba === id;
              return (
                <button
                  key={id}
                  type="button"
                  role="tab"
                  aria-selected={ativa}
                  onClick={() => (id === "editor" ? irParaEditor() : setAba(id))}
                  className={cn(
                    "relative flex h-full cursor-pointer items-center gap-2 px-3.5 text-sm font-medium transition-colors",
                    ativa ? "text-zinc-950" : "text-zinc-500 hover:text-zinc-800"
                  )}
                >
                  <Icone className={cn("h-4 w-4", ativa ? "text-teal-600" : "text-zinc-400")} />
                  <span>{rotulo}</span>
                  {ativa && <span className="absolute inset-x-2 bottom-0 h-0.5 rounded-full bg-teal-600" />}
                </button>
              );
            })}
          </nav>

          {/* Ação rápida de link/domínio */}
          <div className="flex items-center gap-2">
            <button
              type="button"
              onClick={copiarLinkTopo}
              title={linkPublico ? `Copiar ${linkPublico}` : "Configurar link ou domínio em Ajustes"}
              className="hidden cursor-pointer items-center gap-1.5 rounded-lg border border-zinc-200 bg-zinc-50 px-3 py-1.5 text-xs font-medium text-zinc-700 transition hover:border-zinc-300 hover:bg-zinc-100 sm:inline-flex"
            >
              {copiado ? (
                <Check className="h-3.5 w-3.5 text-emerald-600" />
              ) : (
                <Copy className="h-3.5 w-3.5 text-zinc-400" />
              )}
              <span className="max-w-[200px] truncate">
                {linkPublico ? linkPublico.replace(/^https?:\/\//i, "") : "Configurar domínio"}
              </span>
            </button>
          </div>
        </div>
      </header>

      {/* CONTEÚDO */}
      <main className="mx-auto max-w-[1600px] p-5">
        {/* O editor continua montado ao trocar de aba para não perder rascunho não publicado */}
        {(aba === "editor" || editorVisitado) && (
          <div hidden={aba !== "editor"}>
            <VitrineEditor
              tenantId="local"
              vitrineSalva={dados.vitrine}
              produtos={produtos}
              categorias={categorias}
              empresa={dados.empresa}
              painelPedido={painelPedido}
              aoSalvar={(vitrine) => setDados((d) => (d ? { ...d, vitrine } : d))}
            />
          </div>
        )}

        {aba === "mercadorias" && (
          <MercadoriasCatalogo
            produtos={produtos}
            vitrine={dados.vitrine}
            empresa={dados.empresa}
            aoEditarLoja={() => setAba("ajustes")}
          />
        )}

        {aba === "ajustes" && (
          <AjustesCatalogo
            vitrineSalva={dados.vitrine}
            empresa={dados.empresa}
            aoSalvar={(vitrine) => setDados((d) => (d ? { ...d, vitrine } : d))}
            aoEditarAparencia={() => irParaEditor("loja")}
          />
        )}
      </main>
    </div>
  );
}
