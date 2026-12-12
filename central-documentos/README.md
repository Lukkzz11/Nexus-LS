# Central de Documentos

Produto independente (usa só o login Firebase compartilhado). `web/` = React+Vite (vai pro Vercel), `server/` = API Node.

## Vercel (web)
Root Directory: `central-documentos/web`. Variáveis (copiar do .env do Life):
VITE_FIREBASE_API_KEY, VITE_FIREBASE_AUTH_DOMAIN, VITE_FIREBASE_PROJECT_ID, VITE_FIREBASE_STORAGE_BUCKET,
VITE_FIREBASE_MESSAGING_SENDER_ID, VITE_FIREBASE_APP_ID, VITE_FIREBASE_MEASUREMENT_ID, VITE_API_URL (URL da API).
No Firebase Authentication > Settings > Authorized domains, adicione o domínio do Vercel.

## API (server)
Precisa de hospedagem Node contínua (Render/Railway/Fly). Variáveis em `server/.env.example`.

## Documentação completa
Veja [RELATORIO.md](RELATORIO.md) (o que foi feito, variáveis, pendências externas, testes e limitações).
