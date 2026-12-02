# Nexus Móvel: novo visual (escopo)

Aprovado pelo Lucas em 02/12/2026: o visual **A (etiqueta)** com a tela inicial do **C (atalhos)**, mais o botão de WhatsApp. Esboço aprovado: `ideias.html` (A e C), descrito abaixo para não depender dele.

O que muda é **só a tela** (`src/NexusLS.Movel/wwwroot`). Nenhuma rota, regra ou dado novo no servidor. O celular continua sem gravar nada no banco.

## 1. Regras que não podem quebrar

- **CSP** (`ServidorMovel.cs`): `default-src 'self'; style-src 'self'; script-src 'self'`.
  - Nada de `style="..."` dentro de HTML montado em texto (é bloqueado). Larguras de barra e afins: `elemento.style.width = ...` pelo JS (permitido).
  - Nada de fonte, ícone ou script de fora. Ícones em SVG embutido no HTML/JS (`<svg><path d=...>`), fontes do sistema.
- **Segurança do texto**: `vendas.js`, `painel.js` e o novo `inicio.js` montam tudo com `textContent`/`createElement`, **sem `innerHTML`** (há teste para `vendas.js`). `app.js` pode continuar com `innerHTML`, sempre passando por `escapar()`.
- **Testes do Móvel** (`tests/NexusLS.Movel.Tests`) procuram no HTML: `Nexus Móvel`, `manifest.webmanifest`, `aba-vendas`, `aba-btn-painel`, `/painel.js`; e servem `/estilo.css`, `/app.js`, `/vendor/zxing.min.js`, `/manifest.webmanifest`, `/icone-192.png`. **Manter esses ids e arquivos.**
- **IDs usados pelos scripts** continuam: `portao`, `pin`, `entrar`, `pin-erro`, `app`, `status`, `nome-loja`, `sair`, `codigo`, `limpar`, `camera`, `foto`, `sugestoes`, `resultado`, `historico-area`, `historico`, `limpar-historico`, `vendas-resumo`, `vendas-texto`, `vendas-busca`, `painel-atualizado`, `painel-atualizar`, `painel-conteudo`, `contagem-*`, `leitor`, `video`, `fechar-leitor`, `aviso`, `aba-btn-*`, `aba-*`.
- **`sw.js`**: subir `VERSAO` para `nexus-movel-v3` e pôr na `CASCA` todos os arquivos (`/painel.js`, `/contagem.js`, `/inicio.js` faltam hoje).
- **Arquivos novos em `wwwroot` entram sozinhos** no executável (`EmbeddedResource wwwroot\**`).

## 2. Cores e letras

**Trocada em 02/12/2026** pela paleta escolhida pelo Lucas: Ink Black `#000814`, Prussian Blue `#001D3D`, Oxford Navy `#003566`, School Bus Yellow `#FFC300` e Gold `#FFD60A`. Claro: topo `#001D3D`, marca `#003566`, etiqueta `#FFD60A`, ação `#FFC300` com texto `#000814`. Escuro: fundo `#000814`, cartões `#001D3D`, marca `#FFC300`. Os valores abaixo são os da primeira versão.

| Nome | Claro | Escuro | Uso |
|---|---|---|---|
| `--fundo` | `#e8eef0` | `#0d1a1f` | fundo da tela |
| `--cartao` | `#ffffff` | `#15262d` | cartões, campo, barra de baixo |
| `--texto` | `#0e2a33` | `#e6f0f2` | texto |
| `--suave` | `#5b7079` | `#8fa6ae` | texto de apoio |
| `--marca` | `#0f4c5c` | `#5fb3c7` | topo, botão principal, aba ativa, tamanho escolhido |
| `--etiqueta` | `#ffd84d` | `#ffd84d` | cartão do preço (texto `#14222a` nos dois temas) |
| `--acao` | `#ff5a36` | `#ff6a4a` | botão grande "Ler código" do Início e avisos de dinheiro vencido |
| `--ok` / `--erro` | `#1f8a5b` / `#c2410c` | `#4cc38a` / `#ff8a6b` | selos, variação ▲▼ |

- Tema segue o celular (`prefers-color-scheme`). `theme-color` e `manifest` passam para `#0f4c5c`.
- Letra: `system-ui, "Segoe UI", Roboto, sans-serif`. Números de preço: `"Roboto Condensed", "sans-serif-condensed", Bahnschrift, system-ui` em peso 800, com `font-variant-numeric: tabular-nums`.
- Sem rótulos em MAIÚSCULAS com espaçamento (tirar o `text-transform: uppercase` de `.preco-rotulo` e `.titulo-linha h2`).
- Raio: 14px em cartões, 10px em botões e tamanhos, etiqueta com `6px 6px 18px 18px`.

## 3. Estrutura geral

```
┌ topo (cor --marca) ─────────────┐
│ Life Surf            ● conectado │  ← nome-loja + status; "Sair" vai para o Início (rodapé)
├──────────────────────────────────┤
│  conteúdo da aba (rola)          │
│                                  │
├──────────────────────────────────┤
│ Início Produtos Vendas Painel Contagem │ ← barra fixa embaixo, ícone + nome
└──────────────────────────────────┘
```

- A barra de cima com 4 botões (`nav.abas`) sai; os mesmos botões (`aba-btn-*`) vão para uma **barra fixa embaixo** com 5 itens e ícone SVG (Início, Produtos, Vendas, Painel, Contagem), respeitando `env(safe-area-inset-bottom)`. Aba ativa: cor `--marca` e texto em negrito. Alvos de toque de pelo menos 48px.
- `main` ganha `padding-bottom` para o conteúdo não ficar atrás da barra.
- A troca de abas hoje fica em `vendas.js` (`mostrarAba`). Mover para `app.js` e expor `window.NexusMovel.mostrarAba(nome)`, incluindo `"inicio"`. A aba que abre ao entrar é **Início**.
- Espaço entre cartões: corrigir os blocos colados de Vendas e Painel (os `.bloco` ficam soltos no `main` e no `#painel-conteudo` sem `gap`). Usar `display:grid; gap:12px` nos contêineres `#vendas-resumo`, `#vendas-busca`, `#painel-conteudo`, `.kpis`.

## 4. Telas

### Início (nova: `<main id="aba-inicio">` + `inicio.js`)
Dados de `GET /api/painel` (já existe; não criar rota).
1. "Vendido hoje" (texto pequeno) e o total grande (`vendasHoje.totalCentavos`), embaixo "N vendas, N peças" e a variação contra ontem.
2. Botão grande `--acao`, largura toda: **Ler código de um produto** → vai para Produtos e abre a câmera (mesmo que o botão `camera`).
3. Quatro atalhos em grade 2×2 (cartões com ícone): **Consultar preço** (Produtos, foco no campo), **Contar estoque** (Contagem), **Vendas**, **Crediário** (Painel).
4. Avisos, só quando houver: crediário vencido (`crediario.dividaVencidaCentavos > 0`: "R$ X vencidos · N clientes com atraso"), contas atrasadas, estoque baixo. Faixa com borda à esquerda `--acao`; tocar leva ao Painel.
5. Caixa: "Caixa aberto desde HH:MM" ou "Caixa fechado", linha discreta.
6. Rodapé discreto: "Sair deste aparelho" (o `sair` atual).
- Sem conexão: mensagem "Sem resposta do computador da loja. Confira se o NexusMovel está aberto e se o celular está no mesmo Wi-Fi." com botão **Tentar de novo**.

### Produtos (`app.js`, função `produtoHtml`)
- Campo de busca num cartão branco com o botão **Ler código** (cor `--marca`) dentro, à direita (o botão `camera` vai para dentro do `.campo`; `limpar` continua).
- **Etiqueta** (cartão `--etiqueta`, com o "furo" redondo no topo, feito com pseudo-elemento): nome, "Ref. 828 · Short", preço de varejo bem grande (reais grandes, centavos em `<sup>`), "Atacado R$ 35,00" embaixo quando houver.
- Foto: se houver, aparece acima da etiqueta, largura toda, proporção 4:3, cantos arredondados. **Se não houver, não mostra nada** (tirar o quadrado vazio).
- Selo de estoque logo abaixo da etiqueta (`Sem estoque`, `Estoque baixo: N`, `N em estoque`). Quando `venderSemBaixa`, o texto passa a ser "Vende sem baixar estoque" (o atual "Sem controle de estoque" confunde quando há quantidades na grade).
- **Tamanhos e peças**: grade de 4 colunas, cartão branco por tamanho com o nome grande e a quantidade pequena. Escolhido: fundo `--marca`, texto branco. Até 2 peças: quantidade em laranja (`--acao`). Esgotado: nome riscado e opaco.
- Código do tamanho escolhido e **Copiar** continuam embaixo da grade.
- **Mandar no WhatsApp** (novo, botão secundário embaixo da grade): abre `https://wa.me/?text=` com o texto abaixo, codificado com `encodeURIComponent`; o vendedor escolhe o contato no WhatsApp. Nada é enviado sozinho.
  ```
  {nome} (Ref. {ref})
  R$ {varejo}
  Tamanhos disponíveis: P, M, G, GG
  ```
  Só os tamanhos com estoque maior que zero (ou todos, se `venderSemBaixa`). Sem estoque nenhum: "Sem estoque no momento". Sem foto, sem nome da loja, sem dado de cliente.
- "Consultas de agora" vira "Consultados agora", sem maiúsculas.

### Vendas (`vendas.js`)
- Períodos (Hoje, 7 dias, Mês) num controle segmentado (uma faixa só, opção ativa em `--marca`), não três botões soltos.
- Total vendido em destaque grande; Vendas, Peças e Ticket médio em linha de 3 colunas menores.
- Variação: "▲ 12% contra ontem" (ou "contra os 7 dias anteriores" / "contra o mês anterior"); sem o "(antes: ...)" longo, que vai para uma linha `small` só quando couber.
- Formas de pagamento e Mais vendidos: listas com barra fina proporcional ao valor (`style.width` pelo JS), como as barras do esboço B.
- Busca por referência: igual, com o novo campo.

### Painel (`painel.js`)
- Mesma linguagem do Início, mais completa: caixa, vendas hoje, contas a pagar, crediário, estoque baixo, últimos 7 dias.
- Últimos 7 dias: barras verticais simples (7 colunas, altura proporcional, dia embaixo e valor ao tocar), feitas com `div` e `style.height`.
- Linhas atrasadas e vencidas em `--erro`, sem a palavra em maiúsculas ("Atrasada · 03/12").

### Contagem (`contagem.js`)
- Mesmo campo e mesma grade de tamanhos de Produtos, com botões **−** e **+** por tamanho.
- Lista do que foi contado com barras (contado contra estoque do sistema, quando o dado vier na resposta; se não vier, só os números).
- **Gerar planilha** em `--marca`, largura toda; **Limpar contagem** como link com confirmação.

### Portão do PIN
- Fundo `--marca`, cartão branco no centro, marca "N" na cor `--etiqueta` com texto `--marca`, campo de PIN grande, botão **Entrar**.

### App Android (`src/NexusLS.Android`, telas MAUI de início, QR e login)
- Só cores e textos para combinar (`--marca` `#0f4c5c`, botão principal `--acao`). Fica para depois das telas web, numa etapa à parte, porque não dá para ver no emulador deste computador.

## 5. Como conferir

1. `dotnet build NexusLS.slnx` e `dotnet test tests/NexusLS.Movel.Tests` (todos passando; os outros dois só se mexer fora de `wwwroot`).
2. Fotos em tamanho de celular (402×874, escala 2), claro e escuro, de: PIN, Início, Produtos (ref. 828), Vendas (Hoje e Mês), Painel, Contagem com 2 itens, e o texto do WhatsApp. Usar uma **cópia** do banco, nunca o `nexus.db` real aberto para escrita. Há um servidor de apoio e um script de fotos na pasta temporária da sessão (`h/` e `fotos.js`); se sumirem, refazer: um projeto que referencia `NexusLS.Movel` e chama `ServidorMovel.IniciarAsync(fabrica, "123456", 0, "http://127.0.0.1:5987", pastaDosDados: ...)`, e o Edge sem janela com `--remote-debugging-port`.
3. Mandar as fotos ao Lucas **antes** de publicar. Depois do OK: commit e release completa (`publicar-tudo.ps1`), e atualizar `PLANO_UNICO.md`.

## 6. Fora deste escopo

Venda e etiqueta pelo celular, dados pela nuvem fora do Wi-Fi (etapa N2), alterar estoque ou cadastro pelo celular.
