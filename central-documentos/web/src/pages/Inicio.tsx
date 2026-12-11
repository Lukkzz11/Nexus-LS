import { useRef, useState } from "react";
import { Link } from "react-router-dom";
import Scanner from "../components/Scanner";
import { useDrive } from "../lib/useDrive";
import EnviarArquivos, { type FilaRef } from "../components/EnviarArquivos";

export default function Inicio() {
  const { status } = useDrive();
  const [escaneando, setEscaneando] = useState(false);
  const fila = useRef<FilaRef>(null);
  const pronto = !!status?.conectado && !!status.pastaPrincipal;
  const driveTxt = !status ? "…" : !status.conectado ? "Desconectado" : status.pastaPrincipal ? "Conectado" : "Sem pasta";
  return (
    <section>
      <h1>Enviar documento</h1>
      {status && !pronto && <p className="aviso">Antes de enviar, <Link to="/configuracoes">conecte o Google Drive e escolha a pasta principal</Link>.</p>}
      <div className="acoes">
        <button className="btn-grande" onClick={() => setEscaneando(true)}>Fotografar documento</button>
      </div>
      <EnviarArquivos ref={fila} podeEnviar={pronto} />
      {escaneando && <Scanner aoFechar={() => setEscaneando(false)} aoConcluir={(pdf, originais) => { setEscaneando(false); void fila.current?.adicionar([pdf], originais); }} />}
      <div className="indicadores">
        <div><b>{driveTxt}</b><span>Google Drive</span></div>
        <div><b>0</b><span>Enviados</span></div>
        <div><b>0</b><span>Aguardando</span></div>
        <div><b>0</b><span>Com erro</span></div>
      </div>
      <p className="suave">A análise por IA e a escolha de pasta entram nas próximas etapas.</p>
    </section>
  );
}
