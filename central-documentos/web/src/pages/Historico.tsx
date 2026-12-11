import { useRef, useState } from "react";
import { api } from "../lib/api";
import { hashArquivo, validarArquivo } from "../lib/arquivos";
import { dataHora, ROTULO_STATUS, useHistorico, type Registro } from "../lib/historico";
import { usePastas } from "../lib/usePastas";

export default function Historico() {
  const [f, setF] = useState({ q: "", categoria: "", status: "", de: "", ate: "" });
  const { dados, erro, carregando, recarregar } = useHistorico({ ...f, limite: 200 });
  const { categorias } = usePastas();
  const [msg, setMsg] = useState<[string, "ok" | "erro"] | null>(null);
  const [tentando, setTentando] = useState<string | null>(null);
  const entrada = useRef<HTMLInputElement>(null);
  const alvo = useRef<Registro | null>(null);
  const nomeCat = (id?: string | null) => categorias.find((c) => c.id === id)?.nome ?? "—";
  const mudar = (k: keyof typeof f, v: string) => setF((x) => ({ ...x, [k]: v }));

  function reenviar(r: Registro) { alvo.current = r; setMsg(null); entrada.current?.click(); }

  // Reenvio: o app não guarda cópia do arquivo, então você escolhe o mesmo arquivo de novo. Só segue se o conteúdo for idêntico (mesmo hash),
  // e o servidor identifica o registro pelo hash, então nunca cria um segundo arquivo no Drive.
  async function aoEscolher(file?: File) {
    const r = alvo.current;
    if (!file || !r) return;
    setTentando(r.id);
    try {
      const v = await validarArquivo(file);
      if (!v.ok) throw new Error(v.erro);
      if (r.hash && (await hashArquivo(file)) !== r.hash) throw new Error("Este não é o mesmo arquivo da tentativa que falhou. Escolha o arquivo original.");
      const fd = new FormData();
      fd.append("arquivo", file, file.name);
      if (r.nomeFinal) fd.append("nome", r.nomeFinal);
      if (r.pastaId) fd.append("pastaId", r.pastaId);
      fd.append("meta", JSON.stringify({ categoria: r.categoria ?? null, dataDocumento: r.dataDocumento ?? null, valor: r.valor ?? null, emissor: r.emissor ?? null }));
      await api("/api/documentos/enviar", { corpo: fd });
      setMsg([`Enviado: ${r.nomeFinal ?? file.name}`, "ok"]);
    } catch (e) { setMsg([(e as Error).message, "erro"]); }
    finally { setTentando(null); await recarregar(); }
  }

  return (
    <section>
      <h1>Histórico</h1>
      <input ref={entrada} type="file" hidden data-testid="reenvio" accept="application/pdf,image/jpeg,image/png,image/webp" onChange={(e) => { void aoEscolher(e.target.files?.[0]); e.target.value = ""; }} />
      <div className="filtros">
        <label>Buscar<input type="search" placeholder="nome, emissor, pasta…" value={f.q} onChange={(e) => mudar("q", e.target.value)} /></label>
        <label>Categoria<select value={f.categoria} onChange={(e) => mudar("categoria", e.target.value)}><option value="">Todas</option>{categorias.map((c) => <option key={c.id} value={c.id}>{c.nome}</option>)}</select></label>
        <label>Status<select value={f.status} onChange={(e) => mudar("status", e.target.value)}><option value="">Todos</option>{Object.entries(ROTULO_STATUS).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></label>
        <label>De<input type="date" value={f.de} onChange={(e) => mudar("de", e.target.value)} /></label>
        <label>Até<input type="date" value={f.ate} onChange={(e) => mudar("ate", e.target.value)} /></label>
      </div>
      {msg && <p className={msg[1]} role="status">{msg[0]}</p>}
      {erro && <p className="erro" role="alert">{erro}</p>}
      {dados && <p className="suave">{dados.itens.length} de {dados.resumo.total} documento(s) · {dados.resumo.enviados} enviado(s) · {dados.resumo.erros} com erro</p>}
      {carregando && <p className="suave">Carregando…</p>}
      {dados && dados.itens.length === 0 && !carregando && <p className="suave">Nenhum documento encontrado.</p>}
      <ul className="historico">
        {dados?.itens.map((r) => (
          <li key={r.id} className={`h-item h-${r.status}`}>
            <div className="h-topo">
              <b title={r.nomeFinal ?? r.nomeOriginal}>{r.nomeFinal ?? r.nomeOriginal ?? "(sem nome)"}</b>
              <span className={`selo selo-${r.status}`}>{ROTULO_STATUS[r.status] ?? r.status}</span>
            </div>
            <div className="h-meta">
              <span>{nomeCat(r.categoria)}</span><span>{dataHora(r.enviadoEm ?? r.criadoEm)}</span>
              <span>{r.usuarioEmail ?? "—"}</span><span title="Pasta de destino">{r.pastaCaminho ?? "—"}</span>
            </div>
            {(r.status === "erro" || r.status === "interrompido") && (
              <div className="h-erro">
                {r.erro && <span className="erro">{r.erro}</span>}<span className="suave">Tentativas: {r.tentativas ?? 0}</span>
                <button className="btn-secundario" disabled={tentando === r.id} onClick={() => reenviar(r)}>{tentando === r.id ? "Enviando…" : "Tentar de novo"}</button>
              </div>
            )}
            {r.status === "enviado" && r.link && <a href={r.link} target="_blank" rel="noreferrer">Abrir no Google Drive</a>}
          </li>
        ))}
      </ul>
    </section>
  );
}
