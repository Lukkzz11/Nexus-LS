# Plano único do Nexus LS

Conferido em 02/12/2026, na versão publicada 1.2.126 (pelos commits e releases; nada foi testado na loja nem lido no banco nesta conferência). Reúne os planos que existiam (ajustes de novembro, próxima fase, NCM e aniversário, roadmap de pendências, lista e plano de trabalho) e diz, item por item, o que já está feito e o que falta. O histórico dos planos antigos está no Git e em `HISTORICO_DOS_PLANOS.md`.

**Quem:** Loja = você faz · Dev = o Claude faz · Juntos = precisa de uma decisão sua antes.
**Esforço:** P = até 1 dia · M = 2 a 5 dias · G = mais de uma semana.

## 1. O que já está feito

| Plano antigo | Resultado |
|---|---|
| **Ajustes de novembro**: caixa (abertura, fechar ao sair, relatório do dia em PDF), cupom (logo em preto e branco), calculadora de preço, código de barras por referência e tamanho, perfil de papel, etiqueta para todos os produtos e tela de impressão, instalador e atualizador | Feito |
| **Pix**: Mercado Pago com webhook, tela de configuração e histórico | Feito. Falta a SyncPay (ver seção 5) |
| **Próxima fase** (9 etapas): nova Gestão, trocas e vale-troca, caixa para pedidos, leitor no PDV com grade de tamanhos, estoque por loja, Consultor, configurações e tema claro/escuro, seleção por retângulo no BarTender | Feito |
| **NCM, CFOP e aniversário**: campos no produto e no cliente, aviso de aniversário, filtro do mês | Feito. Subir NCM e CFOP ao ERP era opcional e não foi feito |
| **Roadmap de pendências**: CI, log, bloqueio do PIN, backup com senha, LGPD por cliente, primeiros passos, tela do cliente | Feito |
| **Lista de trabalhos**: planilhas, limpeza de instaladores, correções de tela, Estoque, quadro "Falta configurar", registro das falhas no log, documentos atualizados | Feito |
| **Hub de apps**: Order Separator, Secretária (Meu dia), Orçamentos, Agenda de produção, Planilhas, Gestão como app à parte | Feito |
| **Hoje**: segunda cópia do backup em outro disco, com aviso quando ela ou o envio ao Drive falham | Feito e publicado |
| **Atalho da Gestão (Antigravity)**: entrega direta de `--gestao` pelo Hub e pelo Nexus, foco garantido quando a Gestão já está aberta, preservação de `--gestao` ao atualizar e atalho `Nexus Gestão.lnk` no instalador | Feito e publicado na 1.2.116 |
| **Divisão de arquivos grandes (Antigravity)**: `Atualizador/MainWindow.xaml.cs` e `BarTender/DesignerView.xaml.cs` separados em arquivos `partial` por responsabilidade, sem mudar comportamento | Feito e publicado na 1.2.116 |
| **Manutenção**: teste de backup instável (4 classes de teste que soltam as conexões do SQLite rodavam em paralelo com os de backup; agora ficam na mesma coleção). Fila da nuvem com 729 itens: conferido, não é defeito, há no máximo uma linha por registro e tudo sai na primeira ligação da nuvem | Feito e publicado na 1.2.116 |
| **LGPD**: a entrega da cópia dos dados do cliente agora fica na trilha de atividades (a anonimização já ficava), sem o nome da pessoa | Feito e publicado na 1.2.116 |
| **Regras do Firebase**: `storage.rules` escrito e testes das regras do Firestore e do Storage no emulador (25 de 25 passam; JDK 21 instalado neste computador) | Feito e publicado na 1.2.116 |
| **Mensagens para clientes (Antigravity)**: tela na Gestão reunindo aniversariantes, cobranças vencidas e clientes sumidos, com textos editáveis, prévia ao vivo e abertura manual no WhatsApp | Feito no código e no GitHub (publicado até a 1.2.118) |
| **Painel do dono no celular (Antigravity)**: nova aba **Painel** no `NexusLS.Movel` (`GET /api/painel`) mostrando vendas do dia (com comparativo com ontem), situação do caixa, contas a pagar, crediário agregado, estoque baixo e últimos 7 dias — somente leitura e sem dados pessoais | Feito no código e no GitHub (publicado até a 1.2.118) |
| **App "Nexus Catálogo" no Hub — etapas 1 e 2 (Antigravity)**: cartão **Nexus Catálogo** no Hub (abrir, ver versão/estado, instalar e atualizar `NexusLojaOnline.exe`), inclusão padrão opcional no instalador (`--sem-catalogo`/`--sem-loja`) e atalho **Abrir o Nexus Catálogo** na Gestão (sem apagar a tela Catálogo online) | Feito no código e no GitHub (publicado até a 1.2.118) |
| **Contagem de estoque pelo celular**: aba Contagem no Nexus Móvel; a contagem fica em arquivo próprio e vira a planilha que o Nexus já importa (não grava no banco). App Android 0.2.0 (`src/NexusLS.Android`) compila o `.apk`; falta testar no celular | Publicado na 1.2.118 |
| **Nexus Mobile**: app Android com atualização automática pelo GitHub e `NexusMobile.apk` em toda release (chave própria fora do repositório) | Publicado na 1.2.119 |
| **Nexus Mobile pela nuvem, etapa N1**: pareamento por QR (sem digitar IP), usando o Firebase do ERP só para leitura, e login com o usuário. Ainda não há telas com dados da nuvem | Publicado na 1.2.120 e 1.2.123 |
| **Catálogo**: visual novo, aba Ajustes com link, domínio e QR Code offline, correção dos acentos; o bloco "Catálogo online" saiu do menu lateral (o envio continua funcionando) | Publicado até a 1.2.122 |
| **Cupons**: Dados da loja separado de Cupons impressos; editor por documento (venda, presente, troca, vale, defeito, separação) com textos, o que mostrar e prévia | Publicado de 1.2.122 a 1.2.126 |
| **Nexus Móvel com visual novo**: tela Início (vendido hoje, ler código, atalhos e avisos), preço em etiqueta, tamanhos com pouco estoque destacados, botão Mandar no WhatsApp, Vendas e Painel com barras, Contagem com − e +, menu embaixo e paleta azul-marinho e amarelo (claro e escuro). Ver `NEXUS_MOVEL_VISUAL.md`. Falta: mesmas cores nas telas do app Android (início, QR e login) | Publicado na 1.2.127 |

## 2. Testar na loja (Loja)

- [ ] Atualizar pelo Nexus Hub (publicado: 1.2.126; na última anotação, instalados Nexus 1.2.111 e Hub 1.2.109)
- [ ] BarTender: "Salvar como padrão", fechar, abrir e conferir
- [ ] PDV: ref. 828 na ordem P, M, G, GG, G1, G2, G3, G4
- [ ] Conferir as peças das refs. 1014, 1020, 1013, 828 e 08261
- [ ] Hub: cartão "Nexus Gestão", com o Nexus aberto e fechado
- [ ] PDV: "+ Tamanhos" numa venda de teste
- [ ] Venda por cliente: mudar o desconto por peça e conferir o total
- [ ] Troca de teste com comprovante
- [ ] Comprovante para presente com QR
- [ ] Etiqueta de peça com defeito
- [ ] Imprimir 2 etiquetas e passar o leitor
- [ ] Configurações > Impressora: situação e impressão de teste
- [ ] Tela do cliente no segundo monitor
- [ ] Planilha de contagem aberta no Excel e importada de volta
- [ ] Fechar o caixa com a nuvem ligada, se for usar
- [ ] Cupons: ajustar em Configurações > Cupons impressos, imprimir um de cada tipo e conferir com a prévia
- [ ] Nexus Mobile: instalar o `NexusMobile.apk` no celular, parear pelo QR, entrar, testar câmera, Contagem e a atualização do app
- [ ] Pix com pagamento real (há 7 cobranças, nenhuma confirmada)

## 3. Dados da loja (Loja)

- [ ] Preço de custo: os 82 produtos ativos estão sem
- [ ] NCM e dados fiscais, com o contador: os 82 sem NCM
- [ ] Fotos: nenhum dos 82 tem
- [ ] Referência: 9 produtos sem

## 4. Segurança dos dados

- [ ] Ligar a senha dos backups (Loja)
- [ ] Escolher a pasta da segunda cópia, em outro disco ou pen drive, em Configurações > Backup (Loja)
- [ ] Conferir se o backup está chegando no Drive (Loja)
- [ ] Regras do Storage: o arquivo `firebase/storage.rules` foi escrito; falta trocar o e-mail, colar no console e testar no simulador (Juntos, P)
- [ ] Regras testadas no emulador (25 casos passam, `tests/regras-firebase`); falta colar as regras no console, com os e-mails reais, e conferir no simulador (Loja, P)
- [ ] Acesso à nuvem por loja e usuário, App Check. A empresa tem 1 loja (resposta de 01/12), então o essencial é a lista de e-mails de quem entra; falta só você dizer quais (Dev, P)
- [ ] Validação real da nuvem, em 10 passos (`VALIDACAO_NUVEM.md` e `GUIA_TESTE_REAL.md`); só se for usar a nuvem (Juntos, M)
- [ ] Prazos de guarda e expurgo de dados antigos (contador ou advogado, M)
- [ ] Aviso de privacidade e contrato com o fornecedor (jurídico)
- [ ] Proteger o computador: BitLocker, usuário do Windows e bloqueio de tela (Loja)

## 5. Manutenção (Dev)

- [x] ~~**Defeito (pedido de 01/12):** o atalho da Gestão no Nexus Hub abre o Nexus, e não a Gestão direto~~ — corrigido no código (publicado na 1.2.116; ver Relatório do Antigravity abaixo)
- [x] ~~Dividir os arquivos grandes, como o do Hub com cerca de 2.000 linhas (M)~~ — feito no código (publicado na 1.2.116; ver Relatório do Antigravity abaixo)
- [ ] Apagar instaladores antigos de `publicar` e `publicar_release`, cerca de 3 GB (só com o seu OK)
- [ ] Conferir se o envio do ERP Life disparou publicação automática (Vercel ou Firebase)

## 6. Recursos novos, um de cada vez

| Ordem | Recurso | Decidir antes | Esforço |
|---|---|---|---|
| 1 | ~~Mensagens para clientes (aniversário, cobrança, sumidos) em um lugar só; o envio continua manual~~ | Feito no código (publicado até a 1.2.118; textos padrão editáveis direto na tela) | M |
| 2 | ~~Painel do dono no celular~~ | Feito no código (publicado até a 1.2.118; funciona no Wi-Fi da loja via `NexusMovel.exe`, acesso fora da loja fica para etapa futura) | M/G |
| 2b | **App Android / Nexus Mobile**: instalável, assinado, com atualização automática e pareamento por QR (publicado). Falta testar num celular; **N2** telas de leitura pela nuvem (produtos, estoque, vendas, caixa, clientes, contas, painel); **N3** contagem pela nuvem; **N4** ações com permissão; etiquetas e venda ficam depois. Ver `PROJETO_ANDROID_E_CATALOGO.md` | Antes da N4: regras do Firestore por usuário. Para etiquetas: qual impressora | G |
| 2c | **App Nexus Catálogo, etapa 3**: levar a tela "Catálogo online" da Gestão para o app | Você conferir as etapas 1 e 2 | G |
| 3 | Licença por aplicativo | Preço e regra de cada um | M |

## 7. Projetos grandes

| Projeto | O que falta | Esforço |
|---|---|---|
| **Loja Online** | Fotos, atacado, link ou QR, site público e pedido voltando ao Nexus. Decisões abertas: site completo ou só catálogo com carrinho; fechar o pedido só por WhatsApp ou com Pix e cartão; hospedagem grátis ou domínio próprio; substituir a vitrine do Nexus ou conviver; só varejo ou também atacado; nome. Ver `IDEIA_NEXUS_LOJA_ONLINE.md` | G |
| **NFC-e** | Hoje só há o XML de conferência. Falta: escolher o provedor (Focus NFe, NFE.io...), certificado A1, CSC, NCM dos produtos, código do município (IBGE) e as respostas do contador (regime, credenciamento, CFOP e CSOSN, IBS e CBS). Ver `DECISAO_NFCE.md` | G |
| **Estúdio de artes** | Escopo; há trabalho sem commit no Order Separator (`E:\estamparia-manager`, branch `preparar-hub` sem juntar) | G |
| **Pagamentos Mercado Pago (cartão, link, taxas) e WhatsApp oficial (Cloud API) ligados ao catálogo** | Só planejado: ver a seção 7b (requisitos, custos a conferir e etapas). Não começou | G |
| **Desempenho em PC fraco (4 GB de RAM DDR3, processador antigo): Modo leve liso** | Só anotado. Lista de trabalho e metas em `DESEMPENHO_PC_FRACO.md` (medir antes, listas virtualizadas, consultas, imagens, efeitos, inicialização). Falta medir numa máquina limitada e registrar os números | M/G |
| **Pix SyncPay** | Só a tarifa está no código; a integração não existe. Você ainda não sabe as faixas de tarifa (01/12): confirmar nas contas antes de seguir | M |
| **Maquininha** | A loja usa **Cielo** (resposta de 01/12), então o caminho do Mercado Pago Point não serve. Falta ver com a Cielo qual terminal e qual integração (LIO, TEF ou API) aceitam o Nexus, e um dia de teste. Ver `maquineta-cartao.md` | M/G |
| **Conexão com o Corel** | Combinar o que ligar | — |
| **Banco local criptografado** | Prova de conceito feita (`POC_BANCO_CRIPTOGRAFADO.md`): funciona, custa cerca de 17% de velocidade em volume grande e exige refazer o backup. Recomendação: BitLocker e senha do backup agora; implantar só se houver exigência. Decisão sua | G |
| **Assinatura digital dos programas** | Comprar o certificado de assinatura de código | P |

## 7b. Planejamento futuro: Mercado Pago, WhatsApp oficial e o fluxo do catálogo (só registrado em 09/12/2026)

> **Nada disto foi implementado.** É só requisito, pesquisa e ordem de trabalho. Não muda o funcionamento atual. **Preços e regras abaixo não estão confirmados:** o que veio de pesquisa está marcado "a conferir" e precisa ser visto na página oficial (e na conta da loja) antes de qualquer decisão. Pesquisa feita em 09/12/2026.

### 7b.1 O que já existe hoje (para não refazer)

- **Pix pelo Mercado Pago já funciona no PDV:** `Core/Pagamentos/MercadoPagoGateway.cs` (cria a cobrança, consulta, estorno total, confere o token), `ReceptorWebhookPix.cs` (ouve o aviso em `127.0.0.1`, via túnel Cloudflare; o aviso só diz **qual** pagamento mudou e a situação real é sempre consultada na API, então um aviso falso não baixa nada), `RepositorioPixSqlite.cs`, `ConferenciaPix.cs`, `ConfiguracaoPagamentos.cs` e as telas `PixCobrancaWindow` e `ConfiguracaoPagamentosWindow`. O token fica no armazenamento protegido do Windows. Só `approved` conta como pago; status desconhecido continua pendente. Há chave de idempotência (o estorno e a cobrança não duplicam).
- **WhatsApp hoje é manual:** abre o WhatsApp com a mensagem pronta (`WhatsAppWindow`, Mensagens para clientes, comprovante). **O envio é sempre manual**, sem API.
- Falta tudo o que é **cartão**, **link de pagamento**, **taxas e valor líquido**, **conciliação** e o **catálogo online cobrando**.

### 7b.2 Integração de pagamentos (Mercado Pago)

**Funcionalidades desejadas**

| # | Funcionalidade | Observação |
|---|---|---|
| 1 | **Pix**: QR Code dinâmico e "copia e cola" na venda | Já existe no PDV; falta levar para o pedido do catálogo e para o celular. |
| 2 | **Link de pagamento** (cartão pelo celular do cliente) | A conferir: o Mercado Pago tem "link de pagamento" próprio; ver se a API cria o link por pedido. |
| 3 | **Cartão de crédito** à vista e parcelado | Parcelas e juros dependem do que a conta e o produto escolhido oferecem (a conferir). |
| 4 | **Confirmação automática** por webhook: aprovado, recusado, cancelado, estornado | Já há o receptor do Pix; ampliar para os outros status e para o catálogo. |
| 5 | **Baixa automática** do pedido/venda só quando o pagamento estiver aprovado | Regra existente: só `approved` conta. |
| 6 | **Conciliação**: cada pagamento ligado à sua venda ou pedido | Guardar o id do pagamento do Mercado Pago em cada venda/pedido. |
| 7 | **Taxas e valor líquido** por pagamento | A API devolve as tarifas (a conferir quais campos); registrar bruto, taxa e líquido. |
| 8 | **Segurança**: credenciais protegidas, aviso validado, sem baixa duplicada | Ver requisitos técnicos. |

**Checkout Pro × Checkout Transparente (a avaliar; o que as páginas oficiais dizem)**

| | Checkout Pro | Checkout Transparente (API) |
|---|---|---|
| Como é | O cliente vai para uma página do Mercado Pago e paga lá. | O pagamento acontece dentro do nosso site/app; nós montamos a tela. |
| Esforço | Menor; o ambiente de pagamento é do Mercado Pago. | Maior; mais controle e mais responsabilidade com segurança. |
| Pix | Aceita. | Aceita; nós mostramos o QR Code e o "copia e cola" pela API (a documentação pede chave Pix cadastrada). |
| Aviso do resultado | Pelo webhook (não pela página de retorno). | Pelo webhook. |

A documentação oficial informa que a API de Payments antiga do Transparente segue funcionando, mas só recebe correções de segurança e estabilidade; existe uma API nova (pedidos/Orders). **Antes de escolher, ler a referência atual da API.** Primeira inclinação, a confirmar: **Pix no catálogo e no PDV continua pela API (já existe)** e **cartão por link de pagamento / Checkout Pro**, porque a loja não precisa guardar dados de cartão. Decidir com o Lucas.

### 7b.3 Integração oficial do WhatsApp (WhatsApp Business Platform, Cloud API da Meta)

**Funcionalidades desejadas**

- Mensagens automáticas para clientes; confirmação de pedido com **código, produtos, quantidades e valores**.
- Envio do **link/QR de Pix e de cartão**; aviso de **pagamento confirmado**.
- Avisos de **separação, preparação e disponibilidade** do pedido.
- **Conversa cliente ↔ loja** (caixa de entrada), **consulta de pedido pelo WhatsApp** ("meu pedido 123") e, mais para frente, **atendimento automatizado**.
- **Catálogo online ligado ao WhatsApp** (o pedido do site gera a mensagem; o cliente responde ali).

**O que a documentação oficial da Meta diz (resumo, a conferir na fonte)**

- Existe uma **janela de atendimento de 24 horas**: quando o cliente escreve (ou liga), abre-se a janela; dentro dela a loja pode mandar mensagem livre. **Fora dela, só mensagem modelo (template) aprovada pela Meta.** Cada nova mensagem do cliente reinicia as 24 horas.
- Mensagens iniciadas pela loja usam **templates** com categoria (marketing, utilidade, autenticação, serviço). Confirmação de pedido, link de pagamento e "pedido pronto" tendem a ser **utilidade** (a conferir como a Meta classifica cada texto; a Meta pode reclassificar).
- Só se pode escrever para quem **aceitou receber** ("opt-in"). **A conferir** a regra exata de consentimento e como registrar no cadastro do cliente.
- Há **limite de contatos novos por dia** (messaging limits) que cresce com o uso.
- A cobrança passou a ser **por mensagem** (desde julho de 2025), por categoria e país do destinatário.

### 7b.4 Fluxo integrado: catálogo → WhatsApp → pagamento → pedido

1. O cliente abre o **catálogo online**.
2. Escolhe produtos e quantidades.
3. Finaliza o pedido.
4. O **Nexus LS gera um código único** do pedido (precisa ser aceito mesmo que a internet caia no meio: ver "Offline" abaixo).
5. O cliente recebe a **confirmação pelo WhatsApp** (template de utilidade com código, itens, quantidades e valor).
6. O sistema oferece o pagamento: **Pix** (QR/copia e cola) ou **cartão** (link).
7. O **Mercado Pago avisa por webhook** (aprovado, recusado, cancelado, estornado).
8. O Nexus **atualiza o pedido sozinho** (e manda "pagamento confirmado" pelo WhatsApp).
9. A loja vê o pedido pago na lista de **Pedidos** (separação → pronto → entregue) e cada mudança de etapa pode avisar o cliente.

Cuidados do fluxo: o pedido do catálogo **não baixa estoque** até o pagamento aprovado (ou até a loja confirmar, se a venda for "a combinar"); pedido pago duas vezes ou aviso repetido **não** pode baixar duas vezes; pagamento recusado volta o pedido para "aguardando pagamento".

### 7b.5 Requisitos técnicos

- **Arquitetura local primeiro.** O Nexus LS continua local (SQLite), funcionando sem internet. As integrações ficam **num módulo à parte**, com **fila de envio (outbox) no SQLite**: o PDV grava a venda e segue; o módulo envia quando houver internet e tenta de novo se falhar. **Falha de internet, do Mercado Pago ou da Meta nunca pode impedir uma venda presencial.**
- **Quem recebe os webhooks?** O PC da loja não tem endereço público. Hoje o Pix usa túnel Cloudflare para `127.0.0.1`. Para o catálogo e o WhatsApp (que precisam estar no ar mesmo com o PC desligado) a opção a estudar é um **receptor na nuvem** (já usamos Firebase) que guarda os avisos e o Nexus busca/aplica quando abrir. **A decidir:** túnel no PC × função na nuvem.
- **Segurança:** tokens do Mercado Pago e da Meta no armazenamento protegido do Windows (nunca no código nem no banco comum); **validar a assinatura** dos webhooks (Mercado Pago e Meta têm cabeçalho de assinatura, a conferir o formato); resposta rápida ao aviso (a documentação do Mercado Pago pede resposta HTTP 200/201 em poucos segundos, com reenvio se falhar; a conferir o prazo exato); **idempotência** (id do pagamento + chave única), **consultar a API** em vez de confiar no corpo do aviso (já é a regra do Pix).
- **Dados novos no banco (migração aditiva, só quando for implementar):** id e status do pagamento por venda/pedido; bruto, taxa e líquido; telefone e **opt-in do WhatsApp** por cliente; registro das mensagens enviadas/recebidas (id da mensagem, status entregue/lido); fila de saída. **Sem apagar nem mudar o que existe.**
- **Conta e configuração:** conta **Mercado Pago empresarial** (já usada no Pix); conta **Meta Business** verificada; app de WhatsApp Business Platform; templates enviados para aprovação; número de telefone registrado.
- **LGPD:** só mandar mensagem a quem aceitou; permitir sair ("pare"); guardar prova do aceite (ver `LGPD.md`).
- **Convivência com o que já existe:** o envio **manual** pelo WhatsApp continua (é o plano B quando a API cair ou o cliente não aceitou).

### 7b.6 Custos (nada de valor inventado; a conferir)

| Item | O que se sabe | O que falta conferir |
|---|---|---|
| **Mercado Pago, Pix** | As páginas do próprio Mercado Pago mostram valores **diferentes** conforme o produto (link de pagamento, maquininha, checkout) e há promoções para conta nova. | Ver no simulador da conta da loja a tarifa de Pix para o produto que vamos usar. |
| **Mercado Pago, cartão** | A tarifa muda com o **prazo para receber** o dinheiro e com o número de parcelas (parcelado fica mais caro). Sem mensalidade, paga-se por venda (segundo a página de links de pagamento). | Tabela atual por parcela e prazo, na conta da loja. |
| **WhatsApp (Meta)** | Cobrança **por mensagem**, por categoria (marketing, utilidade, autenticação, serviço) e país; valores em **reais** para o Brasil, faturados pela Meta no Brasil (segundo a documentação). Mensagens de **serviço dentro da janela de 24 h** são tratadas como mensagens livres de atendimento (a conferir se há custo). Tarifas só mudam no início de trimestre. | **Tabela oficial em reais** (páginas de terceiros divulgam números que não conferimos; não usar). |
| **Provedor intermediário (BSP)** | Podemos falar direto com a Cloud API da Meta ou usar um provedor. Provedor costuma cobrar **mensalidade e/ou margem por mensagem** (a conferir caso a caso). | Decidir se usamos provedor; pedir orçamento. |
| **Hospedagem do receptor de avisos** | Firebase/Cloudflare têm planos gratuitos com limites. | Conferir o uso estimado. |
| **Custo mensal estimado** | **Não calculado.** Fórmula para quando houver os números: `pagamentos × taxa + mensagens de cada categoria × tarifa + provedor + hospedagem`. | Pegar com a loja o **volume mensal** de pedidos online, de pagamentos e de mensagens por pedido (confirmação, link, pago, separando, pronto = cerca de 5 por pedido). |

**Mesmo número de WhatsApp da loja?** Em princípio é possível usar o número da loja, mas é uma decisão importante: a documentação da Meta trata de **cadastrar o número na plataforma** e há um caminho para quem **já usa o aplicativo WhatsApp Business** (cadastro "embutido", coexistência). **A conferir exatamente o que acontece com o app e a conversa atual** antes de mexer. Alternativa segura: **um número novo só para a API** e manter o atual como está.

### 7b.7 Etapas possíveis (ordem sugerida, nada começou)

1. **Decidir e conferir** (sem código): tarifas reais na conta do Mercado Pago, tabela oficial do WhatsApp em reais, usar provedor ou direto, número da loja ou novo, onde ficam os webhooks.
2. **Base comum:** fila de saída no SQLite, tabela de pagamentos e de mensagens, tela de status das integrações na Configurações, tudo **desligado por padrão**.
3. **Mercado Pago, pedido do catálogo:** Pix do pedido (reaproveita o que existe), baixa por webhook, conciliação e taxas/líquido.
4. **Mercado Pago, cartão:** link de pagamento ou Checkout Pro para o pedido, parcelas, estorno.
5. **WhatsApp, só avisos:** templates de utilidade (pedido recebido, pago, pronto) para quem aceitou; registro de entregue/lido.
6. **Fluxo completo do catálogo** (seção 7b.4) com testes de falha (sem internet, aviso repetido, pagamento recusado, estorno).
7. **Conversa e consulta de pedido** pelo WhatsApp (caixa de entrada na Gestão).
8. **Atendimento automatizado** (último, depois de medir o que os clientes perguntam).

**Testes obrigatórios quando for implementar:** aviso repetido não baixa duas vezes; aviso falso não baixa; internet caída no meio do pedido; PDV vende normal com a internet fora; estorno desfaz a baixa; pagamento aprovado depois de o pedido ser cancelado; cliente sem opt-in não recebe mensagem.

### 7b.8 Fontes consultadas (09/12/2026; conferir de novo antes de decidir)

- Mercado Pago: [Checkout Transparente (API Payments)](https://www.mercadopago.com.br/developers/pt/docs/checkout-api-payments/overview), [Checkout Pro (visão geral)](https://www.mercadopago.com.br/developers/en/docs/checkout-pro-orders/overview), [Checkout Pro × Transparente](https://www.mercadopago.com.br/blog/checkout-transparente-vs-pro-ecommerce), [link de pagamento](https://www.mercadopago.com.br/ferramentas-para-vender/link-de-pagamento), [taxa do Pix](https://www.mercadopago.com.br/blog/evitar-cobranca-taxa-pix).
- Meta: [Preços da WhatsApp Business Platform](https://developers.facebook.com/documentation/business-messaging/whatsapp/pricing), [mensagens de serviço e janela de 24 h](https://developers.facebook.com/documentation/business-messaging/whatsapp/messages/send-messages), [templates](https://developers.facebook.com/documentation/business-messaging/whatsapp/templates/overview), [começar com a Cloud API](https://developers.facebook.com/documentation/business-messaging/whatsapp/get-started), [cadastro de quem já usa o app Business](https://developers.facebook.com/documentation/business-messaging/whatsapp/embedded-signup/onboarding-business-app-users/).

## 8. Como cada item é feito

1. Combinar o que se espera.
2. Fazer e testar.
3. Publicar a versão completa.
4. Você atualiza e confere na loja.
5. Marcar o item neste arquivo.

## Outros documentos

Referência, não plano: `MANUAL.md`, `MANUAL_LICENSE_MANAGER.md`, `NEXUS_MOVEL.md`, `LGPD.md`, `LICENCAS_FIREBASE.md`, `INSTALADOR_E_ERP.md`, `GRAVACAO_DADOS_E_FIREBASE.md`, `FIREBASE_MESMO_BANCO_DO_ERP.md`, `PROPOSTA_GESTAO.md`, `PRESERVAR.md` e `ARQUITETURA_SINCRONIZACAO.md`.

## Relatório do Antigravity

### 01/12/2026 — Tarefa 1: Atalho da Gestão no Nexus Hub (publicado na 1.2.116)

**O que foi feito (arquivo por arquivo):**
- `src/NexusLS.Atualizador/MainWindow.xaml.cs`: `IniciarNexus` agora inicia o executável com `UseShellExecute = false` e `ArgumentList` (entrega direta de `--gestao`, sem passar pelo Shell do Windows), chama `AllowSetForegroundWindow(-1)` para permitir foco na Gestão já aberta, grava no log o comando disparado e marca `e.Handled = true` nos cliques dos cartões (`CardAppNexus`, `CardAppGestao`, `CardAppBarTender`).
- `src/NexusLS.App/App.xaml.cs` e `src/NexusLS.App/App.Gestao.cs`: criado `App.PediuGestao(...)` (reconhece `--gestao`, `--gestão`, `/gestao` em `e.Args` e `Environment.GetCommandLineArgs()`), log diferenciado (`"Nexus Gestão iniciando."`), `IniciarAppDaGestao` com `UseShellExecute = false` e `WorkingDirectory`, e `TrazerParaFrente(Window)` com `SetForegroundWindow` + pulso de `Topmost` para trazer a janela da Gestão para a frente quando já estiver aberta atrás do Hub ou do balcão.
- `src/NexusLS.App/AplicadorDeAtualizacao.cs`: ao reiniciar após atualizar a partir da Gestão, libera o handle (`App.LiberarGestao()`) e reabre com `--gestao` em vez de abrir o balcão.
- `src/NexusLS.Setup/Instalador.cs`: cria também o atalho `Nexus Gestão.lnk` (com argumento `--gestao`) na Área de Trabalho e no Menu Iniciar quando o Nexus LS é instalado, e o remove no desinstalador.
- `tests/NexusLS.App.Tests/GestaoPeloHubTests.cs`: novos testes cobrindo `PediuGestao`, lançamento pelo Hub, foco da janela, instalador e preservamento de `--gestao` no `AplicadorDeAtualizacao`.

**Validação:** `dotnet build NexusLS.slnx` (0 erros) · `NexusLS.Tests` (1.713/1.713) · `NexusLS.App.Tests` (828/828) · `NexusLS.Movel.Tests` (29/29).

**O que não foi feito e por quê:**
- Publicação da versão no GitHub Releases (regra: quem publica é o Claude, salvo pedido expresso do Lucas).
- Tarefas 2 a 5 de `docs/TAREFAS_ANTIGRAVITY.md` ainda aguardam execução na ordem.

**O que o Lucas precisa testar na loja (depois que a próxima versão for publicada):**
1. Atualizar pelo Nexus Hub (garantir que o **próprio Hub** e o **Nexus LS** fiquem na versão nova).
2. Com o Nexus fechado, clicar no cartão **Nexus Gestão** (e depois no botão **ABRIR GESTÃO**) no Hub → deve abrir direto a janela `Nexus — Gestão`.
3. Com o Nexus (balcão) já aberto, clicar em **ABRIR GESTÃO** no Hub e também no botão **Gestão** no menu do Nexus → deve abrir a Gestão à parte sem focar o balcão.
4. Com a Gestão já aberta atrás do Hub, clicar de novo em **ABRIR GESTÃO** → a janela da Gestão deve vir imediatamente para a frente.

**Problemas encontrados e não resolvidos (fora do código):**
- Na Área de Trabalho deste PC existe uma cópia antiga avulsa `Nexus Hub.exe` (v1.2.8, de 19/11/2026) ao lado do atalho `Nexus Hub.lnk` (que aponta para `C:\NexusLS\publicar\atualizador.exe`, ainda na v1.2.109). Vale apagar o `.exe` antigo da Área de Trabalho e usar só o atalho após atualizar o Hub.

### 01/12/2026 — Tarefa 2: Dividir arquivos grandes em parciais (publicado na 1.2.116)

**O que foi feito (arquivo por arquivo):**
- `src/NexusLS.Atualizador/MainWindow.xaml.cs` (1.996 → 466 linhas): mantidos campos, inicialização, navegação, localização/versões e abertura de apps (inclusive `IniciarNexus("--gestao", ...)`).
- `src/NexusLS.Atualizador/MainWindow.Sincronizacao.cs` (295 linhas): checagem em segundo plano no GitHub, notas de versão e botão "Sincronizar Nuvem".
- `src/NexusLS.Atualizador/MainWindow.Licenca.cs` (317 linhas): carregamento/exibição da licença e ações da aba Licença (ativar, consultar, revalidar, remover, copiar HWID).
- `src/NexusLS.Atualizador/MainWindow.Atualizacoes.cs` (447 linhas): atualização, restauração de backup e cópia de compilado do Nexus LS e do BarTender, além de `FecharProcessoSeguro`.
- `src/NexusLS.Atualizador/MainWindow.Diagnostico.cs` (323 linhas): diagnóstico, suporte WhatsApp/e-mail, atalho na área de trabalho e captura de prints do Hub.
- `src/NexusLS.BarTender/Views/Designer/DesignerView.xaml.cs` (1.607 → 201 linhas): mantidos campos, ciclo de vida, eventos do ViewModel e `ReconstruirCanvas`.
- `src/NexusLS.BarTender/Views/Designer/DesignerView.Renderizacao.cs` (311 linhas): réguas (`DesenharReguas`), rolagem e construção visual dos elementos (`CriarVisualElemento`).
- `src/NexusLS.BarTender/Views/Designer/DesignerView.Interacao.cs` (353 linhas): eventos de arraste, redimensionamento, seleção múltipla, guias magnéticas, edição de texto inline e adorner.
- `src/NexusLS.BarTender/Views/Designer/DesignerView.NavegacaoETeclado.cs` (610 linhas): seleção por retângulo (marquee), pan, zoom na roda do mouse e atalhos de teclado.

**Validação:** `dotnet build NexusLS.slnx` (0 erros) · `NexusLS.Tests` (1.713/1.713) · `NexusLS.App.Tests` (828/828) · `NexusLS.Movel.Tests` (29/29).

**O que não foi feito e por quê:**
- Nenhuma mudança de comportamento (refatoração puramente mecânica, conforme regra da Tarefa 2).
- Tarefas 3, 4 e 5 (`Mensagens para clientes`, `Painel do dono no celular`, `Loja Online`) dependem de decisões do Lucas antes de começar.

**O que o Lucas precisa testar na loja:**
- Apenas conferência rápida após a próxima publicação: abrir o Hub (abas Início, Atualizações, Licença e Diagnóstico) e o Estúdio do BarTender (arrastar elemento, zoom, selecionar por retângulo) para confirmar que tudo segue idêntico.

### 01/12/2026 — Tarefa 3: Mensagens para clientes (publicado até a 1.2.118)

**O que foi feito (arquivo por arquivo):**
- `src/NexusLS.Core/Services/MensagensCliente.cs`: adicionados textos padrão e montadores puros `MontarAniversario` (`{cliente}`, `{loja}`, `{idade}`) e `MontarSumido` (`{cliente}`, `{loja}`, `{dias}`).
- `src/NexusLS.Core/Services/MensagensClientesService.cs`: novo serviço somente leitura que monta as 3 listas (`AniversariantesAsync`, `CobrancasAsync` com FIFO de `ContaCorrente`, `SumidosAsync` com a mesma regra do Consultor) e `ModelosMensagensStore` salvando os textos editáveis em `%LOCALAPPDATA%\NexusLS\mensagens-clientes.json`.
- `src/NexusLS.App/ViewModels/MensagensClientesViewModel.cs` e `src/NexusLS.App/Views/MensagensClientesView.xaml(.cs)`: tela **Mensagens para clientes** com abas com contadores (`Aniversário`, `Cobrança`, `Sumidos`), busca por nome/telefone, editor de texto com prévia ao vivo, filtro de dias sem comprar para sumidos, sincronização do texto de cobrança com `Configurações > Comunicação` e botão **WhatsApp** por cliente (envio sempre manual).
- `src/NexusLS.App/Servicos.cs`, `ViewModels/MainViewModel.cs`, `ViewModels/GestaoViewModel.cs`, `Views/GestaoWindow.xaml`, `App.xaml`: registro dos serviços, do item `MensagensClientes` no menu da Gestão (permissão `Clientes`) e do `DataTemplate`.
- `tests/NexusLS.Tests/MensagensClientesTests.cs`, `tests/NexusLS.App.Tests/MensagensClientesViewModelTests.cs` e `tests/NexusLS.App.Tests/GestaoJanelaTests.cs`: testes unitários e de ViewModel cobrindo as 3 listas, persistência de modelos, prévia, abertura manual do WhatsApp e menu da Gestão.

**Validação:** `dotnet build NexusLS.slnx` (0 erros) · `NexusLS.Tests` (1.716/1.716) · `NexusLS.App.Tests` (829/829) · `NexusLS.Movel.Tests` (29/29).

**O que não foi feito e por quê:**
- Envio automático em massa (regra: o envio é sempre manual no WhatsApp).
- Tarefas 4 e 5 (`Painel do dono no celular`, `Loja Online`) aguardam as decisões do Lucas antes de começar.

**O que o Lucas precisa testar na loja (após publicação):**
1. Abrir **Nexus Gestão > Mensagens** (abaixo de Clientes).
2. Navegar entre **Aniversário**, **Cobrança** e **Sumidos**, ajustar os textos padrão do jeito da loja e clicar em **Salvar texto**.
3. Clicar em **WhatsApp** em um cliente para conferir que o WhatsApp abre com a mensagem preenchida e sem enviar sozinho.

### 01/12/2026 — Tarefa 4: Painel do dono no celular (publicado até a 1.2.118)

**Resumo:** adicionada a aba **Painel** no `NexusLS.Movel` (ao lado de **Produtos** e **Vendas**), com os indicadores principais da loja para o dono acompanhar pelo celular no Wi-Fi da loja, somente leitura e reaproveitando exatamente o `InicioService` do computador (sem dados pessoais de clientes, contrapartes ou funcionários).

**Arquivos alterados/criados:**
- `src/NexusLS.Movel/PainelDonoMovel.cs`: novo endpoint `GET /api/painel` (atrás do PIN de `/api`, `no-store`) retornando vendas de hoje (com variação vs ontem, peças, ticket médio e canceladas), situação do caixa, contas a pagar (atrasadas e próximos 7 dias), crediário agregado, produtos abaixo do estoque mínimo e últimos 7 dias.
- `src/NexusLS.Movel/ServidorMovel.cs`: registro de `InicioService` e mapeamento de `PainelDonoMovel.Mapear(app)`.
- `src/NexusLS.Movel/wwwroot/index.html`, `src/NexusLS.Movel/wwwroot/vendas.js`, `src/NexusLS.Movel/wwwroot/painel.js`: nova aba **Painel** com botão **Atualizar**, renderização 100% via DOM (`textContent`, sem `innerHTML`, compatível com CSP).
- `tests/NexusLS.Movel.Tests/PainelDonoMovelTests.cs`: 4 testes de ponta a ponta contra o servidor HTTP real (401 sem PIN, cálculo completo dos indicadores, garantia de não vazamento de nomes pessoais e assets embutidos).
- `docs/NEXUS_MOVEL.md`: documentada a aba **Painel** e a rota `GET /api/painel`.

**Validação:**
- `dotnet build NexusLS.slnx`: **0 erros, 0 avisos**.
- `NexusLS.Tests`: **1716/1716 aprovados**.
- `NexusLS.App.Tests`: **829/829 aprovados**.
- `NexusLS.Movel.Tests`: **33/33 aprovados** (29 existentes + 4 novos).

**O que não foi feito e por quê:**
- Acesso fora do Wi-Fi da loja (internet/HTTPS/túnel): depende de decisão de segurança/infraestrutura com o Lucas; a aba já nasce pronta na rede local via `NexusMovel.exe`.
- Publicação de nova versão: não foi feita (o Claude cuida das releases).

**O que o Lucas precisa testar na loja (após publicação):**
1. Abrir o `NexusMovel.exe` no computador da loja e acessar o endereço no celular com o PIN.
2. Tocar na aba **Painel** e conferir: situação do caixa, vendas de hoje (e comparação com ontem), contas a pagar, crediário, estoque baixo e últimos 7 dias.
3. Tocar em **Atualizar** após fazer uma venda de teste no PDV para confirmar a atualização imediata.

### 01/12/2026 — Tarefa 5b: App "Nexus Catálogo" no Hub (etapas 1 e 2, publicado até a 1.2.118)

**Resumo:** adicionadas as etapas 1 e 2 de `docs/PROJETO_ANDROID_E_CATALOGO.md`: cartão **Nexus Catálogo** no Nexus Hub (abrir, ver versão/estado, instalar e atualizar pela nuvem), inclusão padrão (desmarcável) no instalador e atalho **Abrir o Nexus Catálogo** na Gestão, mantendo intacta a tela **Catálogo online**.

**Arquivos alterados/criados:**
- `src/NexusLS.Atualizador/MainWindow.xaml`, `src/NexusLS.Atualizador/Resources/Icones.xaml`, `src/NexusLS.Atualizador/MainWindow.xaml.cs`, `src/NexusLS.Atualizador/MainWindow.LojaOnline.cs`: grade de 3 colunas com rolagem para os 5 cartões no Hub, novo cartão **Nexus Catálogo** (`CardAppCatalogo`) com checagem de versão na nuvem, download com barra de progresso e conferência SHA-256, fechamento seguro de `NexusLojaOnline`, criação de atalhos (`Nexus Catálogo.lnk`) e abertura da pasta.
- `src/NexusLS.Setup/Instalador.cs`, `src/NexusLS.Setup/JanelaSetup.xaml`, `src/NexusLS.Setup/JanelaSetup.xaml.cs`: `InstalarLojaOnline` marcado por padrão (pode desmarcar na tela ou usar `--sem-catalogo` / `--sem-loja`), atalho `"Nexus Catálogo"` e limpeza no desinstalador.
- `src/NexusLS.App/Views/GestaoWindow.xaml`, `src/NexusLS.App/ViewModels/GestaoViewModel.cs`: novo item **Abrir o Nexus Catálogo** no menu da Gestão (abre `NexusLojaOnline.exe` ou avisa para instalar pelo Nexus Hub; usa `PastasDoUsuario.LocalAppData`; nada da tela `CatalogoOnline` foi apagado).
- `tests/NexusLS.App.Tests/NexusCatalogoHubTests.cs`, `tests/NexusLS.App.Tests/GestaoJanelaTests.cs`, `tests/NexusLS.App.Tests/SetupTests.cs`: 5 novos testes cobrindo cartão no Hub, localização do executável, abertura e aviso na Gestão e opções do instalador.

**Validação:**
- `dotnet build NexusLS.slnx`: **0 erros, 0 avisos**.
- `NexusLS.Tests`: **1716/1716 aprovados** (incluindo `PastasIsoladasTests`).
- `NexusLS.App.Tests`: **834/834 aprovados** (829 existentes + 5 novos).
- `NexusLS.Movel.Tests`: **33/33 aprovados**.

**O que não foi feito e por quê:**
- Etapa 3 (mover a tela "Catálogo online" para dentro do app `NexusLojaOnline`): explicitamente fora deste escopo até o Lucas conferir as etapas 1 e 2 e combinar com o Claude.
- Publicação de nova versão: não foi feita (o Claude cuida das releases).

**O que o Lucas precisa testar na loja (após publicação):**
1. Abrir o **Nexus Hub** e conferir o novo cartão **Nexus Catálogo** (clicar para instalar/atualizar ou abrir).
2. Abrir o **Nexus Gestão** e clicar em **Abrir o Nexus Catálogo** (na seção Empresa) para confirmar que abre o app (ou avisa para abrir o Hub se ainda não estiver instalado).
3. No instalador novo (`Nexus-Setup.exe`), conferir que **Nexus Catálogo** já vem marcado por padrão e pode ser desmarcado.

### 7b.9 Conferido na documentação oficial em 09/12/2026 (WhatsApp e maquininha Mercado Pago)

**WhatsApp Business (Cloud API), cobrança** (fonte: página de preços da Meta para desenvolvedores):
- Cobrança por mensagem entregue, por categoria (marketing, utilidade, autenticação, serviço) e país do destinatário; mensagens que o cliente envia para a loja não são cobradas.
- Janela de atendimento de 24 horas: aberta quando o cliente escreve; dentro dela dá para responder com mensagem livre; fora dela só com modelo (template) aprovado.
- Conversa que começa por anúncio "Clique para WhatsApp": respostas dentro da janela são gratuitas e abrem uma janela gratuita de até 7 dias.
- A partir de 01/10/2026: mensagens de serviço voltam a ser cobradas, com 1.000 gratuitas por número por mês; sem forma de pagamento cadastrada até 30/09/2026 a loja deixa de receber essas mensagens além da cota; mensagem de utilidade dentro da janela deixa de ser gratuita.
- A cobrança em reais (BRL) começou em 01/07/2026. **Os valores exatos do Brasil ficam em tabelas (CSV/PDF) ligadas na página da Meta e não foram lidos.** Estimativas de terceiros (não oficiais, a conferir): utilidade ≈ R$ 0,04–0,05, autenticação ≈ R$ 0,15–0,19, marketing ≈ R$ 0,31–0,38 por mensagem. A página não menciona mensalidade da plataforma.
- Não confirmado: custo de um provedor intermediário (BSP) e do número de telefone dedicado.

**Maquininha Mercado Pago ligada ao programa (API Orders, tipo "point")** (fonte: documentação do Mercado Pago):
- Terminais listados na documentação: Point Smart 1, Point Smart 2, Point Pro 2 e Point Pro 3. Point Tap (celular) e Tap to Pay no iPhone **não aparecem** na documentação dessa API.
- Passos: criar loja e caixa (POS) pela API, parear o terminal pelo QR do aplicativo Mercado Pago, colocar o terminal em modo PDV, listar terminais, criar a ordem `POST /v1/orders` com valor, tipo de cartão (débito, crédito, voucher ou QR), parcelas (pré-seleção só em Pro 2 e Pro 3) e `terminal_id`. A ordem aparece na maquininha; o cliente aproxima, insere ou passa o cartão nela.
- Resultado chega por webhook (`order.processed`, `order.failed`, `order.canceled`, `order.expired`...), com assinatura `x-signature`; resposta em até 22 s; reenvio a cada 15 min. Cancelamento e estorno total (até 90 dias) existem na API.
- Reaproveita o que o programa já tem para o Pix: credencial do Mercado Pago, receptor de webhook e conferência.
