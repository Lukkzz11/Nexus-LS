import { forwardRef, useEffect, useImperativeHandle, useRef, useState, type DragEvent } from "react";
import { api, ErroApi } from "../lib/api";
import { formatarTamanho, hashArquivo, validarArquivo } from "../lib/arquivos";
import { usePastas } from "../lib/usePastas";
import Conferencia from "./Conferencia";

export type Analise = {
  categoria: string; categoriaNome: string; confianca: number; legivel: boolean; resumo: string; nomeSugerido: string;
  campos: { emissor: string | null; pessoa: string | null; data: string | null; vencimento: string | null; valor: number | null; numero: string | null; descricao: string | null };
  semelhantes: { id: string; nome: string; link: string }[];
  pastaSugerida?: { id: string; caminho: string; motivo: string } | null;
};

type Item = {
  id: string; arquivo: File; hash: string; previa?: string;
  estado: "pronto" | "enviando" | "enviado" | "erro" | "invalido";
  msg?: string; link?: string; duplicado?: boolean;
  originais?: Blob[]; // fotos originais da captura; liberadas quando o envio é confirmado
  analisando?: boolean; analise?: Analise; avisoIa?: string; nome?: string; // nome editável (sugerido pela IA)
  pastaId?: string | null; // destino escolhido (ID real da pasta no Drive); vazio = pasta principal
};

export type FilaRef = { adicionar: (arquivos: File[], originais?: Blob[]) => Promise<void> };

const reais = (v: number) => v.toLocaleString("pt-BR", { style: "currency", currency: "BRL" });
const dataBr = (d: string) => d.split("-").reverse().join("/");

const EnviarArquivos = forwardRef<FilaRef, { podeEnviar: boolean; aoMudar?: () => void; aoContar?: (n: number) => void }>(function EnviarArquivos({ podeEnviar, aoMudar, aoContar }, ref) {
  const [itens, setItens] = useState<Item[]>([]);
  const [arrastando, setArrastando] = useState(false);
  const entrada = useRef<HTMLInputElement>(null);
  const urls = useRef<string[]>([]);
  const vistos = useRef(new Set<string>());
  const { pastas, categorias } = usePastas();
  const [conferindo, setConferindo] = useState<string | null>(null);
  const [reclass, setReclass] = useState(false);
  useEffect(() => () => urls.current.forEach(URL.revokeObjectURL), []);

  const atualizar = (id: string, p: Partial<Item>) => setItens((l) => l.map((i) => (i.id === id ? { ...i, ...p } : i)));

  async function analisar(item: Item) {
    atualizar(item.id, { analisando: true, avisoIa: undefined });
    const fd = new FormData();
    fd.append("arquivo", item.arquivo, item.arquivo.name);
    try {
      const a = await api<Analise>("/api/documentos/analisar", { corpo: fd });
      atualizar(item.id, { analisando: false, analise: a, nome: a.nomeSugerido, pastaId: a.pastaSugerida?.id ?? null });
    } catch (e) {
      const sem = e instanceof ErroApi && e.codigo === "IA_NAO_CONFIGURADA";
      atualizar(item.id, { analisando: false, avisoIa: sem ? "Análise por IA indisponível: será enviado com o nome original." : `Não foi possível analisar: ${(e as Error).message}` });
    }
  }

  async function adicionar(lista: FileList | File[], originais?: Blob[]) {
    const novos: Item[] = [];
    for (const arquivo of Array.from(lista)) {
      const v = await validarArquivo(arquivo);
      const hash = v.ok ? await hashArquivo(arquivo) : "";
      const previa = v.ok && v.mime.startsWith("image/") ? URL.createObjectURL(arquivo) : undefined;
      if (previa) urls.current.push(previa);
      const repetido = !!hash && vistos.current.has(hash);
      if (hash && !repetido) vistos.current.add(hash);
      novos.push({
        id: crypto.randomUUID(), arquivo, hash, previa, originais,
        estado: v.ok && !repetido ? "pronto" : "invalido", msg: !v.ok ? v.erro : repetido ? "Arquivo repetido na lista." : undefined,
      });
    }
    setItens((atual) => [...atual, ...novos]);
    for (const n of novos) if (n.estado === "pronto") void analisar(n);
  }

  useImperativeHandle(ref, () => ({ adicionar: (a, o) => adicionar(a, o) }));

  async function enviar(item: Item) {
    atualizar(item.id, { estado: "enviando", msg: undefined });
    const fd = new FormData();
    fd.append("arquivo", item.arquivo, item.arquivo.name);
    const a = item.analise;
    if (a) {
      if (item.nome?.trim()) fd.append("nome", item.nome.trim());
      if (item.pastaId) fd.append("pastaId", item.pastaId);
      fd.append("meta", JSON.stringify({ categoria: a.categoria, dataDocumento: a.campos.data, valor: a.campos.valor, emissor: a.campos.emissor }));
    }
    try {
      const r = await api<{ link: string; duplicado?: boolean }>("/api/documentos/enviar", { corpo: fd });
      atualizar(item.id, { estado: "enviado", link: r.link, duplicado: r.duplicado, originais: undefined });
      aoMudar?.();
    } catch (e) { atualizar(item.id, { estado: "erro", msg: (e as Error).message }); }
  }
  async function enviarTodos() { for (const i of itens.filter((x) => (x.estado === "pronto" || x.estado === "erro") && !x.analisando)) await enviar(i); }
  async function mudarCategoria(i: Item, categoria: string) {
    if (!i.analise) return;
    setReclass(true);
    try {
      const ext = i.arquivo.name.split(".").pop()?.toLowerCase() ?? "pdf";
      const r = await api<{ categoria: string; categoriaNome: string; nomeSugerido: string; pastaSugerida: Analise["pastaSugerida"] }>("/api/documentos/reclassificar", { corpo: { categoria, campos: i.analise.campos, ext } });
      atualizar(i.id, { analise: { ...i.analise, categoria: r.categoria, categoriaNome: r.categoriaNome, nomeSugerido: r.nomeSugerido }, nome: r.nomeSugerido, pastaId: r.pastaSugerida?.id ?? null });
    } catch (e) { atualizar(i.id, { msg: (e as Error).message }); } finally { setReclass(false); }
  }
  const remover = (i: Item) => { vistos.current.delete(i.hash); setItens((l) => l.filter((x) => x.id !== i.id)); };

  const soltar = (ev: DragEvent) => { ev.preventDefault(); setArrastando(false); void adicionar(ev.dataTransfer.files); };
  const pendentes = itens.filter((i) => i.estado === "pronto" || i.estado === "erro").length;
  const lendo = itens.some((i) => i.analisando);
  useEffect(() => { aoContar?.(pendentes); }, [pendentes, aoContar]);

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
            {itens.map((i) => {
              const a = i.analise, editavel = i.estado === "pronto" || i.estado === "erro";
              return (
                <li key={i.id} className={`item ${i.estado}`}>
                  {i.previa ? <img src={i.previa} alt="" /> : <span className="icone-pdf">{i.arquivo.name.toLowerCase().endsWith(".pdf") ? "PDF" : "?"}</span>}
                  <div className="item-info">
                    <b title={i.arquivo.name}>{i.arquivo.name}</b>
                    <span>{formatarTamanho(i.arquivo.size)} · {{ pronto: "pronto", enviando: "enviando…", enviado: i.duplicado ? "já estava no Drive" : "enviado", erro: "falhou", invalido: "recusado" }[i.estado]}</span>
                    {i.analisando && <span className="ia-lendo">Lendo o documento…</span>}
                    {a && (
                      <div className="ia-bloco">
                        <span className="ia-tipo">{a.categoriaNome} <em className={a.confianca < 0.6 ? "baixa" : ""}>{Math.round(a.confianca * 100)}%</em></span>
                        {a.confianca < 0.6 && <span className="erro">Confiança baixa: confira o nome antes de enviar.</span>}
                        <span className="ia-dados">{[a.campos.emissor, a.campos.pessoa, a.campos.data && dataBr(a.campos.data), a.campos.valor != null && reais(a.campos.valor), a.campos.numero && `nº ${a.campos.numero}`].filter(Boolean).join(" · ") || "Nenhum dado identificado"}</span>
                        <input className="ia-nome" aria-label="Nome do arquivo" value={i.nome ?? ""} disabled={!editavel} onChange={(e) => atualizar(i.id, { nome: e.target.value })} />
                        <span className="ia-dados">Destino: {pastas.find((p) => p.id === i.pastaId)?.caminho ?? "pasta principal"}</span>
                        {a.semelhantes.length > 0 && <span className="aviso-mini">Parece já enviado: {a.semelhantes.map((s) => <a key={s.id} href={s.link} target="_blank" rel="noreferrer">{s.nome}</a>)}</span>}
                      </div>
                    )}
                    {i.avisoIa && <span className="suave">{i.avisoIa}</span>}
                    {i.msg && <span className="erro">{i.msg}</span>}
                  </div>
                  {i.estado === "enviado" && i.link && <a href={i.link} target="_blank" rel="noreferrer">Abrir no Drive</a>}
                  {i.estado === "erro" && <button className="btn-texto" onClick={() => void enviar(i)}>Tentar de novo</button>}
                  {editavel && !i.analisando && !a && <button className="btn-texto" onClick={() => void analisar(i)}>Analisar</button>}
                  {editavel && a && <button className="btn-texto" onClick={() => setConferindo(i.id)}>Conferir</button>}
                  {(i.estado === "pronto" || i.estado === "erro" || i.estado === "invalido") &&
                    <button className="btn-texto" aria-label="Remover" onClick={() => remover(i)}>Remover</button>}
                </li>
              );
            })}
          </ul>
          <button className="btn-primario" disabled={!podeEnviar || pendentes === 0 || lendo} onClick={() => void enviarTodos()}>
            {lendo ? "Lendo documentos…" : `Confirmar e enviar ${pendentes > 0 ? `${pendentes} ` : ""}para o Drive`}
          </button>
          {!podeEnviar && <p className="suave">Conecte o Drive e escolha a pasta principal para enviar.</p>}
        </div>
      )}
      {(() => {
        const i = itens.find((x) => x.id === conferindo);
        if (!i || !i.analise) return null;
        return (
          <Conferencia
            dados={{ arquivo: i.arquivo, nome: i.nome ?? "", categoria: i.analise.categoria, categoriaNome: i.analise.categoriaNome, confianca: i.analise.confianca, pastaId: i.pastaId ?? null, campos: i.analise.campos }}
            categorias={categorias} pastas={pastas} ocupado={reclass || i.analisando === true || i.estado === "enviando"}
            aoNome={(n) => atualizar(i.id, { nome: n })} aoCategoria={(c) => void mudarCategoria(i, c)} aoPasta={(p) => atualizar(i.id, { pastaId: p || null })}
            aoConfirmar={() => { setConferindo(null); void enviar(i); }} aoRepetir={() => void analisar(i)}
            aoCancelar={() => { setConferindo(null); remover(i); }} aoFechar={() => setConferindo(null)}
          />
        );
      })()}
    </div>
  );
});

export default EnviarArquivos;
