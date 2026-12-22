# Nexus Mobile — ficha completa do projeto

Documento de passagem para quem for desenvolver o app (inclusive outra IA, como o Gemini pelo Anti-Gravity). Reúne tudo o que se sabe do Nexus Mobile em 12/12/2026: o que existe, onde está, como compilar, o que falta e as regras que não podem ser quebradas.

> Dono do projeto: Lucas. Idioma de trabalho: português do Brasil, linguagem simples nas telas e mensagens.

---

## 1. O que é

App **Android** (arquivo `.apk`, instalado por fora da Play Store) que leva ao celular parte do que o Nexus (programa de Windows da loja) faz.

**Pedido do Lucas (12/12/2026):**
- Fazer no celular algumas coisas do Nexus normal: **vendas**, **conferir estoque** e **relatórios** (receber todos os relatórios).
- **Enviar PDF ao cliente** pelo celular (ex.: fez uma venda, manda o PDF/comprovante).
- **Conexão com a nuvem pelo Firebase**, com dados guardados lá.
- Fora do escopo desta conversa: o envio de comprovante pelo WhatsApp (outro assunto, ver `docs/WHATSAPP_COMPROVANTE.md`).
- O Lucas vai mandar **prints de tela** como referência visual antes de as telas serem feitas.

---

## 2. Onde está tudo (caminhos)

| O quê | Onde |
|---|---|
| Repositório | `C:\NexusLS` (branch atual: `feat/nexus-catalogo-wpf`; principal: `main`) |
| Código do app Android | `C:\NexusLS\src\NexusLS.Android` (**fora** de `NexusLS.slnx` de propósito, para não pesar no CI) |
| Regras compartilhadas (C#) | `C:\NexusLS\src\NexusLS.Core` (código de barras, tamanhos, dinheiro, pareamento) |
| Pareamento (QR) no Core | `src/NexusLS.Core/Sincronizacao/Operacional/DadosDePareamento.cs` e `PareamentoMobile.cs` |
| Servidor Nexus Móvel (PC da loja) | `src/NexusLS.Movel` (Kestrel, porta 5123, tela web em `wwwroot`) |
| Testes do pareamento | `tests/NexusLS.Tests/PareamentoMobileTests.cs` |
| Testes do Nexus Móvel | `tests/NexusLS.Movel.Tests` |
| Regras do Firestore (testes) | `tests/regras-firebase` |
| APK pronto (última release local) | `publicar_release/NexusMobile.apk` (+ `.sha256`), ~30 MB, de 07/12/2026 |
| Script de release completa | `publicar-tudo.ps1` (gera o APK assinado na seção "Nexus Mobile", linhas ~80–108) |
| Release pública | GitHub `Lukkzz11/Nexus-LS---Update` (releases/latest) |
| Android SDK | `C:\androidsdk` (variáveis `ANDROID_HOME` e `ANDROID_SDK_ROOT` do usuário apontam para lá). Tem `platform-tools` (adb), `emulator`, `system-images`, `cmdline-tools` |
| JDK | JDK 21 em `C:\Program Files\Eclipse Adoptium` |
| Chave de assinatura | `%LOCALAPPDATA%\NexusLS\chaves\nexus-mobile.keystore` (senha no arquivo ao lado, na variável `NEXUS_MOBILE_SENHA` durante a release). **Fora do repositório. Nunca commitar. Fazer cópia de segurança.** |
| Documentos relacionados (resumidos nos capítulos 15 a 21 deste arquivo) | `docs/NEXUS_MOVEL.md`, `docs/PROJETO_ANDROID_E_CATALOGO.md`, `docs/FIREBASE_MESMO_BANCO_DO_ERP.md`, `docs/GRAVACAO_DADOS_E_FIREBASE.md`, `docs/VALIDACAO_NUVEM.md`, `docs/REGRAS_FIRESTORE_POR_LOJA.md`, `docs/LICENCAS_FIREBASE.md`, `ARQUITETURA_SINCRONIZACAO.md` |
| Outro app Android (NÃO é este) | `central-documentos/` (Capacitor + web; comprovantes/documentos). Não misturar. |

---

## 3. Tecnologia e decisão de linguagem

- **.NET MAUI (C#), só Android**, alvo `net10.0-android`. Projeto `NexusLS.Android.csproj`.
- Motivo: reaproveita o `NexusLS.Core` (mesmas regras do PDV), mesma linguagem do resto do Nexus, e o projeto já compila e gera APK assinado.
- Identificador: `br.com.nexusls.mobile` (o app antigo de teste "Nexus Móvel" tinha outro id; deve ser desinstalado).
- Nome na tela: **Nexus Mobile**. Versão do app = a mesma do Nexus (`ApplicationVersion = maior*1.000.000 + menor*1.000 + correção`; no csproj hoje 1.2.118 / 1002118, a release passa a versão real por parâmetro).
- Android mínimo: API 21.
- Alternativa descartada por enquanto: Kotlin com WebView (perde o reaproveitamento do Core).
- Carga de trabalho `maui-android` do .NET já instalada (SDK .NET 10.0.400).

---

## 4. O que já está pronto

Código atual (~540 linhas de C#):

| Arquivo | Função |
|---|---|
| `MauiProgram.cs`, `App.xaml(.cs)`, `AppShell.xaml(.cs)` | Inicialização e navegação (Shell com uma única rota, `MainPage`) |
| `MainPage.xaml(.cs)` | Tela principal: abre o Nexus Móvel (WebView) pelo endereço da rede da loja, botão de ler código, aviso de computador fora do ar, entrada para parear/entrar |
| `LeitorPage.cs`, `LeitorDeCamera.cs` | Leitura de código de barras pela câmera (ZXing) |
| `EntrarPage.cs` | Tela de login (e-mail e senha do usuário) |
| `NuvemDaLoja.cs` | Guarda o pareamento (Preferences) e o login; faz login por `identitytoolkit.googleapis.com` (`signInWithPassword`); guarda **só o refresh token** no `SecureStorage`; traduz erros para português |
| `AtualizadorDoApp.cs`, `InstaladorDeApk.cs` | Consulta `releases/latest` do GitHub, compara versão, baixa `NexusMobile.apk`, confere SHA-256 e abre o instalador do Android. Só aceita HTTPS do GitHub. Usa `FileProvider` |
| `Platforms/Android/AndroidManifest.xml` | Permissões: INTERNET, ACCESS_NETWORK_STATE, CAMERA, REQUEST_INSTALL_PACKAGES. `usesCleartextTraffic=true` (o PC da loja fala HTTP na rede local) |

**Etapa N1 (feita, v1.2.120): parear sem IP.** No Nexus do PC: *Conexão com a nuvem > ERP PDV Life > Parear o celular (QR)*. O QR leva só **projeto, chave pública da API e empresa**, nunca senha. No celular: *Ler QR do Nexus* e depois e-mail e senha do mesmo usuário do ERP. *Sair e desparear* apaga tudo.

**Nexus Móvel (servidor no PC, funciona só no Wi-Fi da loja):** abas Produtos, Vendas, Painel do dono e Contagem de estoque, somente leitura (a contagem grava só em arquivo próprio `contagem-movel.json`, que vira planilha CSV importada pelo Nexus). Protegido por PIN de 6 dígitos. Detalhes em `docs/NEXUS_MOVEL.md`. O app ainda abre isso como caminho alternativo ("Abrir na rede da loja").

---

## 5. O que falta fazer (ordem sugerida)

1. **N2 — telas de leitura pela nuvem** (hoje o app só pareia e entra; não mostra dado da nuvem): produtos/estoque (conferir se há grade por tamanho), vendas do dia, caixa, clientes, contas a pagar/receber, painel e **relatórios**. Só leitura; funciona fora da loja e com o PC desligado (mostra o que o Nexus enviou por último).
2. **Compartilhar PDF**: gerar o PDF da venda/relatório no celular (ou receber pronto) e enviar pelo menu de compartilhar do Android (WhatsApp, e-mail etc.). Definir se o PDF é gerado no app ou vem do Nexus.
3. **Teste em aparelho real** (nunca foi testado num celular): instalar por cabo USB, conferir QR, login, câmera, atualização.
4. **N3 — contagem de estoque pela nuvem**: grava em coleção própria; o Nexus importa em *Planilhas > Contagem*. O celular não altera o estoque direto.
5. **N4 — ações com permissão** (cadastro rápido de cliente, baixa de conta): exige regras do Firestore por usuário antes (`tests/regras-firebase`).
6. **Venda no celular (PDV)**: já existe uma versão simples (capítulo 13); os ajustes que faltam estão no capítulo 14.5.
7. **Etiquetas** no celular (impressora Bluetooth/Wi-Fi): marco M4 antigo, depois.
8. Pendências visuais: ícone próprio e tema (hoje o ícone/splash são os do modelo MAUI, cor `#512BD4`).

---

## 6. Firebase / nuvem

- O celular usa o **mesmo Firebase do ERP PDV Life** (projeto `pdv---lifesurf`, empresa `lifesurf-principal`, segundo `docs/FIREBASE_MESMO_BANCO_DO_ERP.md`), onde já estão vendas e estoque. O app **lê** e, desde o capítulo 13, também **grava a venda feita no celular** (única escrita permitida).
- Já está na nuvem (não precisa criar): vendas com itens, turnos/movimentos/fechamentos de caixa, clientes, fornecedores, compras, pedidos, lançamentos e contas financeiras, cheques, matéria-prima, ordens de produção; no projeto do catálogo, produtos (preço, estoque) e resumo por dia/loja.
- Documentos do ERP vivem em `empresas/{empresa}/...` (ex.: `produtos/{id}` com preços em reais, grade como mapa `tamanho -> quantidade`, `estoqueTotal`).
- Acesso: login do usuário (Firebase Auth e-mail/senha) + API REST do Firestore. As regras do Firestore do ERP é que mandam; "permissão negada" é um erro esperado se o usuário não tiver acesso.
- **Limite honesto:** o que o Nexus não envia à nuvem não aparece no celular. Estoque por tamanho precisa ser conferido (o catálogo leva o total).
- As regras do Firestore **por loja** ainda não foram publicadas (aguarda a lista de e-mails).

---

## 7. Regras que não podem ser quebradas

1. **No Firebase do ERP o celular só escreve a venda nova** (capítulo 13: documento em `vendas`, baixa de estoque por incremento e linha no Kardex, num `:commit` só). Qualquer outra gravação (editar ou apagar venda, produto, cliente, preço) exige decisão explícita do Lucas. O resto é só leitura. A trava `GuardaErp` do Core recusa destinos de gravação apontando para o projeto do ERP.
2. **Nunca guardar senha** no celular (só o refresh token, no `SecureStorage`). Nunca colocar senha, chave de API privada ou keystore no repositório nem em logs/chat.
3. O QR de pareamento **nunca** leva senha nem e-mail.
4. O celular **não altera o estoque** diretamente: contagem vira planilha/coleção própria e só o Nexus aplica.
5. **Mesma chave de assinatura sempre.** Trocar a chave obriga desinstalar o app em todo celular.
6. Telas e mensagens em **português simples** (o Lucas não é técnico; evitar jargão).
7. **A web aprovada vai inteira para o app**: o que o Lucas aprovou na web não pode faltar no C#; conferir item por item antes de riscar.
8. O visual novo (Estudo visual) é desenhado na web primeiro e só depois entra no app (ver memória do projeto).
9. Não enviar dados do usuário (nome, e-mail, projeto) para serviços externos.

---

## 8. Como compilar e testar

APK de teste (debug/release com a chave de depuração), na raiz `C:\NexusLS`:

```powershell
dotnet build src/NexusLS.Android -c Release -f net10.0-android -p:AndroidSdkDirectory=C:\androidsdk -p:AndroidPackageFormat=apk
```

APK assinado de verdade (o que vai para a release): usar `publicar-tudo.ps1` (ele passa a versão, a chave `nexusmobile` e a senha via `NEXUS_MOBILE_SENHA`, gera `NexusMobile.apk` e o `.sha256`). O APK de teste local **não** serve como atualização de quem já tem a versão assinada instalada.

Testes automáticos que cobrem a parte compartilhada:

```powershell
dotnet test tests\NexusLS.Tests\NexusLS.Tests.csproj --filter PareamentoMobileTests
dotnet test tests\NexusLS.Movel.Tests\NexusLS.Movel.Tests.csproj -c Release
```

**Teste em aparelho:**
- Celular por cabo USB: ativar *Opções do desenvolvedor* e *Depuração USB*, aceitar a permissão no celular; usar o `adb` de `C:\androidsdk\platform-tools` (`adb devices`, `adb install -r arquivo.apk`, `adb logcat`).
- Emulador `Edge_40` (perfil Motorola Edge 40, Android 14): `C:\androidsdk\emulator\emulator.exe -avd Edge_40`. **Ainda não abre**: a virtualização (VT-x/SVM) está desligada no BIOS; depois de ligar, ativar "Plataforma do Hipervisor do Windows" e reiniciar.

---

## 9. Release e atualização

- A release do Nexus (`publicar-tudo.ps1`) já gera e anexa `NexusMobile.apk` + `NexusMobile.apk.sha256`. Sem Android SDK/JDK ou sem a chave, a release sai **sem** o APK (apenas um aviso).
- Instalar no celular: abrir `https://github.com/Lukkzz11/Nexus-LS---Update/releases/latest/download/NexusMobile.apk`, baixar e instalar (liberar "Instalar apps desconhecidos" para o navegador, uma vez).
- Atualizar: ao abrir, o app consulta o último release; se a versão for maior, pergunta, baixa, confere o SHA-256 e chama o instalador.
- Combinado do Lucas: a cada mudança no app, fazer **commit + release completa** (`publicar-tudo.ps1`).

---

## 10. Situação do repositório e cuidados com outra IA

- Branch atual: `feat/nexus-catalogo-wpf`. Só `src/NexusLS.App/Web/catalogo.zip` aparecia modificado ao iniciar; não tem relação com o mobile.
- Quem for editar: trabalhe só em `src/NexusLS.Android` (e, se precisar, em arquivos novos no Core), compile sempre antes de entregar, e não apague nem renomeie nada do Nexus Móvel (`src/NexusLS.Movel`) sem pedir.
- Nenhuma chamada real ao Firebase foi feita pelo desenvolvimento do Nexus Mobile; o primeiro teste real é o login no celular com o usuário do Lucas.
- **Nada do app foi testado num celular de verdade** até 12/12/2026.

---

## 11. Perguntas ainda em aberto (para o Lucas)

- Quais relatórios entram primeiro no celular?
- O PDF enviado ao cliente é o comprovante da venda, um relatório, ou os dois? Gerado no app ou no Nexus?
- A grade de estoque por tamanho existe na nuvem do ERP? (conferir antes de montar a tela)
- Qual celular será usado nos testes (modelo/versão do Android)?
- Quais prints de referência visual ele vai mandar.

---

## 12. Como o celular recebe os dados do PC da loja (13/12/2026)

Fluxo combinado na conversa "Conexões": o **PC da loja** (Enviar dados para o Firebase marcado, modo teste desmarcado) grava no Firebase do ERP (`empresas/{empresa}/vendas`, `produtos`, `clientes`, `movimentacoes_estoque`). O **celular só lê** esse mesmo Firebase (`LeitorErpFirebase.cs`, só `:runQuery`), entrando com o usuário do ERP. Sem o PC de casa no meio.

- Produtos: todos (páginas de 300, até 5.000), `gradeTamanhos` vira a grade por tamanho.
- Vendas: últimos 40 dias (até 3.000), as canceladas ficam de fora. Número da venda = `nexusVendaId`; venda dividida mostra "Dividido: Pix + Dinheiro".
- Atualiza a cada 25 s com o app aberto; avisa venda nova se ligado em Ajustes.
- Ainda **não testado com o Firebase real**: parear, entrar com o usuário do ERP e conferir uma venda feita na loja.

## 13. Venda feita no celular sai nos outros apps (13/12/2026)

- A tela "Nova venda" agora tem tamanho e quantidade e **grava no Firebase do ERP** (`Servicos/EnviadorDeVenda.cs`), no mesmo formato do Nexus do PC: documento em `vendas` (origem `nexus-mobile`, número `MB-...`), baixa de estoque por **incremento atômico** (`estoqueTotal` e `gradeTamanhos.{tam}`) e linha em `movimentacoes_estoque`. Tudo numa operação só (tudo ou nada).
- Se o envio falhar (sem internet, regra do Firebase, produto sumiu), a venda **não** é registrada no celular e o app mostra o motivo.
- Os PCs recebem como qualquer venda do ERP (importador de `vendas`); vendas `nexus-mobile` aparecem como "Celular" no app.
- **Esta é a única escrita do celular no Firebase do ERP.** Leitura continua só por `:runQuery`. Cliente é só o nome; venda a prazo, desconto e venda dividida ainda não existem no celular.
- NÃO testado com o Firebase real: as regras do Firebase podem negar a escrita para o usuário usado no celular.

## 14. Como é a venda no Nexus do PC (referência) e o que ajustar no celular (13/12/2026)

> Para o Antigravity: este capítulo descreve a venda do Nexus do PC (a "verdade") e lista, no fim, o que a venda do celular
> (`Pages/NovaVendaPage.cs` + `Servicos/EnviadorDeVenda.cs`) ainda NÃO faz igual. Fonte no PC: `src/NexusLS.Core/Services/VendaService.cs`
> (`FinalizarAsync`), `PedidoVenda.cs`, `FluxoPdv.cs`, `TaxasCartao.cs`, `Carrinho.cs`, `AtacadoRapido.cs`, `SelecaoPagamentoDividido.cs`;
> formato no Firebase: `src/NexusLS.Core/Importacao/Erp/GravadorErp.cs` (`MontadorErp.Venda`, `EfeitosDaVenda`) e `docs/FIREBASE_MESMO_BANCO_DO_ERP.md`.
> O projeto Android NÃO referencia o Core inteiro: as regras abaixo precisam ser reescritas em C# no app (valores sempre em centavos/long ou decimal, nunca double).

### 14.1 O passo a passo da venda no PC (tela do PDV)
Etapas (`EtapaPdv`): Busca → Tamanho → Quantidade → Desconto → Pagamento (ou Pagamento dividido) → Sucesso. Dá para voltar de qualquer etapa; o carrinho vira **rascunho** e volta se o programa fechar.
1. **Busca:** por referência, código de barras, código de uma variação (referência + nº do tamanho) ou nome. Leitor de código de barras funciona. Só produto **ativo**.
2. **Carrinho com várias linhas** (um produto + um tamanho por linha). Linhas iguais (mesmo produto, tamanho e preço) somam a quantidade. A quantidade de uma linha vai de 1 até o estoque do tamanho (descontadas as outras linhas do mesmo tamanho).
3. **Tamanho:** vem da grade do produto (`ProdutoTamanho`, com estoque por tamanho). "Sem tamanho" só existe no atacado ou quando o produto não tem grade.
4. **Tabela de preço:** VAREJO ou ATACADO (o cliente pode ter atacado como padrão e a venda dele já abre em atacado). Atacado sem preço de atacado cadastrado usa o varejo. Existe também **preço da loja** (`PrecosLoja`, vindo da nuvem) que vale no lugar do cadastro.
5. **Preço editável por linha:** o operador troca o preço de UMA unidade OU o total da linha (nunca os dois). Linha com total editado nunca se junta a outra.
6. **Desconto:** em R$ **ou** em % (nunca os dois); % vira R$ arredondado ao centavo; não pode ser negativo nem maior que o subtotal.
7. **Pagamento** (forma única) ou **pagamento dividido** (2 a 4 partes). Formas: Dinheiro, Pix, Cartão débito, Cartão crédito (1x a 4x), Cheque, A prazo, Vale-troca.
8. **Sucesso:** mostra o resumo e oferece: reimprimir cupom, **comprovante de presente** (sem preços, com QR para troca), **enviar comprovante em PDF pelo WhatsApp** (telefone do cliente já preenchido) e nova venda.

### 14.2 Regras de cálculo (têm de dar o MESMO número no celular)
- `Subtotal = soma(total das linhas)`; cada linha = `preço unitário × quantidade` (ou o total editado).
- `Desconto` conforme 14.1.6. Base do cartão = `Subtotal − Desconto` (− vale-troca, se houver).
- **Cartão de crédito tem acréscimo** (`TaxasCartao`): 1x = **5%**, 2x = **7%**, 3x = **9%**, 4x = **10%** sobre a base, arredondado ao centavo (`MidpointRounding.AwayFromZero`). Acima de 4x é erro. **Só o crédito parcela.**
- `Total = Subtotal − Desconto + Acréscimo`. Nas outras formas o acréscimo é 0.
- **Dinheiro:** precisa informar o valor recebido (≥ total); `troco = recebido − total`.
- Pix, débito, cheque, a prazo, vale: pagam exatamente o total (sem troco).
- **Pagamento dividido:** 2 a 4 partes, no máximo uma de cada forma, cada parte > 0, soma das partes = valor da venda (sem o acréscimo do crédito); o acréscimo vale só para a parte no crédito; dinheiro pode ter valor recebido/troco só na parte dele; **não mistura com vale-troca nem cheque**. A forma principal da venda é a de maior valor.
- **A prazo (inteiro ou em parte):** **exige cliente**; o cliente tem limite de crédito (`LimiteCreditoCentavos`, 0 = sem limite): dívida atual + esta venda não pode passar do limite; parcelas de crediário 1 a 12 (vencimento a cada 30 dias); gera título em `contas_receber`, soma `saldoDevedor`/`totalGasto`/`qtdCompras` do cliente e vira **pedido** (separação/entrega).
- **Cheque:** cria cheque "em compensação" (completa os dados depois).
- **Vale-troca:** informar o código; vale não cancelado, não vencido e com saldo; paga até o saldo; o resto não pode ser a prazo nem cheque. O total da venda continua inteiro (receita); `ValorPago = Total − Vale`.
- **Estoque:** a venda baixa o estoque **por produto e por tamanho** na mesma transação e escreve uma movimentação "Venda #n". Produto com `VenderSemBaixa` não baixa nem trava. **Sem estoque suficiente = a venda é recusada** (no PC não existe "vender mesmo assim").
- **Anti-duplicidade:** cada tentativa tem uma chave única (`ChaveUnica` = Guid); repetir o envio devolve a venda que já existe, não grava outra.
- **Operador:** nome vindo de Configurações. **Cancelar venda:** exige motivo (3+ letras), pode devolver ao estoque; cartão já liquidado e cheque compensado não cancelam. Venda cancelada nunca é apagada (`status = "cancelada"` no Firebase).
- **Não exige caixa aberto** para vender (só movimentos de caixa exigem).

### 14.3 Como a venda do PC vai para o Firebase (o que o celular tem de copiar)
Documento `empresas/{empresa}/vendas/{guid}` (só criação, nunca sobrescreve), valores em REAIS:
`numeroVenda` ("NX-{id}"; do celular "MB-aammddHHmmss"), `dataHoraVenda` (texto ISO UTC), `itens[]` {id (do produto no ERP), nome, referencia, tamanho, quantidade, precoUnitario, subtotal}, `subtotal`, `desconto`, `tipoDesconto` ("reais"), `total` (JÁ com o acréscimo do crédito), `formaPagamento` (códigos: dinheiro, pix, cartao_debito, cartao_credito, cheque, vale_troca, prazo), `infoPagamento` {valorEntregue, troco, parcelas, taxaPercentual, partes[] {forma, valor, parcelas} só na dividida}, `tipoVenda` ("varejo"/"atacado"), `origemVenda` "pdv", `cliente` {nome, id/documento/telefone quando há}, `operador`, `unidadeId` "matriz", `empresaId`, `criadoEm` (timestamp), `origem` ("nexus-ls" no PC, "nexus-mobile" no celular), `nexusGuid`.
Na MESMA operação (`:commit`, tudo ou nada): baixa de estoque por **incremento atômico** em `produtos/{id}` (`estoqueTotal` e `gradeTamanhos.{tamanho}`, nunca regravar o saldo) + linha em `movimentacoes_estoque` (tipo `SAIDA_VENDA`) + (a prazo) título em `contas_receber/nx-tit-{guid}` e incrementos no cliente. Os outros PCs importam essas vendas pelo `ImportadorErp` (que só aceita as formas acima, parcelas 1 a 4, e **não baixa o estoque de novo**, porque o saldo já vem no produto).

### 14.4 O que a venda do celular faz hoje
Um produto só, quantidade e tamanho, cliente = só um nome digitado, **varejo**, formas Pix / Cartão crédito / Dinheiro, sem desconto; envia venda + baixa + Kardex num `:commit`. Comprovante em PDF (`GeradorPdfAndroid`).

### 14.5 Diferenças a corrigir (do mais urgente ao menos)
1. **ERRO DE VALOR (urgente): cartão de crédito sem acréscimo.** O celular grava `taxaPercentual = 0` e `total` sem os 5/7/9/10%. Implementar 1x–4x com a tabela de 14.2 e gravar `total`, `infoPagamento.parcelas` e `infoPagamento.taxaPercentual`; mostrar o total já com o acréscimo antes de confirmar.
2. **Dinheiro:** pedir o valor recebido e mostrar o troco (hoje grava recebido = total).
3. **Faltam formas:** Cartão débito (código `cartao_debito`); depois, se o dono quiser, a prazo (exige cliente do Firebase, limite de crédito, título e dívida), cheque e vale-troca. Venda dividida (2 a 4 partes, regras de 14.2) e `infoPagamento.partes`.
4. **Carrinho com várias linhas** (hoje só 1 produto): somar linhas iguais, limite de quantidade pelo estoque do tamanho, busca por nome/referência/código de barras (câmera já existe para QR; usar leitor de código de barras).
5. **Desconto** em R$ ou % com as mesmas validações; gravar `desconto`/`subtotal`/`total`.
6. **Atacado/varejo:** escolher a tabela (`precoAtacado` do produto; sem atacado cadastrado vale o varejo; gravar `tipoVenda`). Hoje o app lê só `precoVarejo`.
7. **Estoque:** o PC **recusa** venda sem estoque; o celular hoje pergunta "vender mesmo assim?". Alinhar: recusar (exceto produto "vender sem baixa", campo do produto no ERP) para o saldo nunca ficar negativo.
8. **Cliente de verdade:** buscar na coleção `clientes` do Firebase (nome, telefone, atacado padrão, limite); gravar `cliente.id/documento/telefone`; o WhatsApp do comprovante já abre com o telefone dele.
9. **Idempotência:** o celular já usa um Guid novo por venda, mas se a internet cair no meio do envio o app não sabe se entrou. Guardar a venda pendente (com o mesmo Guid) e reenviar com o mesmo documento: o `exists=false` do Firestore impede duplicar.
10. **Cancelar venda pelo celular** (motivo obrigatório, devolver estoque opcional) — só depois dos itens acima e só com permissão (nível N4 do capítulo de permissões).
11. **Sucesso:** além do PDF/WhatsApp, oferecer o comprovante de presente (sem preços). O PDF em si já usa o modelo oficial de 100 mm; a altura da página foi corrigida em 13/12/2026 (rodapé cortado).

### 14.6 Cuidados ao implementar
- Dinheiro sempre em `decimal`/centavos (`long`), arredondando como o Core (`AwayFromZero`); `double` só na hora de montar o JSON.
- Continuar usando **só** o `:commit` para gravar e **só** documentos novos em `vendas`/`movimentacoes_estoque`; estoque sempre por incremento. Nada de editar ou apagar vendas existentes.
- Depois de mexer, testar uma venda de 1 peça barata e conferir no PC da loja (número, forma, total com acréscimo, estoque e Kardex).

### 14.7 Pedido: QR Code para pagar com Pix (13/12/2026) — A FAZER (não implementado)
- **O que o dono quer:** na venda em Pix, o celular mostrar um QR Code para o cliente pagar. Chave Pix da loja informada pelo dono: **08131239411** (é **CPF**, confirmado pelo dono: vai no QR só com os números, sem `+55`; guardar em Ajustes do app, não fixa no código).
- **Já existe pronto no Core:** `src/NexusLS.Core/Pdf/PixCopiaECola.cs` (`PixCopiaECola.Montar(chave, nome, cidade, valorCentavos)`) gera o "Pix copia e cola" (BR Code estático do Banco Central, com CRC16). É C# puro: dá para ligar ao projeto Android com `<Compile Include="..\NexusLS.Core\Pdf\PixCopiaECola.cs" Link="Pix\PixCopiaECola.cs" />`, como já é feito com `GuardaErp.cs`.
- **O QR em si:** o pacote `ZXing.Net.Maui.Controls` (já no app, `.UseBarcodeReader()` em `MauiProgram.cs`) tem `BarcodeGeneratorView` (`Format = QrCode`, `Value = copiaECola`), então não precisa de biblioteca nova.
- **Fluxo sugerido:** ao tocar "Finalizar" com Pix → tela cheia com o QR (fundo branco), o valor grande e o botão "Copiar código"; botões "Recebi o Pix — registrar a venda" e "Cancelar". **A venda só é gravada no Firebase depois do "Recebi"** (a confirmação é manual: o app não consegue saber se o Pix caiu, pois o Pix vai direto para a conta da loja, sem banco ou API no meio).
- **Valor:** o QR leva o valor final da venda (com desconto; Pix não tem acréscimo). Cidade e nome da loja vão no QR (nome sem acento, até 25 letras; cidade até 15).
- **Depois (opcional):** o mesmo QR no PDF do comprovante de venda a prazo, como o PC já faz nos PDFs de cobrança.


---

# Parte B — Documentos ligados ao celular (reunidos em 13/12/2026)

> Os capítulos 15 a 21 reúnem, num lugar só, o que estava espalhado em outros arquivos de `docs/`. Os arquivos originais **continuam existindo** (têm mais detalhe); aqui está o resumo para quem for mexer no celular. Em caso de conflito entre este capítulo e os capítulos 1 a 14, vale o mais recente (capítulos 12, 13 e 14).

## 15. Nexus Móvel: o servidor no PC da loja (fonte: `docs/NEXUS_MOVEL.md`)

Consulta pelo Wi-Fi da loja, sem internet. Duas peças:

1. **`NexusMovel.exe`**: servidor local (Kestrel, porta `5123`) que lê o banco SQLite do Nexus. **Não grava nada no banco.**
2. **A tela do celular**: HTML/CSS/JS embutido no executável, aberta no navegador (`http://<ip-do-pc>:5123`) ou dentro do app Android ("Abrir na rede da loja").

**Como usar:** abrir `NexusMovel.exe` no PC; ele mostra o endereço e o **PIN de 6 dígitos**. No celular (mesmo Wi-Fi), digitar o endereço e o PIN uma vez; o botão **Sair** apaga o PIN do aparelho.

| Opção | Para que serve |
|---|---|
| `--banco <arquivo>` | Outro banco (padrão `%LOCALAPPDATA%\NexusLS\nexus.db`) |
| `--porta <número>` | Muda a porta (padrão 5123) |
| `--pin <6 dígitos>` | PIN fixo |
| `--novo-pin` | Gera PIN novo (os celulares pedem de novo) |
| `--ajuda` | Lista as opções |

Se o celular não abrir a página, liberar a porta no firewall (PowerShell como administrador): `netsh advfirewall firewall add rule name="Nexus Movel" dir=in action=allow protocol=TCP localport=5123`. Rede de convidados costuma isolar os aparelhos.

**Abas (somente leitura):**

| Aba | O que mostra |
|---|---|
| Produtos | Busca na mesma ordem do PDV: código do tamanho (referência + número), referência, código de barras/interno, nome. Foto, preço varejo/atacado, estoque total, grade por tamanho, código de etiqueta com botão Copiar |
| Vendas | Hoje, 7 dias ou mês, com comparação com o período anterior: total, nº de vendas, peças, ticket médio, formas de pagamento, 5 mais vendidos, pesquisa por produto. Usa `ResumoVendasService` do Core. Canceladas ficam fora dos totais |
| Painel (dono) | Caixa aberto/fechado, vendas de hoje (vs. ontem), contas a pagar (atrasado e próximos 7 dias), crediário (só totais), estoque baixo, últimos 7 dias. Usa `InicioService` |
| Contagem | Bipar, digitar a quantidade contada por tamanho, **Salvar contagem**, **Gerar planilha** (`.csv` em `%LOCALAPPDATA%\NexusLS\contagens-movel\`). No PC: *Planilhas > Contagem*. **Não muda o estoque** (arquivo próprio `contagem-movel.json`) |

Rotas (todas atrás do PIN; sem PIN = 401; erro de parâmetro = 400 com `{"erro": ...}`): `GET /api/vendas/resumo?periodo=hoje|semana|mes`, `GET /api/vendas/busca`, `GET /api/painel`, `GET/POST /api/contagem`, `POST /api/contagem/limpar`, `POST /api/contagem/finalizar`.

**Câmera:** leitura ao vivo (`BarcodeDetector`) só em `localhost`/HTTPS; no Wi-Fi por HTTP o caminho é tirar foto (`<input capture>`) e decodificar com ZXing (`wwwroot/vendor/`, Apache-2.0). Dentro do app Android a câmera ao vivo funciona (botão Ler código).

**Segurança:** PIN comparado em tempo constante; 8 erros do mesmo IP = bloqueio de 60 s; PIN em `%LOCALAPPDATA%\NexusLS\movel.json`; API com `no-store`, CSP restritiva; caminho de foto passa por `Path.GetFileName`. Nenhuma rota de vendas devolve nome de cliente, vendedor, custo ou lucro. A tela usa `textContent`, nunca HTML montado com dado do banco.

**Publicação:** o `NexusMovel.exe` entra no `publicar-tudo.ps1` (com `.sha256`). Gerar sozinho: `dotnet publish src/NexusLS.Movel -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publicar_movel`.

**Limites:** só consulta (não vende nem dá baixa); o servidor precisa estar aberto no PC; ícone de "tela de início" só completo com HTTPS.

**Ideias futuras (não compromisso):** HTTPS local para câmera ao vivo; reimprimir etiqueta pelo celular; embutir o servidor no Nexus.

## 16. Visual do Nexus Móvel (fonte: `docs/NEXUS_MOVEL_VISUAL.md`)

Aprovado em 02/12/2026: visual **A (etiqueta)** com a tela inicial do **C (atalhos)** e botão de WhatsApp. Mexe **só na tela** (`src/NexusLS.Movel/wwwroot`), sem rota nem dado novo.

- **Paleta (trocada em 02/12/2026, escolhida pelo Lucas):** Ink Black `#000814`, Prussian Blue `#001D3D`, Oxford Navy `#003566`, School Bus Yellow `#FFC300`, Gold `#FFD60A`. Claro: topo `#001D3D`, marca `#003566`, etiqueta `#FFD60A`, ação `#FFC300` com texto `#000814`. Escuro: fundo `#000814`, cartões `#001D3D`, marca `#FFC300`.
- **CSP:** `default-src 'self'; style-src 'self'; script-src 'self'`. Nada de `style="..."` em HTML montado em texto (largura de barra pelo JS), nada de fonte, ícone ou script de fora (ícones em SVG embutido).
- **Testes procuram** no HTML: `Nexus Móvel`, `manifest.webmanifest`, `aba-vendas`, `aba-btn-painel`, `/painel.js`; e servem `/estilo.css`, `/app.js`, `/vendor/zxing.min.js`, `/manifest.webmanifest`, `/icone-192.png`. Manter esses ids e arquivos.
- `sw.js`: subir `VERSAO` e pôr todos os arquivos na `CASCA`. Arquivos novos em `wwwroot` entram sozinhos no executável.
- Detalhe completo (estrutura e telas Início, Produtos, Vendas, Painel, Contagem, PIN): `docs/NEXUS_MOVEL_VISUAL.md`.

## 17. Marcos do app Android e App Catálogo no Hub (fonte: `docs/PROJETO_ANDROID_E_CATALOGO.md`)

**Marcos do Android (desenho de 01/12/2026):**

| Marco | O que entrega | Situação |
|---|---|---|
| M1: app instalável | `.apk` que abre o Nexus Móvel com câmera ao vivo, guarda endereço e PIN, avisa computador fora do ar | Feito |
| M2: HTTPS local e atualização | App confere versão nova e baixa o `.apk` do GitHub | Atualização feita (capítulo 9); HTTPS local não |
| M3: conferência de estoque | Aba Contagem do Nexus Móvel | Feito em 01/12 |
| M4: etiquetas | Imprimir etiqueta de produto/tamanho por Bluetooth/Wi-Fi ou mandar para o PC | A fazer |
| M5: venda e demais telas | Uma tela por vez | Venda iniciada (capítulos 13 e 14) |

**Etapas pela nuvem (sem IP):** N1 parear por QR (feito, v1.2.120); N2 telas de leitura (feito em parte, capítulo 12); N3 contagem pela nuvem; N4 ações com permissão (exige regras do Firestore por usuário antes).

**Ambiente de teste:** Android Studio e SDK em `C:\androidsdk`, JDK 21, aparelho virtual `Edge_40` (Motorola Edge 40, Android 14). O emulador não abre enquanto a virtualização estiver desligada no BIOS. Alternativa: celular real por cabo USB com depuração.

**App Catálogo no Hub (projeto separado, ainda não construído):** o editor do catálogo e a publicação saem da Gestão e viram app próprio com cartão no Hub. Hoje existe `NexusLojaOnline.exe` (`src/NexusLS.LojaOnline`), mas o Hub só o atualiza se já instalado. Etapas: (1) cartão "Nexus Catálogo" no Hub e instalador incluindo o programa; (2) item da Gestão vira botão "Abrir o Nexus Catálogo"; (3) mover a tela "Catálogo online" (Firebase, Atualizar Firestore, fila, importar do Life) para o app; (4) nome e ícone próprios. Nada é apagado da Gestão antes de a tela nova estar testada. A publicação usa o Firebase do catálogo, **nunca** o do ERP (`GuardaErp`).

## 18. Comprovante em PDF pelo WhatsApp (fonte: `docs/WHATSAPP_COMPROVANTE.md`)

- **No PC:** botão publicado na 1.2.143 (PDV, venda concluída, F7; e na lista de Vendas). Usa o WhatsApp Web dentro do Nexus (`WhatsAppWindow`), QR lido uma vez. PDF: `DocumentosPdf.ComprovanteVenda`, com "Documento sem valor fiscal". Ainda não testado com WhatsApp de verdade.
- **No celular:** o PDF é gerado no app (`Servicos/GeradorPdfAndroid.cs`, modelo oficial de 100 mm) e enviado pelo menu de compartilhar do Android; o WhatsApp abre com o telefone do cliente quando ele está na venda.
- **Caminhos avaliados:** A) WhatsApp Web (atual, grátis, o operador confere e envia); B) API oficial da Meta (envia sozinho, cerca de R$ 0,035 por mensagem segundo sites de terceiros, exige conta empresarial e modelo aprovado); C) robôs não oficiais: **não usar** (risco de bloquear o número da loja). Recomendação: ficar no A; ir para o B só se o volume justificar.
- **Melhorias ainda não feitas (não continuar sem o Lucas mandar):** perguntar o telefone na hora quando faltar (com opção de salvar no cliente); mostrar se o WhatsApp está conectado; decidir se o PDF leva campo de assinatura (hoje leva).

## 19. Firebase do ERP: regras e formato (fonte: `docs/FIREBASE_MESMO_BANCO_DO_ERP.md`)

- O projeto do ERP (`pdv---lifesurf`, empresa `lifesurf-principal`) é a **base real da loja**. O Nexus do PC lê dele por importação e só grava com `GravacaoAtivada` ligada (desligada por padrão) e confirmação.
- **Trava `GuardaErp`:** os destinos de gravação do catálogo online, nuvem operacional, vitrine e fotos recusam apontar para o projeto do ERP.
- **Configuração:** `%LOCALAPPDATA%\NexusLS\erp.json` (projeto, empresa, chave da API; fora do Git). Login com e-mail e senha digitados pela pessoa; a senha não é guardada, só o refresh token (no PC protegido por DPAPI; no celular, `SecureStorage`).
- **Formato dos documentos:** `empresas/{empresa}/produtos/{id}` com preços em **reais**, grade como mapa `tamanho -> quantidade`, `estoqueTotal`, datas em timestamp UTC, `empresaId` carimbado (as regras do ERP exigem), `origem`, `nexusGuid`.
- **Venda enviada:** só é **criada** (`exists=false`, nunca sobrescreve), no formato do Caixa Loja (`NX-{id}`; do celular, `MB-...`). Na mesma operação (tudo ou nada): baixa de estoque por incremento atômico (`estoqueTotal` e `gradeTamanhos.{tam}`), linha do Kardex (`movimentacoes_estoque`) e, se a prazo, título em `contas_receber` e dívida do cliente. Repetir é seguro (`ALREADY_EXISTS`).
- **Limites conhecidos:** métricas agregadas do ERP (`recordSaleMetrics`) e o pedido que o ERP cria para venda a prazo não são gerados; vendas canceladas depois do envio não voltam ao ERP; o estoque pode ficar negativo no ERP se já estiver abaixo do vendido.
- **Nada disso foi executado contra o Firebase real.** O primeiro envio real deve ser feito com backup ou em empresa de teste.

## 20. Regras do Firestore por loja (fonte: `docs/REGRAS_FIRESTORE_POR_LOJA.md`)

Arquivo pronto em `firebase/firestore.lojas.rules`; **nada foi publicado nem testado no Firestore real**. Vale para o projeto do **Catálogo online**, nunca para o do ERP.

1. Authentication: uma conta (e-mail e senha) para o administrador e uma por loja.
2. Em cada PC: Catálogo online com projeto, chave e conta da loja; em *Gestão da empresa > Lojas*, preencher "Empresa na nuvem" e copiar o "Código da loja".
3. No arquivo de regras: preencher `ehDonoDaLicenca()` e `contas()` (um e-mail por linha; `loja: '*'` = administrador).
4. Console > Firestore > Regras: colar, testar no Simulador e publicar.

Testes do Simulador: conta da loja lê e cria no próprio caminho (`/empresas/E/lojas/L2`, `.../dias/...`) e é **negada** em outra loja e em `precos`; administrador cria em `precos`; sem login é negado, exceto catálogo público. Cuidados: loja que publica catálogo precisa estar nas duas listas; banco copiado de um PC para outro repete o "Código da loja" (não fazer); loja nova = criar conta, incluir em `contas()` e publicar de novo.

## 21. Como o Nexus do PC guarda os dados (fonte: `docs/GRAVACAO_DADOS_E_FIREBASE.md`)

- **SQLite** (`%LOCALAPPDATA%\NexusLS\nexus.db`) é a fonte da verdade; toda alteração grava aqui primeiro, em transação.
- **Produto:** nome, referência, código de barras e interno, categoria, cores, preços (centavos), estoque atual e mínimo, vender sem baixa, ativo, foto, `Guid`. **Tamanhos** em `TamanhosProduto` (uma linha por produto e tamanho), com grades prontas: Letras (PP a G10), Calça e bermuda (36 a 70, de 2 em 2), Camisa de botão (1 a 10).
- **Cliente:** nome, CPF/CNPJ (só dígitos), telefone, e-mail, endereço completo, inscrição estadual, limite de crédito, crédito a favor. A dívida **não fica no cliente**: é calculada pelos títulos das vendas a prazo e pelos pagamentos.
- **Venda:** venda, itens (nome e preço copiados no momento), baixa por tamanho e movimentações gravados na mesma transação. Cancelar não apaga: marca motivo, quem e quando.
- **Destinos Firebase:** Catálogo online (produtos), Nuvem operacional (vendas, clientes, caixa, pedidos, financeiro, produção) e ERP PDV Life (leitura; gravação desligada por padrão). Uma fila no SQLite (`FilaSincronizacao`) recebe o que muda; reenviar não duplica, porque o id do documento é o `Guid`.
- **Outros documentos, fora deste arquivo de propósito:** `docs/VALIDACAO_NUVEM.md` (validação da nuvem, 360 linhas), `docs/LICENCAS_FIREBASE.md`, `ARQUITETURA_SINCRONIZACAO.md`.

## 15. Quanto custa ter o Nexus Mobile no Android e no iPhone (pesquisa de 14/12/2026)

Valores em dólar; conferir antes de contratar. Fontes: páginas oficiais do Firebase/Google Cloud e da Apple (links na conversa).
- **Android (APK fora da Play Store):** inicial US$ 0 (Play Store, se um dia quiser: ~US$ 25 uma vez); mensal US$ 0 (APK no GitHub).
- **iPhone:** Apple Developer Program **US$ 99/ano** (~US$ 8/mês; o valor em R$ aparece na inscrição); obrigatório até para TestFlight. Instalação sem App Store: TestFlight (até 10.000 testadores externos, cada versão vale 90 dias; não há atualização automática como no Android). Brasil: iOS 26.5 abriu lojas alternativas, mas ainda exige a conta; comissão de 5% é sobre venda de bens digitais (não se aplica ao Nexus).
- **Mac para compilar o MAUI para iOS (obrigatório):** Codemagic 500 min grátis/mês (depois US$ 0,095/min); GitHub Actions macOS ~US$ 0,06/min (fonte secundária); Mac na nuvem a partir de ~US$ 25/mês (MacinCloud) ou ~US$ 109/mês (Mac mini no MacStadium). Poucas compilações: US$ 0 a 10/mês.
- **Firebase (Firestore):** grátis por dia 50.000 leituras, 20.000 gravações, 1 GB; acima: US$ 0,03/100 mil leituras e US$ 0,09/100 mil gravações (EUA; a tabela de São Paulo não foi confirmada, pode ser ~o dobro). O celular lê só o que mudou a cada 60 s e relê tudo a cada 30 min (`LeitorErpFirebase`): numa loja de ~2.000 produtos + 1.500 vendas + 500 clientes, cerca de 190 mil leituras/dia por celular aberto 24 h (≈ US$ 1 a 3/mês por celular); aberto ~10 h/dia costuma ficar no grátis. Gravações das vendas dos PCs cabem no grátis. Plano do projeto do ERP (Spark ou Blaze) não verificado: se Blaze, ligar alerta de orçamento.
- **Total estimado (Android + iPhone):** inicial ~US$ 99 (+ Mac, se alugar); mensal ~US$ 10 a 40.
- **Trabalho extra para o iPhone (não é dinheiro):** instalador de atualização, biometria, PDF (`GeradorPdfAndroid`), notificações e câmera são específicos do Android e precisam ser refeitos para iOS.

### 15.1 Custo publicando DENTRO das lojas (Play Store e App Store) — 14/12/2026
- **iPhone só instala por canal da Apple:** App Store, TestFlight ou (Brasil, iOS 26.5+) loja alternativa. Publicar na App Store custa **o mesmo US$ 99/ano** do TestFlight (nada extra). Pode ser **não listado** (só quem tem o link acha; precisa pedir à Apple, por app). Passa por revisão; como o app exige login do ERP, a Apple pede uma **conta de demonstração** que funcione na hora da revisão (criar um usuário de teste, nunca a conta real da loja).
- **Android na Play Store:** taxa única de **~US$ 25** (valor conhecido, não reconfirmado nesta pesquisa). Conta pessoal criada depois de 13/11/2023 precisa de **teste fechado com 12 testadores por 14 dias seguidos** antes de liberar para produção; conta de organização parece isenta (exige D-U-N-S; não confirmado na página oficial). Instalar por fora (APK) continua permitido e grátis.
- **Comissão:** as lojas só cobram sobre venda de conteúdo digital; o Nexus não vende, então 0%.
- **Total dentro das duas lojas:** inicial ~**US$ 124** (25 + 99; + Mac para compilar iOS, se alugar); mensal ~US$ 10 a 40 (Apple diluída ~US$ 8 + Firebase US$ 0 a 5 + Mac US$ 0 a 25). Vantagem: atualização automática e sem "fontes desconhecidas".

### 15.2 Os mesmos custos em REAIS (14/12/2026; dólar a ~R$ 5,75, fechamento de 11/12)
O dono quer ver tudo em reais. Google, Firebase, Mac na nuvem e Codemagic cobram em dólar no cartão (somar ~3,5% de IOF); a Apple mostra o valor em R$ com imposto na inscrição (o abaixo é estimativa).
- **Android por fora (APK):** R$ 0 inicial, R$ 0 por mês.
- **Play Store:** ~R$ 145 (US$ 25, uma vez).
- **App Store / TestFlight:** ~R$ 570 por ano (US$ 99; o valor exato em R$ aparece na inscrição) = ~R$ 47 por mês.
- **Firebase:** R$ 0 a ~R$ 30 por mês (por celular aberto o dia inteiro, ~R$ 6 a 17).
- **Mac para compilar o iPhone:** R$ 0 (Codemagic, 500 min grátis/mês; depois ~R$ 0,55/min) a ~R$ 145/mês (MacinCloud) ou ~R$ 625/mês (Mac mini no MacStadium).
- **Total nas duas lojas:** inicial ~R$ 715 (145 + 570), mais o Mac se alugar; mensal ~R$ 50 a 230.

## 23. Problemas achados no código do app (revisão e correção em 21/12/2026)

Revisão de leitura do `src/NexusLS.Android` (commit `eaf83ce`), corrigida na v1.2.282. Testado: compila e abre no emulador. Não testado: venda real, fila offline e cancelamento num celular de verdade.

| # | Problema | Como ficou |
|---|---|---|
| 1 | Quem não está no cadastro virava Administrador (e leitura falha = admin). | E-mail fora do cadastro não entra. Leitura falhou: usa a última sessão salva deste e-mail; sem ela, entra sem acesso. Suspenso sai. Celular que já estava logado como dono continua dono. |
| 2 | Venda da fila offline podia sumir (dois reenvios ao mesmo tempo). | Fila com trava: um reenvio por vez, e a gravação junta com a lista atual. |
| 3 | Total sem o acréscimo do crédito. | Lê o `total` gravado; o acréscimo é a diferença. Parcelas também. |
| 4 | Preço editado aparecia errado. | Usa o `subtotal` gravado do item. |
| 5 | Cancelar devolvia estoque ao produto errado; a prazo não era desfeito. | Acha o produto pelo id (ou nome exato). Fecha o título `nx-tit-…` em aberto e tira a dívida do cliente. |
| 6 | Limite de crédito 0 = sem limite. | Mantido: o Nexus PC usa a mesma regra (0 = sem limite). Mudar só se o Lucas quiser. |
| 7 | Ordens de fábrica de exemplo; reserva que "ia para a loja". | Ordens de exemplo removidas (lista vazia com aviso). Reserva diz que ficou só no celular. |
| 8 | CPF do dono no APK como chave Pix. | Sem chave padrão; quem já salvou a sua continua com ela. |
| 9 | Carteira guardava o número inteiro do cartão. | Corrigido nos arquivos da Carteira, que ainda são trabalho não publicado de outra sessão: guarda só os 4 últimos; sem cofre do Android não cifra nada. Sai quando a Carteira for publicada. |
| 10 | Um campo fora do formato derrubava a sincronização. | Número vira texto; registro com erro é pulado e anotado, o resto sincroniza. |
| 11 | Leitura paga em dobro (offset). | Páginas por cursor (continua do último documento). |
| 12 | Venda da fila tentava para sempre; produto sumido virava "Produto". | Erro definitivo para a venda e avisa uma vez; sincronizar à mão tenta de novo. A fila guarda nome e referência do produto. |
| 13 | Mesmo número de venda com carrinho diferente. | Carrinho mudou depois de uma tentativa: número novo; se a tentativa anterior ficou sem resposta, pede para conferir antes. |
| 14 | Voltava para a primeira aba sozinho; GitHub consultado toda hora. | Só troca de aba se o acesso mudou; confere sessão a cada 2 min; procura atualização a cada 3 h. |
| 15 | Trocar o tema duplicava sincronizador e avisos. | A tela antiga é desligada (timer parado, avisos soltos). |
| 16 | Pedia a digital depois de compartilhar, escanear ou ler QR. | Só pede se o app ficou mais de 30 s fora da tela. |
| 17 | Número da venda repetia ou mudava. | Número fixo de 6 dígitos tirado do id (igual em todo celular). |
| 18 | Venda sem data virava venda de hoje. | Não entra. |
| 19 | Erros engolidos sem aviso. | Fila, rascunho, contagem e cofre gravam em `falhas.log` (contagem avisa na tela). Os que sobraram são de limpeza (apagar arquivo velho). |
| 20 | `ResetarEstado` não limpava clientes. | Limpa. |
| 21 | Funcionários limitados a 200. | Lê em páginas, sem limite. |
| 22 | Cursor usava o relógio do celular. | Usa a hora do servidor do Google. |
| 23 | Dois aparelhos vendiam a última peça. | Ao finalizar, confere o estoque de novo e só grava se o produto no Firebase está igual ao que o celular leu; se mudou, avisa e atualiza (venda da fila offline grava sempre). |

## 24. Nexus do PC aberto no celular pelo QR (pedido em 21/12/2026; esqueleto do código feito, telas a fazer: ver 24.10)

### 24.1 O pedido (palavras do Lucas, resumidas)
- Usar o Nexus do PC **no celular sem baixar nada**: o PC sobe um servidor na rede da loja, o celular lê um **QR Code** e o site abre **já logado na conta** que está no PC.
- Ao tocar em **Desconectar** no celular (ou sair da rede), aquela conta sai daquele celular.
- **Não vende** pelo site. Serve para **acompanhar**: como está o dia, o que vendeu, abrir o **PDF do comprovante** e **reenviar** para outra pessoa.
- **Clientes**: cadastrar cliente, ajustar o cadastro e **dar baixa** quando o cliente paga um valor na conta (crediário).

### 24.2 O que já existe e vai ser aproveitado
| Peça | Onde | Como entra |
|---|---|---|
| Servidor local Kestrel + site embutido (Produtos, Vendas, Painel, Contagem) | `src/NexusLS.Movel` (`NexusMovel.exe`, porta 5123) | É a base. Vira a "casca" do novo site |
| Resumo do dia, comparação, formas, mais vendidos | `ResumoVendasService`, `InicioService` (Core) | Tela Início/Hoje, sem mudar regra |
| PDF do comprovante | `ComprovanteEstreito.Gerar` / `DocumentosPdf.ComprovanteVenda` (Core) | Rota que devolve o PDF da venda |
| Conta do cliente (títulos, saldo, FIFO) | `ContaCorrente.Calcular` (Core) | Tela da conta do cliente |
| Cadastrar cliente / registrar pagamento | `ClienteService.CadastrarAsync` / `RegistrarPagamentoAsync` | As únicas gravações do site |
| Quem está logado e o que pode | `Sessao.Atual`, `Sessao.Pode(Permissao)` (App) | O celular herda a pessoa e as permissões |
| Fila para a nuvem | `FilaSincronizacaoInterceptor` | Cliente/pagamento feitos no celular sobem como se fossem do PC |

### 24.3 Decisões de arquitetura (propostas)
1. **Servidor dentro do Nexus do PC**, não mais um `.exe` separado (era a "fase 4" do Nexus Móvel). Motivo: para abrir "já logado" o servidor precisa saber quem está logado no PC, e as gravações (cliente, baixa) têm de passar pelo mesmo banco e pela mesma fila da nuvem do app, sem dois programas gravando o SQLite ao mesmo tempo. O `NexusLS.Movel` vira biblioteca usada pelo App; o `NexusMovel.exe` continua existindo só para quem já usa a consulta de produtos.
2. **Liga e desliga pelo Nexus**: botão "Abrir no celular" (topo ou Configurações > Celular). Liga o servidor, mostra o QR e a lista de celulares conectados. Fechar o Nexus ou trocar de usuário no PC derruba todos os celulares.
3. **Entrada pelo QR (sem PIN, sem senha)**:
   - O QR leva `http://<ip-do-pc>:5123/entrar#t=<código>`. O código é **de uso único** e vale **2 minutos**; o PC gera um novo a cada abertura do QR.
   - O código vai depois do `#`, então não aparece em log de servidor; a página lê e troca por uma **sessão** (cookie `HttpOnly`, `SameSite=Strict`).
   - A sessão guarda: qual funcionário, qual aparelho (nome do navegador), quando entrou, último contato.
   - O PIN antigo do Nexus Móvel fica só para o `NexusMovel.exe` separado.
4. **Desconectar**:
   - Botão **Desconectar** no celular: apaga a sessão no PC e o cookie no celular. Para entrar de novo, só lendo um QR novo.
   - **Saiu da rede / sumiu**: sessão sem contato por X minutos (proposta: 15) expira sozinha depois de **15 minutos** (decidido, ver 24.8).
   - No PC: lista "Celulares conectados" com **Desconectar** por aparelho e **Desconectar todos**.
5. **Permissões**: o celular faz só o que a pessoa logada no PC pode fazer (`Sessao.Pode`). Ex.: funcionário sem permissão de crediário não vê a baixa. Toda gravação feita pelo celular entra em **Atividades** com "(pelo celular)".
6. **Gravação**: o servidor deixa de ser "somente leitura", mas **só** em 3 coisas: cadastrar cliente, editar cliente, registrar pagamento do cliente. Tudo pelo `ClienteService` (mesmas regras e validações do PC). Nada de venda, estoque, caixa ou cancelamento.
7. **Rede**: HTTP na rede local (como hoje). Consequências: o botão "Compartilhar arquivo" do celular (Web Share) só funciona em HTTPS; por isso o reenvio do PDF é feito por **baixar/abrir o PDF** e compartilhar pelo próprio leitor de PDF do celular, ou mandar o link do WhatsApp com o resumo em texto. HTTPS local fica para depois.

### 24.4 Telas do site (celular)
1. **Hoje** (abre aqui): total vendido, nº de vendas, ticket médio, comparação com ontem, total por forma de pagamento, caixa aberto/fechado. Atualiza sozinho a cada 30 s.
2. **Vendas**: lista do dia (troca para 7 dias / mês / data escolhida), hora, nº da venda, cliente, total, forma. Busca por nº, cliente ou produto.
   - **Detalhe da venda**: itens, tamanhos, desconto, pagamentos, cliente, vendedor.
   - **Comprovante**: "Ver PDF" (abre no celular), "Baixar", "Enviar no WhatsApp" (pede o número, já sugere o do cliente; abre o WhatsApp com a mensagem pronta e o PDF baixado para anexar).
3. **Clientes**: busca por nome, CPF ou telefone; ficha com saldo devedor, vencidos, limite.
   - **Novo cliente** e **Editar** (mesmos campos obrigatórios do PC).
   - **Conta**: títulos em aberto, pagamentos feitos.
   - **Receber pagamento (dar baixa)**: valor, forma (dinheiro, Pix, cartão…), observação; mostra antes como fica o saldo e qual título é quitado (FIFO, igual ao PC); pede confirmação; gera o **recibo do pagamento em PDF** para reenviar.
4. **Mais**: produtos (consulta que já existe), painel do dono, contagem, e **Desconectar**.

### 24.5 Rotas novas (atrás da sessão; sem sessão = 401)
| Rota | O que faz |
|---|---|
| `POST /api/entrar` `{codigo}` | troca o código do QR por sessão |
| `POST /api/sair` | apaga a sessão |
| `GET /api/eu` | nome da pessoa, loja, permissões (para a tela esconder o que não pode) |
| `GET /api/vendas?de=&ate=&texto=` | lista de vendas |
| `GET /api/vendas/{id}` | detalhe |
| `GET /api/vendas/{id}/comprovante.pdf` | PDF do comprovante |
| `GET /api/clientes?texto=` / `GET /api/clientes/{id}` | busca e ficha com a conta |
| `POST /api/clientes` / `PUT /api/clientes/{id}` | cadastrar / editar |
| `POST /api/clientes/{id}/pagamentos` | dar baixa (com chave de repetição, para não lançar 2x se o celular reenviar) |
| `GET /api/clientes/{id}/pagamentos/{pid}/recibo.pdf` | recibo do pagamento |

### 24.6 Segurança
- Código do QR de uso único, 2 min; sessão expira por inatividade; tudo some ao fechar o Nexus.
- Gravações só com permissão da pessoa logada; registradas em Atividades.
- Valor da baixa validado no servidor (maior que zero, não maior que a dívida sem confirmar "ficar com crédito").
- Mesmo cuidado de hoje: `textContent` na tela, CSP restritiva, `no-store` na API, bloqueio de tentativas por IP.
- O servidor responde só na rede local (IP privado); nada vai para a internet.

### 24.7 Ordem para fazer (cada etapa testada e publicada antes da próxima)
1. **E1 – Servidor dentro do Nexus + QR + sessão + Desconectar** (tela no PC com QR e lista de celulares). Site só com "Hoje".
2. **E2 – Vendas**: lista, detalhe, PDF do comprovante, enviar no WhatsApp.
3. **E3 – Clientes (leitura)**: busca, ficha, conta.
4. **E4 – Clientes (gravação)**: novo, editar, dar baixa + recibo em PDF; registro em Atividades.
5. **E5 – Visual**: mesmo visual novo do Nexus Móvel (azul-marinho e amarelo), testado em celular real.
Testes em `tests/NexusLS.Movel.Tests` para cada rota (401 sem sessão, código vencido/repetido, permissão negada, baixa duplicada).

### 24.8 Decisões do Lucas (21/12/2026)
1. **Sem contato por 15 minutos** (saiu da rede, celular parado) = sessão expira sozinha. O botão Desconectar continua saindo na hora.
2. **Vários celulares ao mesmo tempo**: pode.
3. **Quem entra** (decisão deixada para o Claude): o celular entra com **a pessoa logada no PC no momento em que o QR foi gerado**, com as permissões dela. Sem login ativo no PC (nenhum funcionário cadastrado), entra como o dono, com tudo liberado, igual ao PC. Se no PC alguém sai ou troca de usuário, os celulares abertos por aquela pessoa são desconectados. Motivo: não precisa de PIN no celular, e ninguém ganha pelo celular mais do que tinha no PC.
4. **Pagamento maior que a dívida**: não recusa; quita o que deve e **a diferença fica como crédito do cliente** (a tela mostra antes: "Quita R$ X e fica R$ Y de crédito").

### 24.9 Achados ao montar o código (21/12/2026)
- **Correção do que escrevi antes:** o crédito do cliente JÁ existe no Core (`Cliente.CreditoCentavos`, `AjustarCreditoAsync`, histórico `AjusteCreditoCliente`). Só faltava receber um valor maior que a dívida. Isso virou `ClienteService.ReceberDoClienteAsync` (arquivo `ClienteService.Recebimento.cs`): quita a dívida (título mais antigo primeiro) e a sobra entra como crédito, tudo numa transação. O recebimento no PC continua recusando valor maior que a dívida (não mexi).
- **Operador:** `RegistrarPagamentoAsync` usa `OperadorAtual.Nome` (quem está no PC). O recebimento novo recebe o nome da pessoa da sessão do celular.
- **Rotas antigas do Nexus Móvel** (`/api/painel`, `/api/vendas/resumo`, `/api/contagem`, `/api/documentos`) passaram a exigir permissão no modo celular (`AcessoCelular.ExigidaPelaRota`): painel = Relatórios ou Financeiro; vendas = Vender, Caixa ou Relatórios; contagem = Estoque; documentos = Estoque ou Relatórios.
- **Dinheiro que sobra não entra no caixa.** A sobra vira crédito (ajuste de saldo), mas não gera lançamento de entrada no caixa; só o valor que quitou a dívida aparece como pagamento recebido. Se o Lucas quiser a sobra contada no caixa, é uma etapa a mais (decidir com ele).

### 24.10 Situação (21/12/2026): E1 a E5 feitas no código, falta testar em celular real
**Tudo compila e passa nos testes** (Movel: 66; mais 4 do "Abrir no celular" no App). A tela foi conferida no navegador do app em tamanho de celular (Hoje, Vendas e detalhe, Clientes, ficha, Receber pagamento com prévia e confirmação em 2 toques) e a janela do QR foi renderizada fora da tela. **Não foi testado em um celular de verdade, nem com firewall do Windows, nem com login de funcionário real.**

| Parte | Onde |
|---|---|
| Código do QR, sessões (15 min), vários celulares, eventos de entrar/sair | `src/NexusLS.Movel/Celular/` |
| Entrar/sair/eu, permissões por rota | `AcessoCelular.cs` |
| Vendas: lista, detalhe, PDF estreito, link do WhatsApp | `VendasCelular.cs` |
| Clientes: busca, ficha, cadastrar, editar, prévia e baixa (chave de repetição), recibo PDF | `ClientesCelular.cs` |
| Regras de recebimento com sobra em crédito | `NexusLS.Core/Services/ClienteService.Recebimento.cs` |
| Recibo do pagamento em PDF | `DocumentosPdf.ReciboDoPagamentoDoCliente` |
| Servidor dentro do Nexus (porta 5124), QR, derruba celulares ao trocar de usuário, atividades | `src/NexusLS.App/Celular/ServidorCelularNoNexus.cs` |
| Janela "Abrir no celular" (QR novo a cada 100 s, lista, Desconectar, Desligar) | `src/NexusLS.App/Views/AbrirNoCelularWindow.cs` |
| Botão no menu lateral ("Abrir no celular") | `Views/MenuLateral.xaml` |
| Site do celular | `wwwroot/celular.html`, `celular.js`, `celular.css` |
| Testes | `CelularTests.cs`, `CelularApiTests.cs` (Movel); `AbrirNoCelularTests.cs` (App) |

**Como usar:** no Nexus do PC, menu lateral > **Abrir no celular**. Leia o QR com a câmera do celular (mesmo Wi-Fi). O servidor só liga quando a janela abre e desliga quando ela fecha sem celular conectado.

**Decisões que tomei sem perguntar (mudar se o Lucas quiser):**
- O botão fica no **menu lateral**, abaixo da nuvem (aparece para todos os usuários; o que cada um vê no celular segue as permissões dele).
- Fechar a janela com celular ainda conectado **mantém o servidor ligado** até desconectarem (ou "Desligar e fechar").
- Cadastro de cliente pelo celular exige CPF/CNPJ conferido, igual à tela do PC; o celular só edita nome, documento, telefone, e-mail e observação (limite, endereço e atacado ficam como estão).
- Reenviar o comprovante: o celular abre o WhatsApp (`wa.me`) com a mensagem pronta; o PDF o usuário baixa e anexa (o navegador não anexa arquivo em HTTP).

**Cuidados antes de publicar:**
- O `NexusLS.exe` agora leva o ASP.NET Core (era 207 MB na 1.2.x): rodar o `publicar-tudo.ps1` e conferir o tamanho e se abre em PC fraco. O servidor não liga sozinho.
- Na primeira vez o Windows pergunta se libera o Nexus na rede (Firewall): marcar **Rede privada**. O comando de liberação manual está na janela, em "O celular não abre a página?".
- HTTPS local (câmera ao vivo, instalar como app) continua fora.

## Relatório do dia por QR, fechar o caixa e desligar o PC (22/12/2026)

Pedido do arquivo "Nexus - Relatorio QR Code.md".

- **Caixa (PC):** botão "Imprimir relatório" sai na impressora de comprovantes com a data e um QR Code
  (`NEXUS-DIA:aaaa-mm-dd`). O papel não leva valores. Opção "Imprimir o relatório com QR Code ao fechar".
- **Celular, aba Mais:** "Ler QR do relatório" (tira foto, o PC lê o QR), "Relatório de hoje",
  "Fechar o caixa" e "Desligar o computador da loja".
- **Relatório completo:** total, vendas, peças, cada forma de pagamento, descontos, acréscimo do crédito,
  canceladas e venda por venda (quem, quando, cliente). Sem custo nem lucro.
- **Permissões:** relatório = Caixa ou Relatórios; fechar = Caixa; desligar = Configurações.
- **Desligar:** pede confirmação, avisa venda em andamento ou caixa aberto, espera 1 minuto e dá para cancelar.
- **Ficou de fora:** impostos e taxa cobrada pela maquininha da loja (o Nexus não guarda esses valores).
