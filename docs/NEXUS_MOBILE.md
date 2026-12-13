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
| Documentos relacionados | `docs/NEXUS_MOVEL.md`, `docs/PROJETO_ANDROID_E_CATALOGO.md`, `docs/FIREBASE_MESMO_BANCO_DO_ERP.md`, `docs/GRAVACAO_DADOS_E_FIREBASE.md`, `docs/VALIDACAO_NUVEM.md`, `docs/REGRAS_FIRESTORE_POR_LOJA.md`, `docs/LICENCAS_FIREBASE.md`, `ARQUITETURA_SINCRONIZACAO.md` |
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
6. **Venda no celular (PDV)**: só depois, uma tela por vez. Não está planejada para já.
7. **Etiquetas** no celular (impressora Bluetooth/Wi-Fi): marco M4 antigo, depois.
8. Pendências visuais: ícone próprio e tema (hoje o ícone/splash são os do modelo MAUI, cor `#512BD4`).

---

## 6. Firebase / nuvem

- O celular usa o **mesmo Firebase do ERP PDV Life** (projeto `pdv---lifesurf`, empresa `lifesurf-principal`, segundo `docs/FIREBASE_MESMO_BANCO_DO_ERP.md`), onde já estão vendas e estoque. O app só **lê**.
- Já está na nuvem (não precisa criar): vendas com itens, turnos/movimentos/fechamentos de caixa, clientes, fornecedores, compras, pedidos, lançamentos e contas financeiras, cheques, matéria-prima, ordens de produção; no projeto do catálogo, produtos (preço, estoque) e resumo por dia/loja.
- Documentos do ERP vivem em `empresas/{empresa}/...` (ex.: `produtos/{id}` com preços em reais, grade como mapa `tamanho -> quantidade`, `estoqueTotal`).
- Acesso: login do usuário (Firebase Auth e-mail/senha) + API REST do Firestore. As regras do Firestore do ERP é que mandam; "permissão negada" é um erro esperado se o usuário não tiver acesso.
- **Limite honesto:** o que o Nexus não envia à nuvem não aparece no celular. Estoque por tamanho precisa ser conferido (o catálogo leva o total).
- As regras do Firestore **por loja** ainda não foram publicadas (aguarda a lista de e-mails).

---

## 7. Regras que não podem ser quebradas

1. **Nunca gravar no Firebase do ERP** a partir do celular enquanto não houver decisão explícita do Lucas. Hoje o celular é só leitura. A trava `GuardaErp` do Core recusa destinos de gravação apontando para o projeto do ERP.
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
- **O que o dono quer:** na venda em Pix, o celular mostrar um QR Code para o cliente pagar. Chave Pix da loja informada pelo dono: **08131239411** (guardar em Ajustes do app, não fixa no código; confirmar com o dono se é CPF ou celular: celular precisa do prefixo `+55`).
- **Já existe pronto no Core:** `src/NexusLS.Core/Pdf/PixCopiaECola.cs` (`PixCopiaECola.Montar(chave, nome, cidade, valorCentavos)`) gera o "Pix copia e cola" (BR Code estático do Banco Central, com CRC16). É C# puro: dá para ligar ao projeto Android com `<Compile Include="..\NexusLS.Core\Pdf\PixCopiaECola.cs" Link="Pix\PixCopiaECola.cs" />`, como já é feito com `GuardaErp.cs`.
- **O QR em si:** o pacote `ZXing.Net.Maui.Controls` (já no app, `.UseBarcodeReader()` em `MauiProgram.cs`) tem `BarcodeGeneratorView` (`Format = QrCode`, `Value = copiaECola`), então não precisa de biblioteca nova.
- **Fluxo sugerido:** ao tocar "Finalizar" com Pix → tela cheia com o QR (fundo branco), o valor grande e o botão "Copiar código"; botões "Recebi o Pix — registrar a venda" e "Cancelar". **A venda só é gravada no Firebase depois do "Recebi"** (a confirmação é manual: o app não consegue saber se o Pix caiu, pois o Pix vai direto para a conta da loja, sem banco ou API no meio).
- **Valor:** o QR leva o valor final da venda (com desconto; Pix não tem acréscimo). Cidade e nome da loja vão no QR (nome sem acento, até 25 letras; cidade até 15).
- **Depois (opcional):** o mesmo QR no PDF do comprovante de venda a prazo, como o PC já faz nos PDFs de cobrança.

