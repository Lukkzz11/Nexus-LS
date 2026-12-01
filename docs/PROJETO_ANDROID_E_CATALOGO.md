# Projeto: app Android e app Catálogo no Hub

Desenho de 01/12/2026, pedido pelo Lucas. Dois projetos separados. Nada aqui foi construído ainda; este arquivo fixa o caminho e as etapas.

---

## A. App Catálogo dentro do Nexus Hub

**Pedido:** o editor do catálogo e o publicador de catálogo saem da Gestão e viram um app próprio, com cartão no Hub (como o BarTender e a Gestão).

### Situação hoje
- Já existe o programa `NexusLojaOnline.exe` (`src/NexusLS.LojaOnline`): abre o **editor do catálogo e da vitrine** (a página de `web/catalogo` dentro do WebView2), lê os produtos do banco do Nexus e **publica no Firebase** quando o dono clica.
- O Hub só **atualiza** esse programa se ele já estiver instalado. Não há cartão para abri-lo, e o instalador não o coloca no computador.
- Na Gestão ainda existem duas coisas: o item **Editor do catálogo** e a tela **Catálogo online** (configurar o Firebase, "Atualizar Firestore", fila de envio, importar do ERP Life).

### Etapas
1. **Cartão no Hub** ("Nexus Catálogo"): abrir o programa, mostrar versão e estado, instalar ou atualizar como os outros apps. O instalador passa a incluir o `NexusLojaOnline.exe` (com opção para não instalar).
2. **Gestão aponta para o app:** o item "Editor do catálogo" vira um botão "Abrir o Nexus Catálogo" (abre o app, ou avisa que falta instalar). Nada é apagado ainda.
3. **Mover a tela "Catálogo online"** (Firebase, Atualizar Firestore, fila, importar do Life) para dentro do app Catálogo. É a parte grande: as telas hoje vivem em `NexusLS.App`; é preciso compartilhar os ViewModels (projeto comum) ou levar as telas para o app novo. Só depois disso se tira da Gestão.
4. **Nome e ícone próprios** ("Nexus Catálogo"), e a Loja Online (fotos, atacado, link, QR, site público, pedido de volta) segue como evolução desse mesmo app.

Cada etapa sai em versão própria, com testes e sem apagar nada da Gestão antes de a nova tela estar testada na loja.

### Risco
- A Gestão e o app Catálogo abrem o mesmo banco. O app já abre o banco só para ler produtos; a publicação usa o Firebase do catálogo, nunca o do ERP (regra `GuardaErp`).

---

## B. App Android

**Pedido:** app para o celular, **fora da Play Store** (arquivo `.apk` baixado e instalado por fora). Deve fazer quase o mesmo que o Nexus e ter as etiquetas embutidas. Hoje existe o Nexus Móvel (página no navegador, só leitura, só no Wi-Fi da loja).

### Caminho em marcos (cada um já é útil)
| Marco | O que entrega | Esforço |
|---|---|---|
| **M1: app instalável** | `.apk` que abre o Nexus Móvel (Produtos, Vendas, Painel) dentro do app, com **câmera ao vivo para ler código de barras** (hoje o navegador não deixa em HTTP), guarda endereço e PIN, avisa quando o computador está fora do ar | M |
| **M2: HTTPS local e atualização** | certificado local para câmera e instalação completa; o app confere uma versão nova e baixa o `.apk` do GitHub (mesmo esquema de release do Nexus) | M |
| **M3: conferência de estoque** | **Feito em 01/12** como aba Contagem do Nexus Móvel: o celular conta, o servidor guarda num arquivo próprio e gera a planilha que o Nexus já importa (sem gravar no banco). Funciona no app e no navegador | M/G |
| **M4: etiquetas** | escolher produto e tamanho e imprimir etiqueta em impressora Bluetooth/Wi-Fi, ou mandar imprimir no computador | G |
| **M5: venda e demais telas** | só depois, uma tela por vez | G |

### Estado do M1 (01/12/2026)
- Projeto `src/NexusLS.Android` (.NET MAUI, só Android; fora de `NexusLS.slnx` de propósito, para não pesar no CI). Gera `br.com.nexusls.movel.apk` (cerca de 30 MB): abre o Nexus Móvel dentro do app, guarda o endereço do computador, botão **Ler código** com a câmera (ZXing) que escreve o código no campo da página, e aviso quando o computador não responde.
- Compila. **Não foi testado num aparelho**: não havia celular nem emulador. Falta: instalar o `.apk` no celular, conferir o PIN, a câmera e o aviso de computador fora do ar.
- Falta para entregar: chave de assinatura própria e fixa (hoje usa a chave de depuração; trocar a chave obriga a desinstalar o app), ícone próprio, e o `.apk` na release do GitHub.
- Build: `dotnet build src/NexusLS.Android -c Release -f net10.0-android -p:AndroidSdkDirectory=C:ndroidsdk -p:AndroidPackageFormat=apk` (precisa da carga `maui-android` e do SDK em `C:ndroidsdk`, instalados neste computador).

### Ambiente de teste neste computador (01/12/2026)
- Android Studio instalado; SDK em `C:ndroidsdk` (variáveis `ANDROID_HOME` e `ANDROID_SDK_ROOT` do usuário apontam para ele); JDK 21 em `C:\Program Files\Eclipse Adoptium`.
- Aparelho virtual **Edge_40** (perfil do Motorola Edge 40: 1080x2400, 402 dpi, 4 GB, Android 14 com serviços Google, câmera traseira = webcam do computador). Abrir: `C:ndroidsdk\emulator\emulator.exe -avd Edge_40`.
- **O emulador ainda não abre**: a virtualização está desligada no BIOS (VT-x ou SVM) e o driver do hipervisor não está instalado. Depois de ligar no BIOS, ativar "Plataforma do Hipervisor do Windows" e reiniciar. Alternativa: celular de verdade por cabo USB com depuração ligada.

### Decisão técnica recomendada
- **.NET MAUI (Android)**, em C#, para reaproveitar o `NexusLS.Core` (regras de código de barras, tamanhos, dinheiro). O app conversa com o computador da loja pela API do Nexus Móvel; o banco continua **só no computador** (uma fonte da verdade, sem sincronização nova).
- Alternativa mais leve para M1: Kotlin com WebView. Perde o reaproveitamento do Core e a mesma linguagem do resto; só vale se o MAUI der problema.
- Fora do Wi-Fi da loja: só quando houver nuvem validada (hoje não). Vira marco próprio.

### O que precisa no computador de desenvolvimento
- Carga de trabalho MAUI do .NET e Android SDK (alguns GB; o JDK 21 já está instalado). Hoje **não há** carga de trabalho nem Android SDK neste computador.
- Um celular Android para testar (ou o emulador do Android Studio).

### Perguntas que continuam abertas (não bloqueiam o M1)
- Quais telas vêm primeiro depois do M1 (estoque, vendas, etiquetas)?
- Precisa funcionar fora do Wi-Fi da loja? (muda tudo a partir do M3)
- Que impressora de etiqueta o celular deve usar?

## Nexus Mobile pela nuvem (decidido em 01/12, sem IP)

**Pedido:** o app abrir sem pedir endereço do computador e trazer o que o Nexus normal tem. O Nexus é um programa de Windows, então o celular não roda ele: o celular passa a ler a **nuvem (Firebase da própria empresa)**, que o Nexus já alimenta.

**O que já está na nuvem hoje (não precisa criar):** projeto operacional (`MontadorOperacional`): vendas com itens, turnos/movimentos/fechamentos de caixa, clientes, fornecedores, compras, pedidos, lançamentos e contas financeiras, cheques, matéria-prima, ordens de produção. Projeto do catálogo: produtos (preço, estoque) e resumo por dia/loja.

| Etapa | O que faz | Observação |
|---|---|---|
| **N1: parear sem IP** | **Feito (v1.2.120)**: o Nexus mostra um código (QR) com projeto, chave e conta; o celular lê uma vez e guarda. Nunca mais pede endereço | A senha não vai no código: o usuário digita no celular (ou o código é de uso único) |
| **N2: telas de leitura** | Produtos/estoque, vendas do dia, caixa, clientes, contas a pagar/receber, painel | Só leitura; funciona fora da loja e com o PC desligado (mostra o que o Nexus enviou por último) |
| **N3: contagem de estoque** | A contagem grava em coleção própria na nuvem; o Nexus importa em Planilhas > Contagem | Mantém a regra: o celular não altera o estoque direto |
| **N4: ações com permissão** | Cadastro rápido de cliente, baixa de conta, etc. | Exige regras do Firestore por usuário (tests/regras-firebase) antes |

**Limites honestos:** o que não está na nuvem não aparece (estoque por tamanho precisa ser conferido: hoje o catálogo leva o total); venda/PDV completo no celular não está previsto; as regras do Firestore por loja ainda não foram publicadas (aguarda a lista de e-mails).
