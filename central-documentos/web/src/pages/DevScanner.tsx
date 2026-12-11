// Página SÓ de desenvolvimento (não entra no build de produção): exercita o scanner sem login, para os testes.
import { useState } from "react";
import Scanner from "../components/Scanner";

export default function DevScanner() {
  const [aberto, setAberto] = useState(false);
  const [info, setInfo] = useState("");
  return (
    <div style={{ padding: 16 }}>
      <button id="abrir" onClick={() => setAberto(true)}>Abrir scanner</button>
      <pre id="resultado">{info}</pre>
      {aberto && <Scanner aoFechar={() => setAberto(false)} aoConcluir={async (pdf, originais) => {
        setAberto(false);
        const b = new Uint8Array(await pdf.arrayBuffer());
        const t = new TextDecoder("latin1").decode(b);
        setInfo(JSON.stringify({ nome: pdf.name, bytes: b.length, inicio: t.slice(0, 8), fim: t.trimEnd().slice(-5), paginas: /\/Count (\d+)/.exec(t)?.[1], originais: originais.length }));
      }} />}
    </div>
  );
}
