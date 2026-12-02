# Histórico dos planos (como estavam em 01/12/2026)

# Plano de trabalho do Nexus LS

Montado em 30/11/2026. Fazer na ordem: cada etapa só começa quando a anterior estiver conferida.
Detalhes e histórico: `docs/LISTA_DE_TRABALHOS.md` (os números de lá não foram reconferidos).

**Quem:** Loja = você faz · Dev = o Claude faz · Juntos = precisa de uma decisão sua antes.

## Já feito (até a 1.2.109)

- [x] ~~BarTender: "Salvar como padrão" guarda papel, impressora, desenho, tipo e quantidades~~
- [x] ~~Tamanhos das refs. 1014, 1020, 1013, 828 e 08261 acertados no cadastro~~
- [x] ~~Tamanhos na ordem de venda (P, M, G, GG, G1...)~~
- [x] ~~Gestão como app à parte, com cartão próprio no Hub e atalho no menu do Nexus~~
- [x] ~~PDV: botão "+ Tamanhos" no produto do carrinho~~
- [x] ~~Venda por cliente: desconto geral por peça, editável na venda~~
- [x] ~~Barra de rolagem cobrindo botões no Início e no Estoque~~
- [x] ~~Visual do BarTender (telas menores, menu recolhível)~~
- [x] ~~Ref. 829: fica como está~~

## Etapa 1. Conferir o que acabou de ser feito (Loja)

- [ ] Atualizar o próprio Nexus Hub e os programas para a 1.2.108
- [ ] BarTender: configurar a tela, clicar em "Salvar como padrão", fechar, abrir e ver se ficou igual
- [ ] PDV: abrir a ref. 828 e ver a ordem P, M, G, GG, G1, G2, G3, G4
- [ ] Conferir as peças das refs. 1014, 1020, 1013, 828 e 08261 depois da troca de tamanhos
- [ ] Hub: cartão "Nexus Gestão", com o Nexus aberto e fechado
- [ ] PDV: usar "+ Tamanhos" numa venda de teste
- [ ] Venda por cliente: mudar o desconto por peça e conferir o total
- [ ] Fazer uma troca de teste e imprimir o comprovante
- [ ] Imprimir uma etiqueta de peça com defeito
- [ ] Imprimir 2 etiquetas e passar o leitor

**Pronto quando:** tudo acima funcionar. O que falhar, mandar foto e dizer o que esperava.

## Etapa 3. Pequenos ajustes (Dev, até 1 dia cada)

1. [x] ~~Telas com botões cortados (conferência do caixa, Início e Estoque)~~ (1.2.106)
2. [x] ~~Estoque: menu "Mais", dica na busca e formulário reorganizado~~ (1.2.108)
3. [x] ~~Início: aviso do que falta configurar (custo, senha do backup, nuvem)~~ (1.2.109)
4. [x] ~~Registrar no log os erros hoje ignorados~~ (1.2.110)
5. [x] ~~Atualizar README e documentos antigos~~ (01/12)

**Pronto quando:** testes passando e versão nova publicada.

## Etapa 4. Dados da loja (Loja, pode andar junto com a etapa 3)

- [ ] Preço de custo dos produtos (usar a Planilha de custo no Estoque)
- [ ] NCM e dados fiscais, com o contador
- [ ] Fotos dos produtos
- [ ] Referência nos produtos que estão sem

**Pronto quando:** todo produto ativo tiver custo, NCM, foto e referência.

## Etapa 5. Segurança dos dados

- [ ] Ligar a senha dos backups (Loja)
- [ ] Conferir se o backup está chegando no Drive (Loja)
- [ ] Segunda cópia do backup em outro disco, com aviso de falha (Dev, 2 a 5 dias)
- [ ] Regras de segurança da nuvem, testadas (Dev, 2 a 5 dias)
- [ ] Se for usar a nuvem, ligar e conferir a fila (Juntos)
- [ ] Testar um Pix com pagamento real (Loja)

**Pronto quando:** existir uma cópia recente fora do disco principal e ela abrir.

## Etapa 6. Recursos novos (um de cada vez)

| Ordem | Recurso | Decidir antes | Tamanho |
|---|---|---|---|
| 1 | Mensagens para clientes (aniversário, cobrança, sumidos) | Os textos | 2 a 5 dias |
| 2 | Painel do dono no celular | O que mostrar e se funciona fora da loja | Mais de 2 dias |
| 3 | Licença por aplicativo | Preço e regra de cada um | 2 a 5 dias |

## Etapa 7. Projetos grandes (mais de uma semana cada)

- [ ] Loja Online: fotos, atacado, site público e pedido voltando ao Nexus (depende das fotos da etapa 4)
- [ ] NFC-e (depende de NCM, contador, certificado A1 e homologação)
- [ ] Estúdio de artes
- [ ] Maquininha ligada ao Nexus (só estudo por enquanto)
- [ ] Assinatura digital dos programas (comprar certificado)

## Como cada item é feito

1. Combinar o que se espera.
2. Fazer e testar.
3. Publicar a versão completa.
4. Você atualiza e confere na loja.
5. Marcar o item neste arquivo.


---

# Lista de trabalhos do Nexus LS

Levantada em 28/11/2026, na versão 1.2.91. Os números da loja são do banco deste computador (somente leitura).

Esforço: **P** até 1 dia · **M** 2 a 5 dias · **G** mais de uma semana (estimativa grossa).

## 1. Corrigir primeiro (achado nesta análise)

| # | Trabalho | O que foi visto | Esforço |
|---|---|---|---|
| 1.1 | ~~Impedir que os testes mexam nos dados reais~~ | **Feito na 1.2.92.** Os testes usam uma pasta temporária. | — |
| 1.2 | ~~Limpar o que já se acumulou~~ | **Feito em 29/11.** 396 backups repetidos e 53 PDFs de teste foram para a Lixeira (o espaço libera ao esvaziar). | — |

**29/11/2026:** 1.2.93 trouxe a planilha de custo (Estoque da loja > Planilha de custo), que facilita o item 2.3. 1.2.94 trouxe a LGPD por cliente. 1.2.95 trouxe a senha opcional dos backups.

## 2. Depende de você

| # | Trabalho | Situação |
|---|---|---|
| 2.1 | Atualizar para a 1.2.97 pelo Nexus Hub | Conferido em 29/11: o instalado em `C:\NexusLS\publicar` é o 1.2.88. |
| 2.2 | Testar etiquetas no papel | Descer 12 mm, escolher a tag, imprimir 2, passar o leitor. Reimprimir a Calça Tactel e a Camiseta Machão Super. |
| 2.3 | Informar o preço de custo | **Os 82 produtos ativos estão sem custo**, então lucro e margem não são confiáveis. |
| 2.4 | NCM e dados fiscais (com o contador) | Os 82 produtos ativos estão sem NCM. Trava a NFC-e. |
| 2.5 | Backup fora deste disco | Os backups ficam no mesmo C: do banco. Conferir se o envio ao Drive está chegando (não conferi). |
| 2.6 | Ligar a nuvem, se quiser usar | 712 itens na fila, todos pendentes. |
| 2.7 | Testar o Pix com pagamento real | Há 3 cobranças registradas, todas ainda "pendente". |
| 2.8 | Fotos dos produtos | Nenhum dos 82 tem foto; o catálogo online precisa delas. 9 estão sem referência. |

## 3. Roteiro do Hub (aprovado)

| # | App | Esforço | Precisa decidir antes |
|---|---|---|---|
| 3.1 | ~~Planilhas~~ | M | Feito na 1.2.97 (Gestão > Planilhas) |
| 3.2 | Mensagens a clientes (aniversário, cobrança, clientes sumidos) | M | Textos; o envio continua manual |
| 3.3 | Painel do dono no celular | M/G | O que mostrar; acesso fora da loja ou só na rede local |
| 3.4 | Licença por app | M | Preço e regra de cada app |
| 3.5 | Estúdio de artes | G | Escopo; há trabalho em andamento no Order Separator |

Já saíram: catálogo "Mais apps", Order Separator, Secretária, Orçamentos e Agenda de produção.

## 4. Pendências antigas que continuam abertas

### Segurança e dados
- ~~Criptografar os backups automáticos.~~ **Feito na 1.2.95**: falta ligar a senha em Configurações > Backup.
- Regras do Storage (não há `storage.rules`). **P**
- Testar as regras do Firestore no emulador (precisa de JDK 21). **P/M**
- Validação real da nuvem: o registro em `docs/VALIDACAO_NUVEM.md` está em branco. **M**
- ~~Exportação e anonimização por cliente (LGPD).~~ **Feito na 1.2.94**, na tela Clientes.
- Acesso ao Firebase por loja e usuário, App Check. **M**
- Banco local criptografado (decisão de produto). **G**
- Assinatura digital dos `.exe` (precisa comprar o certificado). **P**

### Recursos
- ~~Assistente de primeiro uso.~~ **Feito na 1.2.96.**
- ~~Tela do cliente no caixa.~~ **Feito na 1.2.96.**
- NFC-e (contador, certificado A1, homologação). **G**
- Pix SyncPay: só a tarifa está no código, não a integração. **M**
- Maquineta de cartão ligada ao Nexus (só estudo). **M/G**
- Loja Online: fotos do Life, atacado, link/QR, site público e pedido voltando ao Nexus. **G**

## 5. Arrumação

- ~~Pastas de trabalho antigas.~~ **Removidas em 29/11.**
- Order Separator (`E:\estamparia-manager`): não juntado de propósito; há trabalho em andamento sem commit. **P**
- Atualizar `docs/ROADMAP_PENDENCIAS.md` e `PRESERVAR.md`, que ainda citam coisas já resolvidas. **P**

## Ordem sugerida

1. 1.1 e 1.2.
2. 2.1 a 2.3.
3. 3.1 Planilhas (uma planilha para preencher o custo dos 82 produtos resolve o 2.3).
4. 3.2 Mensagens a clientes.
5. Segurança da seção 4, antes de vender o programa para outra loja.

## Varredura de melhorias (30/11/2026, versão 1.2.97)

Esforço: **P** até 1 dia · **M** 2 a 5 dias · **G** mais de uma semana.

### A. Corrigir (defeitos encontrados)

**Conferido em 01/12/2026: A1 a A4 e B1 a B4 estão feitos (até a 1.2.109).**

| # | Melhoria | O que foi visto | Esforço |
|---|---|---|---|
| A1 | Apagar os instaladores baixados | `%LOCALAPPDATA%\NexusLS\atualizacao` tem 3,3 GB. A limpeza só apaga `NexusLS-*.exe`, não `atualizador-*.exe` nem `NexusBarTender-*.exe`. | P |
| A2 | "Faltam R$ ..." no pagamento sair em vermelho | No PDV, quando o valor recebido é menor que o total, o aviso aparece em verde, como se fosse troco. | P |
| A3 | Tela de conferência do caixa cortada | Em 1400x820 as duas explicações aparecem cortadas e o botão de confirmar fica abaixo da dobra. | P |
| A4 | Barra de rolagem por cima de botões | Início em 1100x700 (botão do PDV) e formulário do Estoque (Copiar da base). | P |

### B. Usabilidade

| # | Melhoria | Esforço |
|---|---|---|
| B1 | Estoque: juntar os botões secundários (exportar, importar, planilha, mesclar) num menu "Mais" | P |
| B2 | Estoque: texto de dica na caixa de busca | P |
| B3 | Estoque: reorganizar o formulário (metade esquerda vazia ao lado de NCM/CFOP) | P |
| B4 | Início: avisar o que falta configurar (custo, senha do backup, nuvem) | P |

### C. Segurança dos dados

| # | Melhoria | Esforço |
|---|---|---|
| C1 | Segunda cópia do backup fora do C: (há D: e E:) e aviso quando o envio ao Drive falhar | M |
| C2 | Ligar a senha dos backups (ação sua) | P |
| C3 | Regras do Storage e do Firestore por loja, testadas no emulador | M |
| C4 | Assinar os programas (precisa comprar certificado) | P |

### D. Manutenção

| # | Melhoria | Esforço |
|---|---|---|
| D1 | Registrar no log os erros hoje ignorados (49 blocos `catch` vazios, vários no atualizador e no instalador) | P/M |
| D2 | Dividir os arquivos grandes (`Atualizador/MainWindow.xaml.cs` tem 1.966 linhas) | M |
| D3 | README parado na versão 1.2.29; `ROADMAP_PENDENCIAS.md` e `PRESERVAR.md` desatualizados | P |
| D4 | Corrigir o teste de backup que falha de vez em quando | P |
| D5 | Fila da nuvem com 712 itens e crescendo, sem nuvem configurada: não enfileirar ou compactar | P/M |
| D6 | `publicar` (2,1 GB) e `publicar_release` (914 MB) guardam instaladores antigos (decisão sua apagar) | P |

Pacotes: nenhum com vulnerabilidade conhecida.

**Atualização:** o item 2.1 está feito (instalado: 1.2.97).

## Limite desta análise

Conferi documentos, código, branches, releases, CI (verde) e o banco da loja. Não abri o programa instalado para testar tela por tela, então pode haver defeito que só aparece no uso.


---

Nota de 01/12/2026: os planos "Ajustes de novembro", "Próxima fase", "NCM, CFOP e aniversário" e o "Roadmap de pendências" foram reunidos em `PLANO_UNICO.md`. Os textos originais continuam no Git (`git log -- docs/PLANO_PROXIMA_FASE.md`).
