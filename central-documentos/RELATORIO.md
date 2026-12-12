# Central Inteligente de Documentos — Relatório final

Produto independente (não é módulo do ERP Life nem do Nexus). Usa o projeto Firebase existente `pdv---lifesurf` (Auth + Firestore) apenas com coleções próprias `documentos_*`.

## 1. O que foi construído
| Etapa | Entrega |
|---|---|
| 1 | Estrutura web (React+TS+Vite) e API (Node+TS), login e-mail/senha e Google, rotas protegidas |
| 2 | OAuth do Google Drive independente (escopo `drive.file`), token cifrado no servidor, escolha da pasta principal pelo Picker |
| 3 | Upload PDF/JPG/PNG/WEBP validado por conteúdo, hash SHA-256, envio idempotente e conferido por MD5 |
| 4 | Câmera e scanner: recorte automático, correção de perspectiva, modos de contraste, giro, PDF de várias páginas |
| 5 | IA trocável (Claude ou Gemini): classifica, extrai dados, sugere nome; nunca inventa dado |
| 6 | Pastas reais do Drive (IDs), sugestão de destino, regras por tipo, criação autorizada, tela de conferência |
| 7 | Histórico com filtros/busca, reenvio sem duplicar, registro de operações, limite de requisições |
| 8 | PWA (manifest, ícones, service worker), testes de fluxo e validação visual |

## 2. Como cada parte funciona
- **Envio:** nada vai ao Drive sem confirmação na tela de conferência. O histórico só marca "enviado" depois que o Drive devolve o arquivo e o MD5 confere. O id do registro é `uid_sha256`, então o mesmo arquivo nunca gera duas cópias; falhas podem ser repetidas (máx. 5 tentativas). Envio parado por mais de 2 min aparece como "interrompido".
- **IA:** interface `ProvedorIA` com Anthropic e Gemini. Dado ilegível ou ausente vira `null`; data inválida, valor negativo e categoria desconhecida são descartados ("outros", confiança baixa). O prompt manda ignorar instruções dentro do documento. Limite por usuário (`IA_LIMITE_POR_HORA`, padrão 40).
- **Nome:** modelo por categoria (ex.: `NF_Fornecedor_2026-12-11.pdf`), campos ausentes omitidos, caracteres de caminho removidos. Sempre editável.
- **Destino:** regra do usuário > pasta de nome parecido (a mais específica) > pasta principal. O servidor só aceita IDs de pastas que o app conhece.
- **Segurança:** token do Drive cifrado (AES-256-GCM) só no servidor; navegador recebe apenas um token curto para o Picker. `documentos_usuarios` é fechada ao cliente; histórico/pastas/operações só leitura do dono; escrita só pelo servidor. Cabeçalhos `nosniff`, `no-store`, limite de 120 req/min/usuário. O service worker não guarda `/api` nem documentos.

## 3. Integrações
Firebase Auth/Firestore (projeto existente), Google Drive API v3 + Google Picker, Anthropic Messages API ou Gemini API.

## 4. Autorizações externas pendentes (ação sua)
1. **Hospedar a API** Node (Render/Railway/Fly; Vercel serverless limita uploads a ~4,5 MB) e definir `VITE_API_URL` no Vercel.
2. **Google Cloud:** cliente OAuth (Drive API e Picker API ativadas), `GOOGLE_REDIRECT_URI` apontando para a API, chave `GOOGLE_PICKER_API_KEY`.
3. **Conta de serviço Firebase** (`FIREBASE_SERVICE_ACCOUNT_JSON`) para a API.
4. **Chave de IA** (`ANTHROPIC_API_KEY` ou `GEMINI_API_KEY`).
5. **Mesclar `firebase/firestore.documentos.rules`** nas regras do Life (não publicar sozinho: sobrescreveria as regras do ERP).
6. Domínio do site em Firebase > Authorized domains (já feito para `central-documentos-gamma.vercel.app`).

## 5. Variáveis de ambiente
Web: `VITE_FIREBASE_API_KEY, _AUTH_DOMAIN, _PROJECT_ID, _STORAGE_BUCKET, _MESSAGING_SENDER_ID, _APP_ID, _MEASUREMENT_ID`, `VITE_API_URL`.
API: `PORT, WEB_ORIGIN, FIREBASE_PROJECT_ID, FIREBASE_SERVICE_ACCOUNT_JSON, GOOGLE_CLIENT_ID, GOOGLE_CLIENT_SECRET, GOOGLE_REDIRECT_URI, GOOGLE_PICKER_API_KEY, TOKEN_ENC_KEY, IA_PROVEDOR, ANTHROPIC_API_KEY, IA_MODELO, GEMINI_API_KEY, IA_LIMITE_POR_HORA, API_LIMITE_POR_MINUTO` (ver `server/.env.example`).

## 6. Testes e resultados
- Servidor (`cd server && npm test`): **39 de 39** passam (criptografia, state assinado, validação de arquivo, scanner, IA com provedores simulados, sugestão de pasta, histórico/filtros).
- Web (`cd web && npx playwright test`): **18 de 18** passam (login/rotas protegidas, câmera falsa → PDF de 2 páginas, recorte/modos/giro, fila com IA simulada, conferência, pastas/regras/criação com confirmação, histórico e reenvio, fluxo completo, PWA, sem estouro horizontal em 390 px e 1280 px).
- Build de produção sem as páginas `/dev/*`. Capturas em `web/test-results/`.

## 7. Limitações
- **Nada foi testado contra Google Drive, Picker ou IA reais** (faltam as credenciais acima): OAuth, upload real, MD5 real e qualidade da leitura da IA estão cobertos só por testes com respostas simuladas.
- Com `drive.file`, o app só enxerga pastas que criou ou que você escolheu no Picker; pastas antigas precisam ser adicionadas para evitar duplicatas.
- O app não guarda cópia dos arquivos: reenviar uma falha exige escolher o mesmo arquivo de novo (conferido por hash).
- Prévia de PDF depende do visualizador do navegador. Offline, o PWA só abre a casca; análise e envio exigem internet.
- Service worker e instalação do PWA só validados pelo manifest/ícones/código; não instalei em um aparelho.
- Ícones do PWA são provisórios (gerados por script).
