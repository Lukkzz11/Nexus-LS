import { ehApp } from "../lib/nativo";
import { useAtualizacao } from "../lib/atualizacao";

/** Faixa que aparece só no app Android quando há uma versão nova publicada. */
export default function AvisoAtualizacao() {
  const { nova, estado, percentual, erro, atualizar } = useAtualizacao();
  if (!ehApp || !nova) return null;
  return (
    <div className="aviso-update" role="status">
      <div>
        <b>Nova versão {nova.versionName} disponível</b>
        {nova.novidades && <span className="suave"> · {nova.novidades}</span>}
        {estado === "erro" && <div className="erro">{erro}</div>}
      </div>
      <button className="btn-primario" disabled={estado === "baixando"} onClick={() => void atualizar()}>
        {estado === "baixando" ? `Baixando… ${percentual}%` : "Atualizar"}
      </button>
    </div>
  );
}
