import { ChevronDown } from "lucide-react";
import { cn } from "../../../utils/cn";

/** Escolha entre poucas opções, em formato segmentado limpo. */
export function Segmentado({ rotulo, opcoes, rotulos, valor, onChange }) {
  return (
    <div>
      <p className="mb-1.5 text-xs font-medium text-zinc-600">{rotulo}</p>
      <div className="flex rounded-lg border border-zinc-200 bg-zinc-100/80 p-0.5" role="radiogroup" aria-label={rotulo}>
        {opcoes.map((o) => (
          <button
            key={String(o)}
            type="button"
            role="radio"
            aria-checked={valor === o}
            onClick={() => onChange(o)}
            className={cn(
              "flex-1 cursor-pointer rounded-md px-2.5 py-1.5 text-xs transition",
              valor === o
                ? "bg-white font-semibold text-zinc-900 shadow-[0_1px_2px_rgba(0,0,0,0.06)]"
                : "text-zinc-600 hover:text-zinc-900"
            )}
          >
            {rotulos[o]}
          </button>
        ))}
      </div>
    </div>
  );
}

/** Controle deslizante com o valor ao lado. */
export function Deslizante({ rotulo, valor, min, max, passo = 1, unidade = "", onChange }) {
  return (
    <label className="block">
      <span className="mb-1 flex items-center justify-between text-xs font-medium text-zinc-600">
        <span>{rotulo}</span>
        <span className="font-mono text-zinc-900">
          {valor}
          {unidade}
        </span>
      </span>
      <input
        type="range"
        min={min}
        max={max}
        step={passo}
        value={valor}
        aria-label={rotulo}
        onChange={(e) => onChange(Number(e.target.value))}
        className="h-1.5 w-full cursor-pointer accent-teal-600"
      />
    </label>
  );
}

/** Liga/desliga uma opção. */
export function Alternar({ rotulo, ajuda, valor, onChange, disabled = false }) {
  return (
    <label className={cn("flex items-start gap-3 rounded-lg border border-zinc-200 bg-zinc-50/70 p-2.5 transition hover:border-zinc-300", disabled ? "opacity-50" : "cursor-pointer")}>
      <input type="checkbox" className="mt-0.5 h-4 w-4 shrink-0 accent-teal-600" checked={valor} disabled={disabled} onChange={(e) => onChange(e.target.checked)} />
      <span className="min-w-0">
        <span className="block text-sm font-medium text-zinc-800">{rotulo}</span>
        {ajuda && <span className="block text-xs text-zinc-500">{ajuda}</span>}
      </span>
    </label>
  );
}

/** Seção recolhível limpa. */
export function Secao({ titulo, children, aberta = false, resumo }) {
  return (
    <details open={aberta} className="group rounded-xl border border-zinc-200 bg-white">
      <summary className="flex cursor-pointer list-none items-center justify-between gap-2 px-4 py-3 text-sm font-semibold text-zinc-900">
        <span>
          {titulo}
          {resumo && <span className="ml-2 text-xs font-normal text-zinc-500">{resumo}</span>}
        </span>
        <ChevronDown className="h-4 w-4 shrink-0 text-zinc-400 transition group-open:rotate-180" />
      </summary>
      <div className="space-y-3.5 border-t border-zinc-100 p-4">{children}</div>
    </details>
  );
}

export function CampoTexto({ rotulo, valor, onChange, maxLength = 80, placeholder = "", ajuda, tipo = "text" }) {
  return (
    <label className="block">
      <span className="mb-1 block text-xs font-medium text-zinc-600">{rotulo}</span>
      <input
        type={tipo}
        value={valor}
        maxLength={maxLength}
        placeholder={placeholder}
        onChange={(e) => onChange(e.target.value)}
        className="h-9 w-full rounded-lg border border-zinc-300 bg-white px-3 text-sm text-zinc-900 outline-none placeholder:text-zinc-400 focus:border-teal-600 focus:ring-2 focus:ring-teal-600/15"
      />
      {ajuda && <span className="mt-1 block text-[11px] text-zinc-500">{ajuda}</span>}
    </label>
  );
}
