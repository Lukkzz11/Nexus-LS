import { useState, type FormEvent } from "react";
import { mensagemErro, useAuth } from "../lib/auth";
import { ehApp, enderecoSalvo, salvarEnderecoApi } from "../lib/nativo";

export default function Login() {
  const { entrarEmail, entrarGoogle, recuperarSenha } = useAuth();
  const [email, setEmail] = useState("");
  const [senha, setSenha] = useState("");
  const [erro, setErro] = useState("");
  const [info, setInfo] = useState("");
  const [ocupado, setOcupado] = useState(false);
  const [servidor, setServidor] = useState(enderecoSalvo());

  async function executar(f: () => Promise<void>) {
    setErro(""); setInfo(""); setOcupado(true);
    try { await f(); } catch (e) { setErro(mensagemErro(e)); } finally { setOcupado(false); }
  }
  const enviar = (ev: FormEvent) => { ev.preventDefault(); void executar(() => entrarEmail(email, senha)); };
  const recuperar = () => {
    if (!email.trim()) { setErro("Digite seu e-mail para receber o link de recuperação."); return; }
    void executar(async () => { await recuperarSenha(email); setInfo("Enviamos um link de recuperação para o seu e-mail."); });
  };

  return (
    <div className="login">
      <form className="login-cartao" onSubmit={enviar}>
        <div className="marca"><span className="marca-ponto" />Central de Documentos</div>
        <h1>Entrar</h1>
        <p className="suave">Use a mesma conta do Life e do Nexus.</p>
        <label>E-mail
          <input type="email" autoComplete="username" required value={email} onChange={(e) => setEmail(e.target.value)} />
        </label>
        <label>Senha
          <input type="password" autoComplete="current-password" required value={senha} onChange={(e) => setSenha(e.target.value)} />
        </label>
        {erro && <p className="erro" role="alert">{erro}</p>}
        {info && <p className="ok" role="status">{info}</p>}
        <button className="btn-primario" disabled={ocupado}>{ocupado ? "Entrando…" : "Entrar"}</button>
        {!ehApp && <button type="button" className="btn-secundario" disabled={ocupado} onClick={() => void executar(entrarGoogle)}>Entrar com Google</button>}
        <button type="button" className="btn-texto" onClick={recuperar}>Esqueci minha senha</button>
        {ehApp && (
          <details>
            <summary className="suave">Endereço do servidor</summary>
            <label>Servidor (https://…)<input inputMode="url" value={servidor} onChange={(e) => setServidor(e.target.value)} /></label>
            <button type="button" className="btn-secundario" onClick={() => { try { setServidor(salvarEnderecoApi(servidor)); setInfo("Endereço do servidor salvo."); setErro(""); } catch (e) { setErro((e as Error).message); } }}>Salvar endereço</button>
          </details>
        )}
      </form>
    </div>
  );
}
