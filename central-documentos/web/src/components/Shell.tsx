import type { ReactNode } from "react";
import { NavLink } from "react-router-dom";
import { useAuth } from "../lib/auth";

export default function Shell({ children }: { children: ReactNode }) {
  const { user, sair } = useAuth();
  return (
    <div className="shell">
      <header className="topo">
        <div className="marca"><span className="marca-ponto" />Central de Documentos</div>
        <nav className="menu">
          <NavLink to="/" end>Enviar</NavLink>
          <NavLink to="/historico">Histórico</NavLink>
          <NavLink to="/configuracoes">Configurações</NavLink>
        </nav>
        <div className="usuario">
          <span title={user?.email ?? ""}>{user?.displayName || user?.email}</span>
          <button className="btn-texto" onClick={() => void sair()}>Sair</button>
        </div>
      </header>
      <main className="conteudo">{children}</main>
    </div>
  );
}
