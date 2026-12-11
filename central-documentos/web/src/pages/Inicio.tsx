import { useRef, useState } from "react";
import { Link } from "react-router-dom";
import Scanner from "../components/Scanner";
import { useDrive } from "../lib/useDrive";
import { useHistorico, dataHora } from "../lib/historico";
import EnviarArquivos, { type FilaRef } from "../components/EnviarArquivos";

export default function Inicio() {
  const { status } = useDrive();
  const { dados, recarregar } = useHistorico({ limite: 5 });
  const [escaneando, setEscaneando] = useState(false);
  const [aguardando, setAguardando] = useState(0);
  const fila = useRef<FilaRef>(null);
  const pronto = !!status?.conectado && !!status.pastaPrincipal;
  const driveTxt = !status ? "…" : !status.conectado ? "Desconectado" : status.pastaPrincipal ? "Conectado" : "Sem pasta";
  const recentes = (dados?.itens ?? []).filter((i) => i.status === "enviado");
  return (
    <section>
      <h1>Enviar documento</h1>
      {status && !pronto && <p className="aviso">Antes de enviar, <Link to="/configuracoes">conecte o Google Drive e escolha a pasta principal</Link>.</p>}
      <div className="acoes">
        <button className="btn-grande" onClick={() => setEscaneando(true)}>Fotografar documento</button>
      </div>
      <EnviarArquivos ref={fila} podeEnviar={pronto} aoMudar={() => void recarregar()} aoContar={setAguardando} />
      {escaneando && <Scanner aoFechar={() => setEscaneando(false)} aoConcluir={(pdf, originais) => { setEscaneando(false); void fila.current?.adicionar([pdf], originais); }} />}
      <div className="indicadores">
        <div><b>{driveTxt}</b><span>Google Drive</span></div>
        <div><b>{dados?.resumo.enviados ?? "—"}</b><span>Enviados</span></div>
        <div><b>{aguardando}</b><span>Aguardando confirmação</span></div>
        <div><b>{dados?.resumo.erros ?? "—"}</b><span>Com erro</span></div>
      </div>
      <h2>Últimos enviados</h2>
      {recentes.length === 0 ? <p className="suave">Nenhum documento enviado ainda.</p> : (
        <ul className="historico">{recentes.map((r) => (
          <li key={r.id} className="h-item"><div className="h-topo"><b>{r.nomeFinal}</b><span className="suave">{dataHora(r.enviadoEm)}</span></div>
            <div className="h-meta"><span>{r.pastaCaminho ?? "—"}</span>{r.link && <a href={r.link} target="_blank" rel="noreferrer">Abrir no Drive</a>}</div></li>
        ))}</ul>
      )}
      <p><Link to="/historico">Ver todo o histórico</Link></p>
    </section>
  );
}
