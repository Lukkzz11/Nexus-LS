# Pagamento dividido na venda (dinheiro + Pix + cartão + prazo)

**Situação (11/12/2026): feito e publicado. Lucas mandou começar sem responder as 4 perguntas; usei o padrão proposto.**

Como ficou:
- Tabela `PagamentosVenda` + coluna `Venda.PrazoParteCentavos` (migração `PagamentoDividido`). `Venda.Partes()` devolve as partes (ou uma só, nas vendas antigas), então relatório antigo não muda.
- Máximo 4 partes, uma de cada tipo: dinheiro, Pix, cartão (débito ou crédito) e a prazo. Sem cheque e sem vale-troca no dividido.
- A prazo: vencimento padrão de 30 dias (o mesmo de hoje); o cliente vem do painel da direita do PDV.
- Caixa, cartões a liquidar, conta do cliente, limite de crédito, financeiro, relatórios, CSV/planilhas, cupom, comprovante PDF, NFC-e (um `detPag` por parte) e pacote da nuvem leem as partes.
- PDV: **F9** na tela de pagamento abre "Dividir o pagamento" (Total, Já lançado, Falta, lista com X, Enter lança, Enter com Falta R$ 0,00 finaliza, Esc volta).
- ERP: continua só leitura; vai a forma principal (a de maior valor).
- Pix automático (gateway) ainda não funciona na venda dividida: o PDV avisa e pede Pix manual ou uma forma só.
- Desempenho de vendas (por produto) ainda agrupa a venda dividida pela forma principal.

Texto do plano original abaixo.

## O pedido

O cliente paga uma parte em uma forma e outra parte em outra (ex.: R$ 50 em dinheiro e R$ 30 em Pix). O mesmo vale para o prazo: uma parte na hora e o resto a prazo (fiado), na conta do cliente.

## Como é hoje

- Uma venda tem **uma única forma de pagamento** (`Venda.FormaPagamento`, enum em `Core/Models/FormaPagamento.cs`: Dinheiro, Pix, Débito, Crédito, Cheque, APrazo, ValeTroca).
- Já existe **um caso de pagamento em duas partes**: o vale-troca. `Venda.ValeTrocaCentavos` é uma parte do total paga com o vale, e `ValorPagoCentavos` (total menos vale) é o que entrou pela forma escolhida. Esse caminho prova que o sistema aguenta duas partes, mas só para o vale.
- O fluxo do PDV (`FluxoPdv.cs` e `PdvViewModel.Pagamento.cs`) escolhe uma forma, e o troco só vale para dinheiro.
- O acréscimo do crédito (5%, 7%, 9% ou 10% por parcelas) é calculado sobre **o resto inteiro** (`VendaService.CalcularPagamento`).

## Onde a forma única está espalhada (o que o pagamento dividido toca)

Cerca de 50 arquivos leem `FormaPagamento`. Os pontos que mudam de verdade:

| Área | Arquivo | O que acontece hoje | O que precisa mudar |
|---|---|---|---|
| Gravar a venda | `VendaService.FinalizarAsync` / `CalcularPagamento` | uma forma, um troco, um cheque, um pedido a prazo | gravar várias partes; acréscimo só na parte do crédito; troco só na parte em dinheiro; cheque e pedido só da parte correspondente |
| Caixa | `CaixaService` (`Soma(FormaPagamento…)`) | soma a venda inteira na forma dela | somar cada parte na sua forma (gaveta só recebe a parte em dinheiro) |
| Cartões a receber | `CartaoEChequeService` | uma venda de cartão = um valor | uma linha por parte de cartão, com as parcelas dela |
| Prazo / conta do cliente | `ContaCorrente`, `TituloPrazoService`, `ClienteService`, `ClienteService.Lgpd` | o título é a venda inteira (`TotalCentavos`) | o título é só a parte a prazo; limite de crédito conferido só nela |
| Cancelar / trocar | `VendaService.CancelarAsync`, `TrocaService` | desfaz uma forma | desfazer todas as partes (e devolver cada uma) |
| Relatórios | `RelatorioService`, `ResumoVendas`, `DesempenhoVendas`, `RelatorioFinanceiro`, `PosicaoFinanceiraService`, `RelatorioDiaPdf`, `ExportadorCsv`, `PdfsDoNexus` | agrupam por forma | agrupar por parte |
| Cupom e PDF | `MontadorCupom`, `ComprovanteEstreito`, `DocumentosPdf` | uma linha "Forma de pagamento" | uma linha por parte, com valor (e troco, se houver dinheiro) |
| NFC-e | `MontadorNfce` | um `detPag` (já tem o do vale-troca à parte) | um `detPag` por parte; o leiaute da NFC-e aceita vários |
| ERP | `GravadorErp`, `ImportadorErp` | uma forma | **só leitura** (regra do Lucas: nunca gravar no Firebase real do ERP). Ver "Riscos". |
| Nuvem e celular | `PacoteLoja`, `Operacional`, `NexusLS.Movel/VendasMovel` | mandam uma forma | mandar a lista de partes |
| Telas | `PdvViewModel*`, `VendaClienteViewModel`, `VendaAtacadoViewModel`, `VendasViewModel`, `DialogoPagamento`, `Conversores` | uma forma | tela de pagamento nova e detalhe da venda com as partes |

## Proposta

### 1. Dados

- **Tabela nova `PagamentosVenda`**: `Id`, `VendaId`, `Forma`, `ValorCentavos`, `Parcelas` (só crédito), `ValorRecebidoCentavos` e `TrocoCentavos` (só dinheiro), `Vencimento` (só prazo). Sincronizável como as outras (`EntidadeSincronizavel`), com migração.
- **`Venda.FormaPagamento` continua** e passa a ser a "forma principal" (a de maior valor). Assim nada que já lê esse campo quebra de uma vez, e as vendas antigas seguem valendo.
- **Vendas antigas não são mexidas.** Um auxiliar `Venda.Pagamentos` devolve a lista: se a venda tem partes gravadas, usa elas; se não tem, devolve uma parte só com `FormaPagamento` e `ValorPagoCentavos`. Todo relatório passa a ler por esse auxiliar. É a mudança que mais reduz o risco.
- O vale-troca continua como está (`ValeTrocaCentavos`) e vale como "parte" a mais só na exibição.
- Dinheiro em centavos, venda e baixa de estoque na mesma transação, nada apagado e trilha de atividades continuam valendo (`PRESERVAR.md`).

### 2. Regras

1. **A soma das partes é igual ao total a pagar** (total menos vale-troca). Se faltar ou sobrar, a venda não finaliza.
2. **Desconto** vale para a venda toda, antes de dividir.
3. **Crédito:** o acréscimo é calculado só sobre a parte paga no crédito. O total da venda sobe só por essa parte, então a conta é refeita quando a parte do crédito muda.
4. **Dinheiro:** o troco só existe na parte em dinheiro (valor recebido menos a parte em dinheiro). Pix e cartão pagam exatamente a parte.
5. **A prazo:** exige cliente. O limite de crédito é conferido só sobre a parte a prazo. Só a parte a prazo vira título na conta do cliente e vira pedido de separação, com vencimento.
6. **Cheque:** vira cheque "em compensação" só com o valor da parte em cheque.
7. **Limite de partes:** proposta de no máximo 4 por venda (uma de cada tipo: dinheiro, Pix, cartão e prazo), para a tela ficar simples. Duas partes da mesma forma não fazem sentido. A confirmar com o Lucas.
8. **Cancelar:** desfaz todas as partes. A parte a prazo some da conta do cliente; as outras são devolvidas como hoje.

### 3. Tela do PDV

Mesma ideia do desenho aprovado em 11/12/2026:

- Faixa com **Total, Já lançado e Falta**.
- Lista das partes lançadas, cada uma com o X para remover.
- Botões para pagar **o que falta** com Dinheiro, Pix, Débito, Crédito (parcelas) ou A prazo (só com cliente).
- O botão "Finalizar venda (Enter)" só fica pronto com Falta = R$ 0,00.
- **Pagamento de uma forma só continua igual e rápido:** Enter já finaliza como hoje. O dividido é um caminho a mais ("Dividir pagamento"), não troca o fluxo do teclado.
- Atalhos sugeridos: D (dinheiro), P (Pix), C (cartão), A (a prazo), mantendo as setas e o Enter do fluxo atual.

## Fases (cada uma com `dotnet test` verde e release)

1. **Núcleo:** tabela, migração, auxiliar `Venda.Pagamentos`, `VendaService` aceitando partes, regras e testes. Sem mudar a tela (as vendas de uma forma continuam idênticas).
2. **Relatórios e caixa:** `CaixaService`, cartões a receber, prazo/conta do cliente, cancelamento, trocas, Financeiro e CSV lendo por `Venda.Pagamentos`. Conferir que os totais das vendas antigas não mudam.
3. **Tela do PDV** e detalhe da venda, com capturas antes e depois (padrão `NEXUSLS_PRINTS`).
4. **Cupom, PDFs (comprovante do WhatsApp) e NFC-e** com uma linha por parte.
5. **Nuvem, celular e ERP:** pacote com a lista de partes; ERP continua só leitura.

## Testes a escrever

- Soma das partes diferente do total: recusa.
- 50 dinheiro + 30 Pix + 20 a prazo: caixa, título e pedido corretos; troco só do dinheiro.
- Crédito em parte: acréscimo só sobre a parte do crédito.
- A prazo sem cliente: recusa; acima do limite: recusa só pela parte a prazo.
- Cancelar venda dividida: estoque devolvido, título removido, caixa reajustado.
- Venda antiga (sem partes): relatórios iguais aos de antes.
- Troca com vale-troca e pagamento dividido na mesma venda.
- Idempotência (`ChaveUnica`): o mesmo envio duas vezes não grava duas vezes.

## Riscos

- **Caixa e conferência do fechamento** são o ponto mais sensível: um erro aqui some dinheiro. Por isso a fase 2 vem antes da tela.
- **ERP:** hoje o ERP recebe uma forma por venda. Pagamento dividido não pode ser gravado lá (a regra é só ler). Quando a venda do Nexus for lida pelo ERP ou espelhada, a parte principal vai como forma e o restante fica em observação. A confirmar com o Lucas se isso basta.
- **Relatórios que somam por forma** podem contar a venda inteira na forma principal se algum ficar sem ler `Venda.Pagamentos`. Mitigação: lista dos 50 arquivos acima e teste de totais antes/depois.
- **Sincronização:** celulares e nuvem antigos não conhecem as partes. O pacote novo continua mandando a forma principal além da lista.

## A confirmar com o Lucas

1. Limite de 4 partes (uma de cada forma) está bom?
2. A prazo parcial: o vencimento é um só (30 dias, por exemplo) ou o cliente escolhe a data na hora?
3. No ERP, basta a forma principal mais observação?
4. Atalhos D, P, C e A estão bons, ou prefere outro jeito de escolher a forma?

## Correções da análise de 12/12/2026 (v1.2.218)

- Toda consulta de venda agora traz as partes do pagamento sozinha (`AutoInclude` no `PdvDbContext`): cupom impresso, relatório por período, demonstrativo, nuvem, ficha do cliente e PDFs enxergam a venda dividida.
- ERP: numa venda dividida só a parte a prazo vira título e dívida do cliente (antes: 0 ou o total); o documento da venda leva `infoPagamento.partes`. Continua desligado por padrão (`GravacaoAtivada`).
- Filtro de forma na lista de vendas acha a venda por qualquer parte; Consultor e PDF do cliente somam por parte.
- Testes lendo a venda do banco: `VendaDivididaLidaDoBancoTests`.

## Parcelas do crediário (13/12/2026)

- **Venda a prazo simples:** no PDV, depois de escolher o cliente, os botões **−** e **+** escolhem de 1 a 12 parcelas (uma por mês, de 30 em 30 dias).
- **Pagamento dividido (F9):** na forma "A prazo", **↑** e **↓** escolhem as parcelas da parte a prazo (as outras partes não parcelam desse jeito; o crédito do cartão continua de 1 a 4).
- **Como a dívida fica:** cada parcela é um título do cliente (`ContaCorrente`), a última leva a sobra dos centavos, e o pagamento do cliente abate a mais antiga primeiro. As regras de cancelar, trocar e mudar de cliente olham a venda inteira (`ContaCliente.DaVenda`).
- **Limite conhecido:** ajuste de título (valor ou vencimento) só vale em venda de uma parcela só.
- **Testes:** `tests/NexusLS.Tests/CrediarioParceladoTests.cs`.
