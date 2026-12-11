import { useCallback, useEffect, useRef, useState } from "react";
import { analisar, gerarPdf, miniatura, type Pagina } from "../lib/paginas";
import type { Modo } from "../lib/scanner";

type Props = { aoConcluir: (pdf: File, originais: Blob[]) => void; aoFechar: () => void };
const MODOS: [Modo, string][] = [["cor", "Colorido"], ["documento", "Documento"], ["pb", "P&B"], ["original", "Original"]];

export default function Scanner({ aoConcluir, aoFechar }: Props) {
  const [paginas, setPaginas] = useState<Pagina[]>([]);
  const [fase, setFase] = useState<"camera" | "revisao">("camera");
  const [sel, setSel] = useState(0);
  const [refazer, setRefazer] = useState<number | null>(null);
  const [erroCamera, setErroCamera] = useState("");
  const [pronta, setPronta] = useState(false);
  const [previa, setPrevia] = useState<Record<string, string>>({});
  const [ocupado, setOcupado] = useState(false);
  const [erro, setErro] = useState("");
  const video = useRef<HTMLVideoElement>(null);
  const fluxo = useRef<MediaStream | null>(null);
  const galeria = useRef<HTMLInputElement>(null);

  const pararCamera = useCallback(() => { fluxo.current?.getTracks().forEach((t) => t.stop()); fluxo.current = null; }, []);
  const ligarCamera = useCallback(async () => {
    setErroCamera(""); setPronta(false);
    try {
      if (!navigator.mediaDevices?.getUserMedia) throw new Error("sem-api");
      const s = await navigator.mediaDevices.getUserMedia({ video: { facingMode: { ideal: "environment" }, width: { ideal: 2560 }, height: { ideal: 1440 } }, audio: false });
      fluxo.current = s;
      if (video.current) { video.current.srcObject = s; await video.current.play().catch(() => {}); }
    } catch (e) {
      const n = (e as Error).name;
      setErroCamera(n === "NotAllowedError" ? "Permissão da câmera negada. Libere a câmera para este site nas configurações do navegador, ou use o botão abaixo." : "Não foi possível abrir a câmera neste aparelho. Use o botão abaixo para fotografar ou escolher uma imagem.");
    }
  }, []);
  useEffect(() => { if (fase === "camera") void ligarCamera(); return pararCamera; }, [fase, ligarCamera, pararCamera]);

  const adicionar = useCallback(async (blob: Blob) => {
    const nova: Pagina = { id: crypto.randomUUID(), original: blob, recorte: true, modo: "cor", giro: 0 };
    setOcupado(true);
    try { nova.quad = await analisar(nova); } catch { nova.quad = null; }
    setOcupado(false);
    setPaginas((l) => {
      if (refazer !== null) { const c = [...l]; c[refazer] = nova; return c; }
      return [...l, nova];
    });
    setSel(refazer ?? paginas.length);
    setRefazer(null);
  }, [paginas.length, refazer]);

  function fotografar() {
    const v = video.current;
    if (!v || !v.videoWidth) return;
    const c = document.createElement("canvas");
    c.width = v.videoWidth; c.height = v.videoHeight;
    c.getContext("2d")!.drawImage(v, 0, 0);
    c.toBlob((b) => { if (b) void adicionar(b).then(() => setFase("revisao")); }, "image/jpeg", 0.95);
  }
  async function dosArquivos(fs: FileList | null) {
    if (!fs?.length) return;
    for (const f of Array.from(fs)) if (f.type.startsWith("image/")) await adicionar(f);
    setFase("revisao");
  }

  // Atualiza a prévia da página selecionada sempre que ela muda
  const atual = paginas[sel];
  useEffect(() => {
    if (fase !== "revisao" || !atual) return;
    let vivo = true;
    void miniatura(atual).then((u) => { if (vivo) setPrevia((p) => ({ ...p, [atual.id]: u })); }).catch(() => {});
    return () => { vivo = false; };
  }, [fase, atual?.id, atual?.recorte, atual?.modo, atual?.giro, atual?.quad]); // eslint-disable-line react-hooks/exhaustive-deps

  const mudar = (p: Partial<Pagina>) => setPaginas((l) => l.map((x, i) => (i === sel ? { ...x, ...p } : x)));
  function remover() {
    setPaginas((l) => l.filter((_, i) => i !== sel));
    setSel((s) => Math.max(0, s - 1));
  }
  async function criarPdf() {
    setOcupado(true); setErro("");
    try { aoConcluir(await gerarPdf(paginas), paginas.map((p) => p.original)); } catch (e) { setErro((e as Error).message); setOcupado(false); }
  }
  const fechar = () => { pararCamera(); aoFechar(); };
  useEffect(() => { if (fase === "revisao" && !paginas.length) setFase("camera"); }, [fase, paginas.length]);

  return (
    <div className="scanner" role="dialog" aria-label="Scanner de documentos">
      <input ref={galeria} type="file" accept="image/*" capture="environment" hidden multiple data-testid="entrada-camera" onChange={(e) => { void dosArquivos(e.target.files); e.target.value = ""; }} />
      {fase === "camera" ? (
        <div className="sc-camera">
          <video ref={video} playsInline muted onPlaying={() => setPronta(true)} />
          {erroCamera && <p className="sc-aviso">{erroCamera}</p>}
          <div className="sc-barra">
            <button className="btn-secundario sc-claro" onClick={fechar}>Cancelar</button>
            <button className="sc-obturador" aria-label="Fotografar" disabled={!!erroCamera || !pronta || ocupado} onClick={fotografar} />
            <button className="btn-secundario sc-claro" onClick={() => galeria.current?.click()}>Foto do aparelho</button>
          </div>
          {paginas.length > 0 && <button className="btn-primario sc-concluir" onClick={() => { setRefazer(null); setFase("revisao"); }}>Revisar {paginas.length} página{paginas.length > 1 ? "s" : ""}</button>}
        </div>
      ) : (
        <div className="sc-revisao">
          <div className="sc-previa">
            {atual && previa[atual.id] ? <img src={previa[atual.id]} alt={`Página ${sel + 1}`} /> : <span className="suave">Processando…</span>}
          </div>
          {atual && (
            <div className="sc-controles">
              <label className="sc-check"><input type="checkbox" checked={atual.recorte} disabled={!atual.quad} onChange={(e) => mudar({ recorte: e.target.checked })} /> Recortar e endireitar{!atual.quad ? " (folha não encontrada)" : ""}</label>
              <div className="sc-modos" role="group" aria-label="Modo">{MODOS.map(([m, t]) => <button key={m} className={atual.modo === m ? "ativo" : ""} onClick={() => mudar({ modo: m })}>{t}</button>)}</div>
              <div className="sc-acoes">
                <button className="btn-secundario" onClick={() => mudar({ giro: (atual.giro + 3) % 4 })}>⟲ Girar</button>
                <button className="btn-secundario" onClick={() => mudar({ giro: (atual.giro + 1) % 4 })}>Girar ⟳</button>
                <button className="btn-secundario" onClick={() => { setRefazer(sel); setFase("camera"); }}>Refazer foto</button>
                <button className="btn-secundario" onClick={remover}>Remover página</button>
              </div>
            </div>
          )}
          <div className="sc-tiras">
            {paginas.map((p, i) => <button key={p.id} className={i === sel ? "ativo" : ""} onClick={() => setSel(i)}>{previa[p.id] ? <img src={previa[p.id]} alt="" /> : i + 1}<span>{i + 1}</span></button>)}
            <button className="sc-mais" onClick={() => { setRefazer(null); setFase("camera"); }}>+<span>Adicionar</span></button>
          </div>
          {erro && <p className="erro">{erro}</p>}
          <div className="sc-fim">
            <button className="btn-secundario" onClick={fechar}>Cancelar</button>
            <button className="btn-primario" disabled={ocupado || !paginas.length} onClick={() => void criarPdf()}>{ocupado ? "Gerando…" : `Criar PDF (${paginas.length})`}</button>
          </div>
        </div>
      )}
    </div>
  );
}
