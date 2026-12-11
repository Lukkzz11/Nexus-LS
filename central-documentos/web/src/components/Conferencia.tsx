import { useEffect, useState } from "react";
import type { Categoria, Pasta } from "../lib/usePastas";

export type DadosConferencia = {
  arquivo: File; nome: string; categoria: string; categoriaNome: string; confianca: number; pastaId: string | null;
  campos: { emissor: string | null; pessoa: string | null; data: string | null; vencimento: string | null; valor: number | null; numero: string | null; descricao: string | null };
};
type Props = {
  dados: DadosConferencia; categorias: Categoria[]; pastas: Pasta[]; ocupado: boolean;
  aoNome: (n: string) => void; aoCategoria: (id: string) => void; aoPasta: (id: string) => void;
  aoConfirmar: () => void; aoRepetir: () => void; aoCancelar: () => void; aoFechar: () => void;
};
const reais = (v: number) => v.toLocaleString("pt-BR", { style: "currency", currency: "BRL" });
const dataBr = (d: string) => d.split("-").reverse().join("/");

/** Tela de conferência: nada vai ao Drive sem o usuário olhar a prévia, o nome e o destino. */
export default function Conferencia({ dados, categorias, pastas, ocupado, aoNome, aoCategoria, aoPasta, aoConfirmar, aoRepetir, aoCancelar, aoFechar }: Props) {
  const [url, setUrl] = useState("");
  useEffect(() => { const u = URL.createObjectURL(dados.arquivo); setUrl(u); return () => URL.revokeObjectURL(u); }, [dados.arquivo]);
  const ehPdf = dados.arquivo.type === "application/pdf" || dados.arquivo.name.toLowerCase().endsWith(".pdf");
  const c = dados.campos;
  const linhas: [string, string | null][] = [
    ["Emissor", c.emissor], ["Pessoa", c.pessoa], ["Data", c.data && dataBr(c.data)], ["Vencimento", c.vencimento && dataBr(c.vencimento)],
    ["Valor", c.valor != null ? reais(c.valor) : null], ["Número", c.numero], ["Descrição", c.descricao],
  ];
  return (
    <div className="conf" role="dialog" aria-label="Conferência do documento">
      <div className="conf-corpo">
        <div className="conf-previa">{ehPdf ? <iframe title="Prévia do PDF" src={url} /> : <img src={url} alt="Prévia do documento" />}</div>
        <div className="conf-form">
          <p className="suave">Arquivo original: <b>{dados.arquivo.name}</b></p>
          <label>Tipo identificado
            <select value={dados.categoria} disabled={ocupado} onChange={(e) => aoCategoria(e.target.value)}>
              {categorias.map((x) => <option key={x.id} value={x.id}>{x.nome}</option>)}
            </select>
          </label>
          <p className={dados.confianca < 0.6 ? "erro" : "suave"}>Confiança da classificação: <b>{Math.round(dados.confianca * 100)}%</b>{dados.confianca < 0.6 ? " (baixa: confira com atenção)" : ""}</p>
          <label>Nome sugerido (editável)
            <input value={dados.nome} onChange={(e) => aoNome(e.target.value)} />
          </label>
          <label>Pasta de destino
            <select value={dados.pastaId ?? ""} onChange={(e) => aoPasta(e.target.value)}>
              <option value="">Pasta principal</option>
              {pastas.map((p) => <option key={p.id} value={p.id}>{p.caminho}</option>)}
            </select>
          </label>
          <dl className="conf-dados">
            {linhas.map(([k, v]) => <div key={k}><dt>{k}</dt><dd>{v ?? <span className="suave">não identificado</span>}</dd></div>)}
          </dl>
        </div>
      </div>
      <div className="conf-fim">
        <button className="btn-secundario" onClick={aoCancelar}>Cancelar documento</button>
        <button className="btn-secundario" disabled={ocupado} onClick={aoRepetir}>Repetir análise</button>
        <button className="btn-secundario" onClick={aoFechar}>Fechar</button>
        <button className="btn-primario" disabled={ocupado || !dados.nome.trim()} onClick={aoConfirmar}>Confirmar e enviar</button>
      </div>
    </div>
  );
}
