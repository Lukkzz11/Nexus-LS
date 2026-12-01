import { FileDown } from "lucide-react";
import { Button } from "../../ui/Button";
import { Alternar, Deslizante, Secao, Segmentado } from "./campos";
import { FORMATOS_PDF, totalPaginasPdf } from "../../../services/vitrineConfig";

const ROTULOS_FORMATO = Object.fromEntries(Object.entries(FORMATOS_PDF).map(([id, f]) => [id, f.rotulo]));

/** Formato e estrutura do catÃ¡logo em PDF. A exportaÃ§Ã£o usa exatamente o que a prÃ©-visualizaÃ§Ã£o mostra. */
export default function PainelPdf({ vitrine, alterar, totalProdutos, onExportar, exportando }) {
  const pdf = vitrine.pdf;
  const set = (campo, chave) => (valor) => alterar((r) => ({ ...r, pdf: { ...r.pdf, [campo]: valor } }), chave || `pdf:${campo}`);
  const paginas = totalPaginasPdf(pdf, totalProdutos);

  return (
    <div className="space-y-3">
      <div className="space-y-2 rounded-2xl border border-zinc-200 bg-zinc-50 p-4">
        <p className="text-sm text-zinc-900">
          {totalProdutos} produto(s) em <strong>{paginas}</strong> pÃ¡gina(s).
        </p>
        <Button variant="primary" onClick={onExportar} isLoading={exportando} disabled={totalProdutos === 0} leftIcon={<FileDown className="h-4 w-4" />} className="w-full">
          Exportar PDF
        </Button>
        <p className="text-xs text-zinc-500">
          Abre a janela de impressÃ£o do navegador: escolha <strong>Salvar como PDF</strong> como destino e deixe as margens em â€œNenhumaâ€. As cores e o layout saem como na prÃ©-visualizaÃ§Ã£o.
        </p>
      </div>

      <Secao titulo="PÃ¡gina" aberta>
        <Segmentado rotulo="Formato" opcoes={Object.keys(FORMATOS_PDF)} rotulos={ROTULOS_FORMATO} valor={pdf.formato} onChange={set("formato")} />
        <Segmentado rotulo="OrientaÃ§Ã£o" opcoes={["retrato", "paisagem"]} rotulos={{ retrato: "Retrato", paisagem: "Paisagem" }} valor={pdf.orientacao} onChange={set("orientacao")} />
        <Deslizante rotulo="Margem da pÃ¡gina" valor={pdf.margemMm} min={5} max={25} unidade=" mm" onChange={set("margemMm")} />
      </Secao>

      <Secao titulo="Produtos por pÃ¡gina" aberta resumo={`${pdf.colunas}Ã—${pdf.linhas}`}>
        <Deslizante rotulo="Colunas" valor={pdf.colunas} min={1} max={5} onChange={set("colunas")} />
        <Deslizante rotulo="Linhas" valor={pdf.linhas} min={1} max={6} onChange={set("linhas")} />
        <Segmentado rotulo="Tabela de preÃ§os" opcoes={["varejo", "atacado"]} rotulos={{ varejo: "Varejo", atacado: "Atacado" }} valor={pdf.tabela} onChange={set("tabela")} />
        <p className="text-[11px] text-zinc-500">O formato dos cartÃµes (cores, bordas, fotos, o que aparece) Ã© o mesmo das abas Layout e Produtos.</p>
      </Secao>

      <Secao titulo="Capa, cabeÃ§alho e rodapÃ©">
        <Alternar rotulo="PÃ¡gina de capa" ajuda="Logotipo, nome, apresentaÃ§Ã£o e a imagem do primeiro banner." valor={pdf.capa} onChange={set("capa")} />
        <Alternar rotulo="CabeÃ§alho em cada pÃ¡gina" valor={pdf.cabecalhoPagina} onChange={set("cabecalhoPagina")} />
        <Alternar rotulo="RodapÃ© em cada pÃ¡gina" ajuda="Mostra o texto do rodapÃ© (ou os contatos)." valor={pdf.rodapePagina} onChange={set("rodapePagina")} />
        <Alternar rotulo="NumeraÃ§Ã£o das pÃ¡ginas" valor={pdf.numeracao} onChange={set("numeracao")} disabled={!pdf.rodapePagina} />
      </Secao>
    </div>
  );
}
