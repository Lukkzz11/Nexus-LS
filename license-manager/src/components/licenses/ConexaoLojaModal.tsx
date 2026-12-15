import React, { useEffect, useState } from "react";
import { X, Cloud, KeyRound } from "lucide-react";
import { Licenca } from "../../types";
import { licencaTemConexaoLoja, salvarConexaoLoja, removerConexaoLoja } from "../../services/licenseService";

interface Props {
  isOpen: boolean;
  onClose: () => void;
  licenca: Licenca | null;
}

/** Guarda o Firebase da loja dentro da licença, cifrado. A senha é digitada aqui e nunca fica visível depois. */
export const ConexaoLojaModal: React.FC<Props> = ({ isOpen, onClose, licenca }) => {
  const [projectId, setProjectId] = useState("");
  const [apiKey, setApiKey] = useState("");
  const [email, setEmail] = useState("");
  const [senha, setSenha] = useState("");
  const [bucket, setBucket] = useState("");
  const [jaTem, setJaTem] = useState(false);
  const [salvando, setSalvando] = useState(false);
  const [erro, setErro] = useState<string | null>(null);
  const [ok, setOk] = useState<string | null>(null);

  useEffect(() => {
    if (!isOpen || !licenca) return;
    setProjectId(""); setApiKey(""); setEmail(""); setSenha(""); setBucket(""); setErro(null); setOk(null);
    licencaTemConexaoLoja(licenca.id).then(setJaTem).catch(() => setJaTem(false));
  }, [isOpen, licenca]);

  if (!isOpen || !licenca) return null;

  const salvar = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!projectId.trim() || !apiKey.trim() || !email.includes("@") || !senha) {
      setErro("Preencha o id do projeto, a chave da API, o e-mail e a senha.");
      return;
    }
    setSalvando(true); setErro(null);
    try {
      await salvarConexaoLoja(licenca.id, licenca.codigoFormatado || licenca.id, { projectId, apiKey, email, senha, bucket });
      setSenha(""); setJaTem(true);
      setOk("Pronto. O computador desta licença se conecta sozinho ao abrir o Nexus.");
    } catch (err: any) {
      setErro(err.message || "Não foi possível gravar na licença.");
    } finally {
      setSalvando(false);
    }
  };

  const remover = async () => {
    setSalvando(true); setErro(null);
    try { await removerConexaoLoja(licenca.id); setJaTem(false); setOk("Conexão removida da licença."); }
    catch (err: any) { setErro(err.message || "Não foi possível remover."); }
    finally { setSalvando(false); }
  };

  const campo = "w-full px-3 py-2 text-sm border border-slate-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-blue-500/30";
  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-900/60 backdrop-blur-xs">
      <div className="relative w-full max-w-md bg-white rounded-xl shadow-xl border border-slate-200 overflow-hidden">
        <div className="flex items-center justify-between px-6 py-4 border-b border-slate-100">
          <div className="flex items-center gap-2.5">
            <div className="p-2 rounded-lg bg-sky-50 text-sky-600"><Cloud className="w-5 h-5" /></div>
            <div>
              <h3 className="text-base font-bold text-slate-900">Firebase da loja</h3>
              <p className="text-xs text-slate-400">Guardado dentro da licença de {licenca.clienteNome}</p>
            </div>
          </div>
          <button onClick={onClose} disabled={salvando} className="text-slate-400 hover:text-slate-600 rounded-lg p-1"><X className="w-5 h-5" /></button>
        </div>
        <form onSubmit={salvar}>
          <div className="p-6 space-y-3">
            {jaTem && <div className="p-3 text-xs font-medium text-emerald-700 bg-emerald-50 border border-emerald-200 rounded-lg">Esta licença já tem uma conexão guardada. Preencha de novo só se quiser trocar.</div>}
            {erro && <div className="p-3 text-xs font-medium text-red-700 bg-red-50 border border-red-200 rounded-lg">{erro}</div>}
            {ok && <div className="p-3 text-xs font-medium text-emerald-700 bg-emerald-50 border border-emerald-200 rounded-lg">{ok}</div>}
            <label className="block text-xs font-semibold text-slate-700">Id do projeto Firebase
              <input className={campo} value={projectId} onChange={(e) => setProjectId(e.target.value)} placeholder="minha-loja-1a2b3" autoComplete="off" />
            </label>
            <label className="block text-xs font-semibold text-slate-700">Chave da API (Web API Key)
              <input className={campo} value={apiKey} onChange={(e) => setApiKey(e.target.value)} autoComplete="off" />
            </label>
            <label className="block text-xs font-semibold text-slate-700">Bucket do Storage (opcional)
              <input className={campo} value={bucket} onChange={(e) => setBucket(e.target.value)} placeholder="deixe vazio para o padrão" autoComplete="off" />
            </label>
            <label className="block text-xs font-semibold text-slate-700">E-mail do login da licença
              <input className={campo} type="email" value={email} onChange={(e) => setEmail(e.target.value)} autoComplete="off" />
            </label>
            <label className="block text-xs font-semibold text-slate-700">Senha
              <input className={campo} type="password" value={senha} onChange={(e) => setSenha(e.target.value)} autoComplete="new-password" />
            </label>
            <p className="flex gap-1.5 text-[11px] text-slate-400"><KeyRound className="w-3.5 h-3.5 shrink-0" />Os dados são cifrados com a chave desta licença antes de ir para a nuvem. A senha nunca aparece de novo.</p>
          </div>
          <div className="flex items-center justify-between gap-2 px-6 py-4 border-t border-slate-100 bg-slate-50">
            {jaTem ? <button type="button" onClick={remover} disabled={salvando} className="text-xs font-semibold text-rose-600 hover:underline">Remover da licença</button> : <span />}
            <div className="flex gap-2">
              <button type="button" onClick={onClose} disabled={salvando} className="px-4 py-2 text-sm font-medium text-slate-600 hover:bg-slate-100 rounded-lg">Fechar</button>
              <button type="submit" disabled={salvando} className="px-4 py-2 text-sm font-semibold text-white bg-blue-600 hover:bg-blue-700 rounded-lg disabled:opacity-50">{salvando ? "Gravando…" : "Guardar na licença"}</button>
            </div>
          </div>
        </form>
      </div>
    </div>
  );
};
