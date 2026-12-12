import { Browser } from "@capacitor/browser";
import { ehApp } from "../lib/nativo";
import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { api } from "../lib/api";
import { escolherPasta } from "../lib/picker";
import { useDrive } from "../lib/useDrive";
import PastasConfig from "../components/PastasConfig";

const AVISOS: Record<string, [string, "ok" | "erro"]> = {
  ok: ["Google Drive conectado. Agora escolha a pasta principal.", "ok"],
  negado: ["Você não autorizou o acesso ao Google Drive.", "erro"],
  falha: ["Não foi possível concluir a conexão. Tente novamente.", "erro"],
  state_invalido: ["O pedido de conexão expirou. Tente novamente.", "erro"],
};

export default function Configuracoes() {
  const { status, erro, recarregar } = useDrive();
  const [params, setParams] = useSearchParams();
  const [aviso, setAviso] = useState<[string, "ok" | "erro"] | null>(null);
  const [ocupado, setOcupado] = useState(false);

  useEffect(() => {
    const d = params.get("drive");
    if (d && AVISOS[d]) { setAviso(AVISOS[d]); setParams({}, { replace: true }); void recarregar(); }
  }, [params, setParams, recarregar]);

  async function acao(f: () => Promise<void>) {
    setOcupado(true); setAviso(null);
    try { await f(); } catch (e) { setAviso([(e as Error).message, "erro"]); } finally { setOcupado(false); }
  }
  const conectar = () => acao(async () => {
    const { url } = await api<{ url: string }>("/api/drive/conectar", { metodo: "POST" });
    // O Google bloqueia login dentro de janelas embutidas: no app, abre no navegador do celular.
    if (ehApp) { await Browser.open({ url }); setAviso(["Conclua a autorização no navegador e volte para o app.", "ok"]); } else window.location.href = url;
  });
  const desconectar = () => acao(async () => {
    if (!window.confirm("Desconectar o Google Drive? Os arquivos já enviados continuam no Drive.")) return;
    await api("/api/drive/desconectar", { metodo: "POST" }); await recarregar();
  });
  const escolher = () => acao(async () => {
    const p = await api<{ accessToken: string; apiKey: string; appId: string }>("/api/drive/picker", { metodo: "POST" });
    const pasta = await escolherPasta(p);
    if (pasta) { await api("/api/drive/pasta-principal", { corpo: { id: pasta.id } }); await recarregar(); setAviso(["Pasta principal salva.", "ok"]); }
  });

  return (
    <section>
      <h1>Configurações</h1>
      <h2>Google Drive</h2>
      {aviso && <p className={aviso[1]} role="status">{aviso[0]}</p>}
      {erro && <p className="erro" role="alert">{erro}</p>}
      {status?.motivo === "autorizacao_revogada" && !status.conectado && <p className="erro">A autorização anterior foi revogada. Conecte de novo.</p>}
      <div className="cartao">
        {status?.conectado ? (<>
          <p><b>Conectado</b> como {status.email}</p>
          <p>Pasta principal: <b>{status.pastaPrincipal?.nome ?? "não escolhida"}</b></p>
          <div className="acoes">
            <button className="btn-primario" disabled={ocupado} onClick={() => void escolher()}>{status.pastaPrincipal ? "Trocar pasta" : "Escolher pasta principal"}</button>
            <button className="btn-secundario" disabled={ocupado} onClick={() => void desconectar()}>Desconectar</button>
          </div>
          <p className="suave">O app só enxerga a pasta que você escolher e o que ele mesmo criar nela.</p>
        </>) : (<>
          <p>Conecte sua conta Google para organizar os documentos no Drive.</p>
          <button className="btn-primario" disabled={ocupado || !status} onClick={() => void conectar()}>Conectar Google Drive</button>
        </>)}
      </div>
      {status?.conectado && status.pastaPrincipal && <PastasConfig />}
    </section>
  );
}
