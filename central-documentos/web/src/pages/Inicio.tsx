import { Link } from "react-router-dom";
import { useDrive } from "../lib/useDrive";
import EnviarArquivos from "../components/EnviarArquivos";

export default function Inicio() {
  const { status } = useDrive();
  const pronto = !!status?.conectado && !!status.pastaPrincipal;
  const driveTxt = !status ? "…" : !status.conectado ? "Desconectado" : status.pastaPrincipal ? "Conectado" : "Sem pasta";
  return (
    <section>
      <h1>Enviar documento</h1>
      {status && !pronto && <p className="aviso">Antes de enviar, <Link to="/configuracoes">conecte o Google Drive e escolha a pasta principal</Link>.</p>}
      <div className="acoes">
        <button className="btn-grande" disabled>Fotografar documento</button>
      </div>
      <EnviarArquivos podeEnviar={pronto} />
      <div className="indicadores">
        <div><b>{driveTxt}</b><span>Google Drive</span></div>
        <div><b>0</b><span>Enviados</span></div>
        <div><b>0</b><span>Aguardando</span></div>
        <div><b>0</b><span>Com erro</span></div>
      </div>
      <p className="suave">Envio, câmera e IA entram nas próximas etapas.</p>
    </section>
  );
}
