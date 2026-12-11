// Página SÓ de desenvolvimento (fora do build de produção): fila de envio sem login, para os testes.
import EnviarArquivos from "../components/EnviarArquivos";
export default function DevFila() { return <div style={{ padding: 16 }}><EnviarArquivos podeEnviar /></div>; }
