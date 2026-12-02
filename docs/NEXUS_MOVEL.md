# Nexus Móvel — consulta de produtos pelo celular

Fase 1 do "Nexus móvel": o celular da loja consulta o mesmo banco do PDV, pelo Wi-Fi,
sem internet. Serve para responder rápido no salão: *quanto custa, tem em estoque, em quais
tamanhos?*

## Como funciona

São duas peças, e nenhuma delas é um aplicativo para instalar na loja de aplicativos:

1. **`NexusMovel.exe`** — um servidor local que roda no computador da loja (Kestrel, porta
   `5123` por padrão). Ele lê o banco SQLite do Nexus e responde na rede local. **Não grava
   nada**: é somente leitura.
2. **A tela do celular** — HTML/CSS/JS embutido dentro do próprio executável e aberto no
   navegador do aparelho (`http://<ip-do-pc>:5123`). Dá para "Adicionar à tela de início" e
   usar como um aplicativo.

A tela vai embutida no executável (recursos do assembly), então não existe pasta de site
para perder, copiar errado ou ficar desatualizada. Nada sai para a internet: o celular fala
direto com o computador da loja.

## Como usar

No computador da loja (o mesmo que roda o Nexus):

```
NexusMovel.exe
```

A janela mostra os endereços e o PIN:

```
  NEXUS MOVEL  1.2.8
  ---------------------------------------------------------
  Banco: C:\Users\...\AppData\Local\NexusLS\nexus.db

  No celular (na mesma rede Wi-Fi), abra:
    http://192.168.0.4:5123

  PIN: 481902
```

No celular, digite o endereço no navegador e informe o PIN uma vez. O aparelho guarda o PIN
e entra sozinho nas próximas vezes. O botão **Sair** apaga o PIN do celular.

### Opções

| Opção | Para que serve |
|---|---|
| `--banco <arquivo>` | Usa outro banco (padrão: `%LOCALAPPDATA%\NexusLS\nexus.db`). |
| `--porta <número>` | Muda a porta (padrão `5123`). |
| `--pin <6 dígitos>` | Define um PIN fixo para o celular. |
| `--novo-pin` | Gera um PIN novo; os celulares já conectados pedem de novo. |
| `--ajuda` | Mostra a lista de opções. |

### Firewall

Na primeira vez, o Windows pode perguntar se libera o `NexusMovel.exe`. Se o celular não
abrir a página, libere a porta (PowerShell **como administrador**):

```powershell
netsh advfirewall firewall add rule name="Nexus Movel" dir=in action=allow protocol=TCP localport=5123
```

Confira também se o celular está no **mesmo Wi-Fi** do computador (rede de convidados
costuma isolar os aparelhos).

## O que dá para consultar

A ordem é a mesma do PDV — o celular nunca discorda do caixa:

1. **Código do tamanho** (referência + número): `10192` abre a camisa 1019 já no tamanho M.
2. **Referência** exata: `1402` abre a bermuda com a grade inteira.
3. **Código de barras / código interno** exato (leitor USB/Bluetooth ou digitado).
4. **Nome (ou parte dele)**: um resultado abre o produto; vários viram sugestões para tocar.

Na tela aparecem foto (quando existe), preço de varejo, atacado (quando diferente), estoque
total, selo de estoque baixo/esgotado e a grade de tamanhos com o estoque de cada um. Tocar
num tamanho mostra o código que a etiqueta imprime, com botão **Copiar**.

Há também um histórico curto das últimas consultas **no próprio celular** (não no banco).

## Aba Vendas

Ao lado de **Produtos**, a aba **Vendas** mostra, para **Hoje**, **7 dias** ou **Mês** (do dia 1
até hoje), com comparação com o período anterior do mesmo tamanho:

- total vendido, nº de vendas, peças e ticket médio (com a variação em %);
- total por forma de pagamento;
- os 5 produtos mais vendidos (peças e valor);
- **pesquisa por referência ou produto**: unidades e valor vendidos no período, por tamanho,
  e as últimas vendas (até 30).

A regra é a do PDV: usa `ResumoVendasService`/`ResumoVendas` do Core (a mesma da tela de
Desempenho de vendas), então o celular não discorda do computador. Vendas canceladas ficam fora
dos totais (aparecem só como contagem). Valores já trazem o desconto/acréscimo rateado.

Endpoints (somente `GET`, atrás do mesmo PIN de `/api`; sem PIN = 401):

| Rota | Parâmetros | Resposta |
|---|---|---|
| `/api/vendas/resumo` | `periodo=hoje\|semana\|mes` | totais com comparativo, formas, mais vendidos |
| `/api/vendas/busca` | `periodo=...&texto=<2 a 60 caracteres>` | unidades, valor, tamanhos, últimas vendas |

Período desconhecido ou ausente, e texto curto demais, respondem **400** com `{"erro": ...}`.

Privacidade: nenhuma rota de vendas devolve nome de cliente, vendedor/operador, custo ou lucro.
No navegador, tudo que vem do banco é escrito com `textContent` (`wwwroot/vendas.js`), nunca
como HTML.

## Aba Painel (Painel do dono)

Ao lado de **Produtos** e **Vendas**, a aba **Painel** dá um resumo rápido do dia para o dono
acompanhar a loja pelo celular:

- **Caixa**: indica se o caixa está aberto (e desde quando) ou fechado;
- **Vendas de hoje**: total vendido, comparação percentual com ontem, nº de vendas, peças,
  ticket médio e canceladas;
- **Contas a pagar**: total atrasado e a vencer nos próximos 7 dias, com lista resumida;
- **Crediário (a receber)**: totais agregados de dívida total e vencida (sem nome de clientes);
- **Estoque baixo**: contagem de produtos abaixo do mínimo e os 5 mais críticos;
- **Últimos 7 dias**: vendas e valor de cada dia.

Usa o mesmo `InicioService` do computador (somente leitura, mesmas regras de estoque mínimo e
dívida FIFO). Endpoint: `GET /api/painel` (atrás do mesmo PIN de `/api`; sem PIN = 401; sem
nomes de clientes, contrapartes nem funcionários). A tela usa apenas `textContent`
(`wwwroot/painel.js`), sem `innerHTML`.

## Aba Contagem (conferência de estoque)

Quarta aba, ao lado de Painel. Serve para contar as peças andando pela loja:

1. Bipe ou digite o código; aparece a grade com o estoque de cada tamanho "no sistema".
2. Digite a quantidade contada de cada tamanho e toque em **Salvar contagem**. Dá para contar vários produtos.
3. **Gerar planilha** cria um arquivo `.csv` no computador, em `%LOCALAPPDATA%\NexusLS\contagens-movel\`, e zera a lista do celular.
4. No computador, em **Planilhas > Contagem**, importe esse arquivo. É a mesma importação de sempre: mostra o que vai mudar e **não grava** o que mudou no sistema depois da contagem (uma venda, por exemplo).

**A contagem não muda o estoque.** O celular não grava no banco da loja: a contagem fica num arquivo próprio (`contagem-movel.json`) e só o computador aplica. O "no sistema" é o estoque no momento da primeira contagem de cada tamanho.

Endpoints (atrás do PIN): `GET /api/contagem`, `POST /api/contagem` (`{produtoId, tamanhos:[{tamanho, contado}]}`, de 0 a 100.000 por tamanho), `POST /api/contagem/limpar`, `POST /api/contagem/finalizar`.

## Câmera

A câmera tem dois caminhos, porque navegador não entrega câmera ao vivo em página HTTP fora
de `localhost`:

- **Leitura ao vivo** (`BarcodeDetector` do navegador): só funciona quando a página é
  considerada segura — acesso por `localhost` ou por HTTPS.
- **Foto** (o caminho normal no Wi-Fi, por HTTP): o botão abre a câmera do sistema pelo
  `<input capture>`, tira a foto e o código é decodificado no próprio aparelho com o
  **ZXing** (biblioteca incluída em `wwwroot/vendor/`, Apache-2.0, licença em
  `LICENSE-zxing.txt`).

Para leitura ao vivo no celular seria preciso HTTPS com certificado aceito pelo aparelho —
fica para uma fase seguinte. Enquanto isso, leitor Bluetooth/USB no campo de código
funciona sempre, e é o caminho mais rápido no balcão.

## Segurança

- **O banco da loja é só leitura**: o servidor não cria, não altera e não apaga nada nele. Nem a configuração
  padrão da loja ele cria (lê a tabela direto). A única coisa que ele grava é a contagem de estoque, em arquivo próprio (veja a aba Contagem).
- **PIN de 6 dígitos**: comparado em tempo constante. Depois de 8 erros do mesmo aparelho,
  aquele IP fica bloqueado por 60 segundos.
- O PIN fica em `%LOCALAPPDATA%\NexusLS\movel.json` (junto com a porta). Nada de senha em
  texto no repositório.
- A API não é guardada em cache (`no-store`) e a tela usa CSP restritiva; o servidor não
  anuncia a versão do Kestrel no cabeçalho.
- O caminho da foto é resolvido com `Path.GetFileName`, então um nome estranho no banco não
  consegue apontar para fora da pasta de fotos.

O PIN não substitui a segurança da rede: ele evita que qualquer pessoa na mesma rede veja
preços e estoque, mas quem tem o PIN vê o que o celular vê. Para uso na loja é o suficiente.

## Testes

```
dotnet test tests\NexusLS.Movel.Tests\NexusLS.Movel.Tests.csproj -c Release
```

A suíte cobre a aba Vendas (401 sem PIN, resumo correto com comparação e canceladas fora,
busca por referência/nome, período inválido = 400, sem dado pessoal na resposta) e a regra de consulta (código de tamanho, referência, código de barras, nome,
produto desativado, preço de atacado) e o servidor HTTP de verdade (401 sem PIN, PIN errado,
saúde com o nome da loja, produto com tamanho marcado, sugestões, tela e assets embutidos,
foto ausente). Roda no CI junto com as outras suítes.

## Publicação

O `NexusMovel.exe` entra no `publicar-tudo.ps1` junto com o PDV, o atualizador, o BarTender e
o instalador: a release passa a trazer o executável e o `.sha256` dele. Para gerar sozinho,
na raiz:

```powershell
dotnet publish src/NexusLS.Movel -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publicar_movel
```

O executável sai em `publicar_movel\NexusMovel.exe` e não precisa do .NET instalado no
computador da loja. A versão do projeto fica no `NexusLS.Movel.csproj`; no release, o
`publicar-tudo.ps1` grava a versão pedida dentro do executável.

## Limitações conhecidas (fase 1)

- Só consulta. Não dá baixa, não reserva, não vende. Vendas: só resumo e pesquisa, sem período
  personalizado.
- A tela abre no navegador; não é um app nativo. "Adicionar à tela de início" resolve o
  visual, mas o ícone só fica completo com HTTPS (o manifest é lido, o service worker não
  registra em HTTP).
- Leitura ao vivo da câmera só em `localhost`/HTTPS (veja acima).
- O servidor precisa estar aberto no computador da loja. Se ele fecha, o celular mostra
  "sem resposta".

## Próximas fases (ideias, não compromisso)

1. **HTTPS local** com certificado confiável no celular, para câmera ao vivo e instalação
   completa como PWA.
2. **Consultar preço e etiqueta**: reimprimir etiqueta do tamanho pelo celular.
3. ~~**Conferência de estoque**~~: feita como aba Contagem (a contagem vira planilha e o computador aplica).
4. **Embutir o servidor no Nexus**: abrir e fechar junto com o PDV, sem segunda janela.

## App Android "Nexus Mobile" (instalação e atualização)

- **Instalar**: no celular, abra `https://github.com/Lukkzz11/Nexus-LS---Update/releases/latest/download/NexusMobile.apk`, baixe e instale (o Android pede para liberar "Instalar apps desconhecidos" para o navegador, uma vez). O app antigo "Nexus Móvel" de teste tem outro identificador: desinstale-o.
- **Atualizar**: ao abrir, o app consulta o último release do GitHub (o mesmo repositório do Nexus). Se houver versão maior, pergunta, baixa o `NexusMobile.apk`, confere o SHA-256 e abre o instalador do Android. Só baixa de endereços HTTPS do GitHub.
- **Versão**: a mesma do Nexus (`publicar-tudo.ps1` passa a versão do release; o código interno é `maior*1.000.000 + menor*1.000 + correção`).
- **Assinatura**: o Android só aceita atualizar se o APK novo tiver a MESMA chave. A chave fica em `%LOCALAPPDATA%\NexusLS\chaves\nexus-mobile.keystore` (senha no arquivo ao lado), fora do repositório. **Faça cópia dessas duas coisas**: se perder, é preciso desinstalar e instalar de novo no celular.

### Parear o Nexus Mobile sem IP (etapa N1)

1. No Nexus do computador: **Conexão com a nuvem > ERP PDV Life > Parear o celular (QR)** (o mesmo Firebase do ERP, onde já estão as vendas e o estoque; o celular só consulta). O QR leva só projeto, chave pública da API e empresa. **Nunca leva senha.**
2. No celular, abra o Nexus Mobile e toque em **Ler QR do Nexus**; depois entre com o e-mail e a senha do seu usuário (o mesmo do ERP).
3. O celular guarda só o token de renovação, no cofre do Android; a senha não é guardada. **Sair e desparear** apaga tudo.
4. A rede da loja (endereço do computador) continua disponível em **Abrir na rede da loja**, mas não é mais obrigatória.

Por enquanto o app só pareia e entra; as telas de leitura da nuvem são a etapa N2.
