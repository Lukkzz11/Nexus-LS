# Roadmap de pendências do Nexus LS

Revisto em 01/12/2026, na versão 1.2.112. Só o que continua em aberto; o que já foi entregue está no histórico do Git.

Legenda de esforço: **P** = até 1 dia; **M** = 2 a 5 dias; **G** = mais de uma semana (estimativa grossa, sem contar espera externa).

| # | Pendência | Por que ficou | Esforço | Pré-requisitos |
|---|---|---|---|---|
| 1 | **Criptografia do banco local** (SQLCipher ou equivalente) | Decisão de produto: mexe em backup, restauração, migrações, atualizador, desempenho e suporte. Um banco criptografado sem plano de chave pode virar perda total de dados. | **G** | Prova de conceito em branch separada; provider EF Core compatível; definição de chave (DPAPI + recuperação); testes de migração/restauração; aval do produto. |
| 3 | **Teste real com Firebase** (projetos A e B) | Falta credencial de um projeto de teste e **JDK 21** para o emulador. O envio só foi validado contra servidor simulado. | **M** (execução) / **G** (correções que aparecerem) | Projeto Firebase de teste, usuários de teste, regras publicadas, internet e o roteiro `docs/VALIDACAO_NUVEM.md`. |
| 4 | **Testes das regras do Firestore no emulador** | Os arquivos `firebase/firestore.rules` e `firebase/firestore.operacional.rules` nunca rodaram em emulador. Não há suíte de regras no repositório. | **P/M** | Node 20, `firebase-tools`, JDK 21 e uma suíte com `@firebase/rules-unit-testing` (ou validação manual documentada). |
| 5 | **NFC-e / fiscal** | Fora do escopo atual e sem código. Depende de decisão contábil/fiscal e de integração com SEFAZ. | **G** | Contador, certificado digital A1, definição de regime/UF, biblioteca ou serviço de emissão, homologação e testes. |
| 8 | **Assinatura de código obrigatória** | O script já suporta, mas falta o certificado. Sem certificado de Code Signing, a assinatura não passa a validação `Valid` e o Windows mostra "editor desconhecido". | **P** (script) + obtenção externa | Certificado de assinatura de código (ICP-Brasil ou AC internacional); decidir onde guardar a senha do `.pfx` com segurança; testar em máquina limpa. |
| 9 | **Expurgo/anonimização de dados comerciais e históricos** | A retenção de fila e logs já foi entregue. O expurgo de venda/cliente/fornecedor depende de prazos legais e de uma rotina que não viole a regra "nada é apagado" sem trilha. | **M** | Prazos definidos com contador/advogado; rotina com atividade, "legal hold" e anonimização; testes. |
| 11 | **Acesso ao Firebase operacional (App Check, custom claims, auditoria)** | Hoje a proteção é uma lista fixa de e-mails; não há permissão por loja/usuário, App Check nem retenção no Firestore. | **M** | Console Firebase, decisão de modelo de acesso, ajuste no `ServicoLogin`/destino, regras novas testadas no emulador e DPA com o provedor. |
| 12 | **Regras de Storage** | Não há `storage.rules` no repositório; as fotos dependem de configuração manual no console. | **P** | Definir se a leitura é pública (catálogo) e a escrita só autenticada; criar o arquivo, testar no emulador e publicar. |
| 13 | **Proteção do computador e do perfil do Windows** | Medida operacional, não de código: BitLocker, conta individual por funcionário, bloqueio de tela e restrição da pasta de backup. | **P** | Notebooks com TPM/BitLocker; política da loja; treinamento da equipe. |
| 14 | **Aviso de privacidade e contrato/DPA** | Depende de revisão jurídica e do fornecedor (Google/Firebase). | **P/M** (jurídico) | Texto aprovado pelo responsável; canais de contato; DPA do Firebase/Google. |

## Sequência sugerida

1. **Segurança dos dados:** segunda cópia do backup fora do disco principal, regras no emulador (4) e do Storage (12).
2. **Antes de vender para cliente novo:** validação real da nuvem (3) e acesso ao Firebase por loja (11).
3. **Quando houver o que falta de fora:** assinatura (8, certificado) e NFC-e (5, contador).
4. **Decisão de produto:** banco criptografado (1).
