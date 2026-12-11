import { useState } from "react";
import { api } from "../lib/api";
import { escolherPastas } from "../lib/picker";
import { usePastas } from "../lib/usePastas";

/** Pastas de destino (IDs reais do Drive), criação autorizada de subpastas e regras por tipo de documento. */
export default function PastasConfig() {
  const { pastas, regras, categorias, erro, recarregar } = usePastas();
  const [msg, setMsg] = useState<[string, "ok" | "erro"] | null>(null);
  const [ocupado, setOcupado] = useState(false);
  const [pai, setPai] = useState("");
  const [nome, setNome] = useState("");
  const [confirmo, setConfirmo] = useState(false);

  async function acao(f: () => Promise<void>) {
    setOcupado(true); setMsg(null);
    try { await f(); } catch (e) { setMsg([(e as Error).message, "erro"]); } finally { setOcupado(false); }
  }
  const adicionar = () => acao(async () => {
    const p = await api<{ accessToken: string; apiKey: string; appId: string }>("/api/drive/picker", { metodo: "POST" });
    const escolhidas = await escolherPastas(p);
    for (const x of escolhidas) await api("/api/pastas/registrar", { corpo: { id: x.id } });
    await recarregar();
    if (escolhidas.length) setMsg([`${escolhidas.length} pasta(s) adicionada(s).`, "ok"]);
  });
  const criar = () => acao(async () => {
    const r = await api<{ jaExistia: boolean; caminho: string }>("/api/pastas/criar", { corpo: { paiId: pai, nome } });
    setNome(""); setConfirmo(false); await recarregar();
    setMsg([r.jaExistia ? `A pasta já existia: ${r.caminho}` : `Pasta criada: ${r.caminho}`, "ok"]);
  });
  const definirRegra = (cat: string, pasta: string) => acao(async () => {
    const novas = { ...regras, ...(pasta ? { [cat]: pasta } : {}) };
    if (!pasta) delete novas[cat];
    await api("/api/regras", { metodo: "PUT", corpo: { regras: novas } });
    await recarregar();
  });

  return (
    <div>
      <h2>Pastas de destino</h2>
      {msg && <p className={msg[1]} role="status">{msg[0]}</p>}
      {erro && <p className="erro" role="alert">{erro}</p>}
      <div className="cartao">
        <p className="suave">O app só enxerga as pastas que você escolhe aqui e as que ele mesmo cria. Adicione as pastas onde seus documentos devem ficar.</p>
        <ul className="lista-pastas">{pastas.map((p) => <li key={p.id}>{p.caminho}</li>)}{pastas.length === 0 && <li className="suave">Nenhuma pasta ainda.</li>}</ul>
        <button className="btn-secundario" disabled={ocupado} onClick={() => void adicionar()}>Adicionar pastas do Drive</button>
      </div>

      <h2>Criar subpasta</h2>
      <div className="cartao">
        <p className="suave">Só é criada quando você pedir. Se já existir uma pasta com o mesmo nome visível ao app, ela é reaproveitada. Uma pasta sua que o app ainda não enxerga precisa ser adicionada acima, para não duplicar.</p>
        <label>Dentro de
          <select value={pai} onChange={(e) => setPai(e.target.value)}><option value="">Escolha…</option>{pastas.map((p) => <option key={p.id} value={p.id}>{p.caminho}</option>)}</select>
        </label>
        <label>Nome da nova pasta<input value={nome} onChange={(e) => setNome(e.target.value)} /></label>
        <label className="sc-check" style={{ color: "inherit" }}><input type="checkbox" checked={confirmo} onChange={(e) => setConfirmo(e.target.checked)} /> Confirmo a criação desta pasta no meu Drive</label>
        <button className="btn-primario" disabled={ocupado || !pai || !nome.trim() || !confirmo} onClick={() => void criar()}>Criar pasta</button>
      </div>

      <h2>Regras por tipo de documento</h2>
      <div className="cartao">
        <p className="suave">Sem regra, o app procura uma pasta com nome parecido com o tipo; se não achar, usa a pasta principal. Você sempre pode trocar na conferência.</p>
        <div className="regras">
          {categorias.map((c) => (
            <label key={c.id}>{c.nome}
              <select value={regras[c.id] ?? ""} disabled={ocupado} onChange={(e) => void definirRegra(c.id, e.target.value)}>
                <option value="">Automático</option>{pastas.map((p) => <option key={p.id} value={p.id}>{p.caminho}</option>)}
              </select>
            </label>
          ))}
        </div>
      </div>
    </div>
  );
}
