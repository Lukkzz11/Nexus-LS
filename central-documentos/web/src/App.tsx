import { Suspense, lazy } from "react";
import { Navigate, Outlet, Route, Routes } from "react-router-dom";
import { useAuth } from "./lib/auth";
import Shell from "./components/Shell";
import AvisoAtualizacao from "./components/AvisoAtualizacao";
import Login from "./pages/Login";
import Inicio from "./pages/Inicio";
import Historico from "./pages/Historico";
import Configuracoes from "./pages/Configuracoes";

const DevScanner = import.meta.env.DEV ? lazy(() => import("./pages/DevScanner")) : null;

const DevFila = import.meta.env.DEV ? lazy(() => import("./pages/DevFila")) : null;

const DevPastas = import.meta.env.DEV ? lazy(() => import("./pages/DevPastas")) : null;

const DevHistorico = import.meta.env.DEV ? lazy(() => import("./pages/DevHistorico")) : null;

function Protegida() {
  const { user, carregando } = useAuth();
  if (carregando) return <div className="tela-carregando">Carregando…</div>;
  if (!user) return <Navigate to="/entrar" replace />;
  return <Shell><Outlet /></Shell>;
}

export default function App() {
  const { user, carregando } = useAuth();
  return (
    <>
    <AvisoAtualizacao />
    <Routes>
      <Route path="/entrar" element={!carregando && user ? <Navigate to="/" replace /> : <Login />} />
      {DevScanner && <Route path="/dev/scanner" element={<Suspense fallback={null}><DevScanner /></Suspense>} />}
      {DevFila && <Route path="/dev/fila" element={<Suspense fallback={null}><DevFila /></Suspense>} />}
      {DevPastas && <Route path="/dev/pastas" element={<Suspense fallback={null}><DevPastas /></Suspense>} />}
      {DevHistorico && <Route path="/dev/historico" element={<Suspense fallback={null}><DevHistorico /></Suspense>} />}
      <Route element={<Protegida />}>
        <Route path="/" element={<Inicio />} />
        <Route path="/historico" element={<Historico />} />
        <Route path="/configuracoes" element={<Configuracoes />} />
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
    </>
  );
}
