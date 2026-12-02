import { useEffect, useMemo, useState } from "react";
import QRCode from "qrcode";
import toast from "react-hot-toast";
import { Check, Copy, Download, Globe, Link2, MessageCircle, Palette, QrCode, Save, SlidersHorizontal, UploadCloud } from "lucide-react";
import { Button } from "../ui/Button";
import { Alternar, CampoTexto } from "./editor/campos";
import { criarVitrinePadrao, montarLinkCatalogo, salvarVitrine, sanitizarVitrine } from "../../services/vitrineConfig";

/**
 * Aba Ajustes do Nexus Catálogo:
 * endereço/domínio público + QR Code para baixar, WhatsApp de pedidos e regras de exibição.
 */
export default function AjustesCatalogo({ vitrineSalva, empresa, aoSalvar, aoEditarAparencia }) {
  const inicial = useMemo(() => sanitizarVitrine(vitrineSalva || criarVitrinePadrao()), [vitrineSalva]);
  const [rascunho, setRascunho] = useState(inicial);
  const [salvando, setSalvando] = useState(false);
  const [copiado, setCopiado] = useState(false);
  const [qrUrl, setQrUrl] = useState("");

  const l = rascunho.loja;
  const emp = empresa || {};
  const linkFinal = useMemo(() => montarLinkCatalogo(l), [l]);

  useEffect(() => {
    let ativo = true;
    if (!linkFinal) {
      setQrUrl("");
      return undefined;
    }
    QRCode.toDataURL(linkFinal, { width: 320, margin: 2, color: { dark: "#09090b", light: "#ffffff" } })
      .then((url) => { if (ativo) setQrUrl(url); })
      .catch(() => { if (ativo) setQrUrl(""); });
    return () => { ativo = false; };
  }, [linkFinal]);

  const setLoja = (campo) => (valor) =>
    setRascunho((v) => ({ ...v, loja: { ...v.loja, [campo]: valor } }));

  const setAtacadoMin = (valor) => {
    const n = Math.max(1, Math.min(999, parseInt(String(valor).replace(/\D/g, ""), 10) || 1));
    setRascunho((v) => ({ ...v, atacado: { ...v.atacado, minPecas: n } }));
  };

  const copiarLink = async () => {
    if (!linkFinal) return;
    try {
      await navigator.clipboard.writeText(linkFinal);
      setCopiado(true);
      toast.success("Link copiado para a área de transferência.");
      setTimeout(() => setCopiado(false), 1800);
    } catch {
      toast.error("Não foi possível copiar o link.");
    }
  };

  const baixarQr = () => {
    if (!qrUrl) return;
    const nome = (l.slug || l.nome || emp.nome || "catalogo")
      .toLowerCase()
      .replace(/[^a-z0-9-]+/g, "-")
      .replace(/^-|-$/g, "");
    const a = document.createElement("a");
    a.href = qrUrl;
    a.download = `qrcode-${nome || "catalogo"}.png`;
    a.click();
    toast.success("QR Code baixado em PNG.");
  };

  const gravar = async (publicar) => {
    setSalvando(true);
    try {
      const limpa = sanitizarVitrine(rascunho);
      const salva = await salvarVitrine("local", limpa, { publicar });
      setRascunho(salva);
      aoSalvar?.(salva);
      toast.success(publicar ? "Ajustes salvos e publicados no catálogo online." : "Ajustes salvos neste computador.");
    } catch (e) {
      toast.error(e?.message || "Não foi possível salvar os ajustes.");
    } finally {
      setSalvando(false);
    }
  };

  return (
    <div className="mx-auto max-w-4xl space-y-6 pb-10">
      <div className="flex flex-col justify-between gap-4 border-b border-zinc-200 pb-5 sm:flex-row sm:items-end">
        <div>
          <h2 className="text-xl font-semibold tracking-tight text-zinc-900">Ajustes do catálogo</h2>
          <p className="mt-1 text-sm text-zinc-500">
            Configure o link ou domínio da loja, gere o QR Code e defina as regras de exibição e pedidos.
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Button variant="outline" size="md" isLoading={salvando} onClick={() => gravar(false)} leftIcon={<Save className="h-4 w-4" />}>
            Salvar local
          </Button>
          <Button variant="primary" size="md" isLoading={salvando} onClick={() => gravar(true)} leftIcon={<UploadCloud className="h-4 w-4" />}>
            Salvar e publicar
          </Button>
        </div>
      </div>

      {/* 1. ENDEREÇO, DOMÍNIO E QR CODE */}
      <section className="rounded-xl border border-zinc-200 bg-white p-6 shadow-[0_1px_2px_rgba(15,23,42,0.03)]">
        <div className="mb-5 flex items-center gap-2.5">
          <div className="grid h-9 w-9 place-items-center rounded-lg border border-zinc-200 bg-zinc-50 text-zinc-700">
            <Globe className="h-4 w-4" />
          </div>
          <div>
            <h3 className="text-sm font-semibold text-zinc-900">Link, domínio e QR Code</h3>
            <p className="text-xs text-zinc-500">
              Informe o domínio próprio (ex.: catalogo.sualoja.com.br) ou o endereço do seu site no Firebase/Cloudflare.
            </p>
          </div>
        </div>

        <div className="grid gap-4 sm:grid-cols-3">
          <div className="sm:col-span-2">
            <CampoTexto
              rotulo="Domínio ou link do site"
              valor={l.dominio || ""}
              onChange={setLoja("dominio")}
              maxLength={160}
              placeholder="https://catalogo.lifesurf.com.br"
              ajuda="Pode digitar com ou sem https://. Exemplo: catalogo.sualoja.com.br ou sualoja.web.app"
            />
          </div>
          <div>
            <CampoTexto
              rotulo="Caminho / slug (opcional)"
              valor={l.slug || ""}
              onChange={setLoja("slug")}
              maxLength={60}
              placeholder="lifesurf"
              ajuda="Só letras minúsculas, números e hífen."
            />
          </div>
        </div>

        <div className="mt-4 grid gap-4 rounded-xl border border-zinc-200 bg-zinc-50 p-4 sm:grid-cols-[minmax(0,1fr)_auto] sm:items-center">
          <div className="min-w-0 space-y-3">
            <div>
              <span className="block text-[11px] font-medium uppercase tracking-wide text-zinc-500">Endereço público para compartilhar</span>
              <div className="mt-0.5 flex items-center gap-1.5 text-sm font-medium text-zinc-900">
                <Link2 className="h-4 w-4 shrink-0 text-teal-600" />
                <span className="truncate">{linkFinal || "Preencha o domínio acima para gerar o link e o QR Code"}</span>
              </div>
            </div>
            <div className="flex flex-wrap gap-2">
              <Button
                variant="outline"
                size="sm"
                disabled={!linkFinal}
                onClick={copiarLink}
                leftIcon={copiado ? <Check className="h-3.5 w-3.5 text-emerald-600" /> : <Copy className="h-3.5 w-3.5" />}
              >
                {copiado ? "Copiado" : "Copiar link"}
              </Button>
              <Button
                variant="outline"
                size="sm"
                disabled={!qrUrl}
                onClick={baixarQr}
                leftIcon={<Download className="h-3.5 w-3.5" />}
              >
                Baixar QR Code (.png)
              </Button>
            </div>
          </div>

          <div className="flex flex-col items-center justify-center rounded-lg border border-zinc-200 bg-white p-2.5">
            {qrUrl ? (
              <img src={qrUrl} alt="QR Code do catálogo" className="h-28 w-28 object-contain" />
            ) : (
              <div className="grid h-28 w-28 place-items-center text-center text-zinc-400">
                <QrCode className="h-8 w-8" />
              </div>
            )}
          </div>
        </div>
      </section>

      {/* 2. PEDIDOS PELO WHATSAPP */}
      <section className="rounded-xl border border-zinc-200 bg-white p-6 shadow-[0_1px_2px_rgba(15,23,42,0.03)]">
        <div className="mb-5 flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2.5">
            <div className="grid h-9 w-9 place-items-center rounded-lg border border-zinc-200 bg-zinc-50 text-zinc-700">
              <MessageCircle className="h-4 w-4" />
            </div>
            <div>
              <h3 className="text-sm font-semibold text-zinc-900">Pedidos pelo WhatsApp</h3>
              <p className="text-xs text-zinc-500">
                Número que recebe os pedidos montados no catálogo. Se ficar vazio, usa o da empresa ({emp.whatsapp || "não cadastrado"}).
              </p>
            </div>
          </div>
          {aoEditarAparencia && (
            <Button variant="ghost" size="sm" onClick={aoEditarAparencia} leftIcon={<Palette className="h-3.5 w-3.5" />}>
              Logotipo, redes e rodapé
            </Button>
          )}
        </div>

        <div className="grid gap-4 sm:grid-cols-2">
          <CampoTexto
            rotulo="WhatsApp para receber pedidos"
            valor={l.whatsapp || ""}
            onChange={setLoja("whatsapp")}
            maxLength={30}
            placeholder={emp.whatsapp || "(85) 99999-9999"}
          />
          <div className="sm:col-span-2">
            <label className="block">
              <span className="mb-1 block text-xs font-medium text-zinc-600">Mensagem inicial do pedido no WhatsApp (opcional)</span>
              <textarea
                rows={2}
                maxLength={300}
                value={l.mensagemPedido || ""}
                onChange={(e) => setLoja("mensagemPedido")(e.target.value)}
                placeholder="Olá! Vim pelo catálogo online e gostaria de confirmar a disponibilidade destes itens:"
                className="w-full rounded-lg border border-zinc-300 bg-white px-3 py-2 text-sm text-zinc-900 outline-none placeholder:text-zinc-400 focus:border-teal-600 focus:ring-2 focus:ring-teal-600/15"
              />
            </label>
          </div>
        </div>
      </section>

      {/* 3. EXIBIÇÃO E ATACADO */}
      <section className="rounded-xl border border-zinc-200 bg-white p-6 shadow-[0_1px_2px_rgba(15,23,42,0.03)]">
        <div className="mb-5 flex items-center gap-2.5">
          <div className="grid h-9 w-9 place-items-center rounded-lg border border-zinc-200 bg-zinc-50 text-zinc-700">
            <SlidersHorizontal className="h-4 w-4" />
          </div>
          <div>
            <h3 className="text-sm font-semibold text-zinc-900">Exibição e atacado</h3>
            <p className="text-xs text-zinc-500">Controle rápido de preços, estoque zerado e mínimo para atacado.</p>
          </div>
        </div>

        <div className="grid gap-3 sm:grid-cols-2">
          <Alternar
            rotulo="Mostrar preços no catálogo"
            ajuda="Desligue se quiser exibir apenas as peças para consulta no WhatsApp."
            valor={l.mostrarPrecos !== false}
            onChange={setLoja("mostrarPrecos")}
          />
          <Alternar
            rotulo="Mostrar produtos esgotados"
            ajuda="Quando desligado, peças com estoque zerado ficam ocultas automaticamente."
            valor={Boolean(l.mostrarEsgotados)}
            onChange={setLoja("mostrarEsgotados")}
          />
        </div>

        <div className="mt-4 max-w-xs">
          <CampoTexto
            rotulo="Mínimo de peças para preço de atacado"
            valor={String(rascunho.atacado?.minPecas ?? 6)}
            onChange={setAtacadoMin}
            maxLength={3}
            tipo="number"
            ajuda="Usado no aviso e na tabela de atacado do catálogo."
          />
        </div>
      </section>
    </div>
  );
}
