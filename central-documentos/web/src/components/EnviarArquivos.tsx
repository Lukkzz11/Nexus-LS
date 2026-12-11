import { forwardRef, useEffect, useImperativeHandle, useRef, useState, type DragEvent } from "react";
import { api } from "../lib/api";
import { formatarTamanho, hashArquivo, validarArquivo } from "../lib/arquivos";

type Item = {
  id: string; arquivo: File; hash: string; previa?: string;
  estado: "pronto" | "enviando" | "enviado" | "erro" | "invalido";
  msg?: string; link?: string; duplicado?: boolean;
  originais?: Blob[]; // fotos originais da captura; liberadas quando o envio é confirmado
};

export type FilaRef = { adicionar: (arquivos: File[], originais?: Blob[]) => Promise<void> };

const EnviarArquivos = forwardRef<FilaRef, { podeEnviar: boolean; aoMudar?: () => void }>(function EnviarArquivos({ podeEnviar, aoMudar }, ref) {
  const [itens, setItens] = useState<Item[]>([]);
  const [arrastando, setArrastando] = useState(false);
  const entrada = useRef<HTMLInputElement>(null);
  const urls = useRef<string[]>([]);
  useEffect(() => () => urls.current.forEach(URL.revokeObjectURL), []);

  const atualizar = (id: string, p: Partial<Item>) => setItens((l) => l.map((i) => (i.id === id ? { ...i, ...p } : i)));

  async function adicionar(lista: FileList | File[], originais?: Blob[]) {
    const novos: Item[] = [];
    for (const arquivo of Array.from(lista)) {
      const v = await validarArquivo(arquivo);
      const hash = v.ok ? await hashArquivo(arquivo) : "";
      const previa = v.ok && v.mime.startsWith("image/") ? URL.createObjectURL(arquivo) : undefined;
      if (previa) urls.current.push(previa);
      novos.push({ id: crypto.randomUUID(), arquivo, hash, previa, originais, estado: v.ok ? "pronto" : "invalido", msg: v.ok ? undefined : v.erro });
    }
    setItens((atual) => {
      const hashes = new Set(atual.map((i) => i.hash).filter(Boolean));
      return [...atual, ...novos.map((n) => {
        if (n.hash && hashes.has(n.hash)) return { ...n, estado: "invalido" as const, msg: "Arquivo repetido na lista." };
        if (n.hash) hashes.add(n.hash);
        return n;
      })];
    });
  }

  useImperativeHandle(ref, () => ({ adicionar: (a, o) => adicionar(a, o) }));

  async function enviar(item: Item) {
    atualizar(item.id, { estado: "enviando", msg: undefined });
    const fd = new FormData();
    fd.append("arquivo", item.arquivo, item.arquivo.name);
    try {
      const r = await api<{ link: string; duplicado?: boolean }>("/api/documentos/enviar", { corpo: fd });
      atualizar(item.id, { estado: "enviado", link: r.link, duplicado: r.duplicado, originais: undefined });
      aoMudar?.();
    } catch (e) { atualizar(item.id, { estado: "erro", msg: (e as Error).message }); }
  }
  async function enviarTodos() { for (const i of itens.filter((x) => x.estado === "pronto" || x.estado === "erro")) await enviar(i); }

  const soltar = (ev: DragEvent) => { ev.preventDefault(); setArrastando(false); void adicionar(ev.dataTransfer.files); };
  const pendentes = itens.filter((i) => i.estado === "pronto" || i.estado === "erro").length;

  return (
    <div>
      <div className="acoes">
        <button className="btn-secundario" onClick={() => entrada.current?.click()}>Enviar arquivos</button>
        <input ref={entrada} type="file" hidden multiple accept="application/pdf,image/jpeg,image/png,image/webp,.pdf,.jpg,.jpeg,.png,.webp"
          onChange={(e) => { if (e.target.files) void adicionar(e.target.files); e.target.value = ""; }} data-testid="entrada-arquivos" />
      </div>
      <div className={`zona-soltar${arrastando ? " ativa" : ""}`} onDragOver={(e) => { e.preventDefault(); setArrastando(true); }}
        onDragLeave={() => setArrastando(false)} onDrop={soltar}>Arraste PDFs e imagens aqui (até 25 MB cada)</div>

      {itens.length > 0 && (
        <div className="fila">
          <ul>
            {itens.map((i) => (
              <li key={i.id} className={`item ${i.estado}`}>
                {i.previa ? <img src={i.previa} alt="" /> : <span className="icone-pdf">{i.arquivo.name.toLowerCase().endsWith(".pdf") ? "PDF" : "?"}</span>}
                <div className="item-info">
                  <b title={i.arquivo.name}>{i.arquivo.name}</b>
                  <span>{formatarTamanho(i.arquivo.size)} · {{ pronto: "pronto", enviando: "enviando…", enviado: i.duplicado ? "já estava no Drive" : "enviado", erro: "falhou", invalido: "recusado" }[i.estado]}</span>
                  {i.msg && <span className="erro">{i.msg}</span>}
                </div>
                {i.estado === "enviado" && i.link && <a href={i.link} target="_blank" rel="noreferrer">Abrir no Drive</a>}
                {i.estado === "erro" && <button className="btn-texto" onClick={() => void enviar(i)}>Tentar de novo</button>}
                {(i.estado === "pronto" || i.estado === "erro" || i.estado === "invalido") &&
                  <button className="btn-texto" aria-label="Remover" onClick={() => setItens((l) => l.filter((x) => x.id !== i.id))}>Remover</button>}
              </li>
            ))}
          </ul>
          <button className="btn-primario" disabled={!podeEnviar || pendentes === 0} onClick={() => void enviarTodos()}>
            Enviar {pendentes > 0 ? `${pendentes} ` : ""}para o Drive
          </button>
          {!podeEnviar && <p className="suave">Conecte o Drive e escolha a pasta principal para enviar.</p>}
        </div>
      )}
    </div>
  );
});

export default EnviarArquivos;
