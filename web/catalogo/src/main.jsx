import { Component, StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { HashRouter, Route, Routes } from "react-router-dom";
import { Toaster } from "react-hot-toast";
import "./index.css";
import EditorCatalogo from "./pages/EditorCatalogo";
import CatalogoPublico from "./pages/CatalogoPublico";
import ProdutoPublico from "./pages/ProdutoPublico";

class LimiteDeErro extends Component {
  constructor(props) {
    super(props);
    this.state = { erro: null };
  }
  static getDerivedStateFromError(erro) {
    return { erro };
  }
  render() {
    if (this.state.erro) {
      return (
        <div className="min-h-screen bg-[#f8fafc] p-8 text-zinc-900">
          <div className="mx-auto max-w-xl rounded-xl border border-red-200 bg-white p-6 shadow-xs">
            <h1 className="text-base font-semibold text-red-700">Erro ao abrir o Nexus Catálogo</h1>
            <pre className="mt-3 overflow-auto rounded-lg bg-zinc-50 p-3 text-xs text-zinc-700">
              {String(this.state.erro?.stack || this.state.erro?.message || this.state.erro)}
            </pre>
          </div>
        </div>
      );
    }
    return this.props.children;
  }
}

window.addEventListener("error", (e) => {
  const root = document.getElementById("root");
  if (root && !root.innerText.trim()) {
    root.innerHTML = `<pre style="padding:24px;font:13px monospace;color:#991b1b;background:#fff">${e.message || e.error}</pre>`;
  }
});

// HashRouter: o WebView2 serve os arquivos de um endereço virtual, sem servidor para reescrever rotas.
// "/" = editor; "/catalogo/..." = o catálogo (usado dentro do editor como pré-visualização).
createRoot(document.getElementById("root")).render(
  <StrictMode>
    <LimiteDeErro>
      <HashRouter>
        <Toaster position="top-right" toastOptions={{ style: { background: "#18181b", color: "#fafafa", border: "1px solid #27272a" } }} />
        <Routes>
          <Route path="/" element={<EditorCatalogo />} />
          <Route path="/catalogo/:companyId" element={<CatalogoPublico />} />
          <Route path="/catalogo/:companyId/produto/:produtoId" element={<ProdutoPublico />} />
        </Routes>
      </HashRouter>
    </LimiteDeErro>
  </StrictMode>
);
