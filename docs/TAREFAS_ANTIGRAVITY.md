# Tarefas para o Antigravity

Leia este arquivo inteiro antes de começar. Depois leia `docs/PLANO_UNICO.md` (o plano geral) e `README.md` (como o programa é organizado). Escrito em 01/12/2026, com o Nexus na versão 1.2.114.

## Quem é quem

- **Lucas** é o dono do Nexus LS (PDV e controle de estoque de uma loja de roupas, em C# .NET 10 com WPF). Tudo é em português do Brasil: telas, comentários, nomes e mensagens de commit.
- **Claude** (outra ferramenta, em outras sessões) cuida da lógica delicada: dinheiro, caixa, dados, segurança, nuvem e publicação de versões.
- **Você (Antigravity)** cuida de telas, layout e trabalho mecânico, listados abaixo.

## Regras que valem para tudo

1. **Não escreva no Firestore real** e **não altere** `firebase/*.rules`. Não mude configurações de segurança, permissões nem chaves.
2. **Nunca coloque senha, chave ou token** em arquivo, commit, log ou chat. O Lucas digita esses dados no programa.
3. **Teste antes de entregar.** Compile e rode as três suítes; todas precisam passar:
   ```
   dotnet build NexusLS.slnx
   dotnet test tests/NexusLS.Tests
   dotnet test tests/NexusLS.App.Tests
   dotnet test tests/NexusLS.Movel.Tests
   ```
   Para ver uma tela, os testes `Captura*` geram imagens quando a variável `NEXUSLS_PRINTS` aponta para uma pasta. Rode **um teste por vez** (`--filter`).
4. **Os testes usam banco temporário.** Nunca abra nem altere `%LOCALAPPDATA%\NexusLS\nexus.db` (é o banco real da loja). Se precisar ler, abra somente leitura.
5. **Dinheiro é sempre em centavos inteiros** (`long`), nunca `double`. Venda nunca é apagada, só cancelada com motivo.
6. **Mudou o banco?** Precisa de migração (`dotnet ef migrations add Nome --project src/NexusLS.Core`) e o arquivo da migração tem de ir **no mesmo commit** da mudança do modelo. Sem ela o programa não abre.
7. **Commits:** adicione os arquivos pelo nome (`git add caminho/arquivo`), nunca `git add .` nem `git add src`. Outras sessões trabalham ao mesmo tempo na mesma pasta; um commit largo já levou, por engano, arquivo de outra pessoa. Antes de commitar, rode `git status` e confira que só há arquivos seus.
8. **Mensagem de commit** em português, no estilo `feat(area): o que mudou` ou `fix(area): ...`.
9. **Antes de mexer num arquivo, veja se ele já está modificado** (`git status`). Se estiver e não for seu, não toque: outra sessão está trabalhando nele.
10. **Não publique versão sem combinar.** Quem publica é o Claude. Se o Lucas pedir para você publicar, veja a última versão com `gh release list --repo Lukkzz11/Nexus-LS---Update --limit 1` e use uma maior; a publicação sai de uma cópia limpa do repositório (`git worktree add`) com `publicar-tudo.ps1 -Versao X.Y.Z -Notas "..."`, copiando antes `catalogo/pacotes/OrderSeparator.zip` para a cópia.
11. **Não mexa em `E:\estamparia-manager`** (Order Separator): há alterações sem commit de outra sessão.

## Tarefas, na ordem

### 1. Atalho da Gestão no Nexus Hub abre o Nexus, não a Gestão (defeito, tamanho P)
O Lucas disse: "o Gestão está abrindo o Nexus, não a Gestão direto, o atalho no Nexus Hub".
- O Hub (`src/NexusLS.Atualizador/MainWindow.xaml.cs`, perto das linhas 783 a 802: `CardAppGestao_MouseDown` e `BtnIniciarGestao_Click`) chama `IniciarNexus("--gestao", "Nexus Gestão")`, e o Nexus (`src/NexusLS.App/App.xaml.cs`, perto da linha 74) reconhece `--gestao`.
- Descubra **qual atalho falha** (cartão no Hub, botão, atalho na área de trabalho, atalho no menu Iniciar ou o botão dentro do Nexus) e conserte. Verifique também se, com o Nexus já aberto, a Gestão abre sozinha em vez de focar o balcão.
- Pronto quando: cada caminho acima abre a janela da Gestão, com e sem o Nexus aberto.

### 2. Dividir os arquivos grandes (mecânico, tamanho M)
- `src/NexusLS.Atualizador/MainWindow.xaml.cs` (cerca de 2.000 linhas) e `src/NexusLS.BarTender/Views/Designer/DesignerView.xaml.cs` (cerca de 1.600).
- Separe em arquivos parciais (`MainWindow.Algo.cs`), **sem mudar comportamento**. Os testes devem continuar passando exatamente como estão.

### 3. Mensagens para clientes (telas, tamanho M)
Aniversário, cobrança e clientes sumidos, num lugar só. **O envio continua manual** (abre o WhatsApp com o texto pronto; nada é enviado sozinho).
- Já existe: aviso de aniversariantes e botão "Cobrar no WhatsApp" na ficha do cliente (`ClientesViewModel`), mensagem de cobrança editável em Configurações > Comunicação, e a regra de clientes sumidos no Consultor.
- Falta: uma tela que reúne as três listas, deixa editar o texto de cada tipo e abre o WhatsApp de cada cliente. Pergunte ao Lucas os textos padrão antes de fechar.

### 4. Painel do dono no celular (tamanho M/G)
Parte do Nexus Móvel (`src/NexusLS.Movel`, descrito em `docs/NEXUS_MOVEL.md`): hoje é uma página aberta no navegador do celular, só leitura, na rede da loja. Falta o painel com vendas do dia, caixa, contas e estoque baixo. Pergunte ao Lucas o que mostrar antes de começar.

### 5. Loja Online (tamanho G)
Ver `docs/IDEIA_NEXUS_LOJA_ONLINE.md` (as decisões abertas estão na seção 7: pergunte ao Lucas) e o código em `src/NexusLS.LojaOnline` e `web/catalogo`. Falta: fotos dos produtos, atacado, link ou QR, site público e pedido voltando ao Nexus.

### 5b. App "Nexus Catálogo" no Hub (pedido de 01/12, tamanho M, em etapas)
O Lucas quer o **editor e o publicador de catálogo fora da Gestão**, como um app com cartão no Nexus Hub. Leia `docs/PROJETO_ANDROID_E_CATALOGO.md`, parte A. Faça **a etapa 1 e a etapa 2** e pare para o Lucas conferir antes da 3:
1. Cartão "Nexus Catálogo" no Hub (abrir `NexusLojaOnline.exe`, mostrar versão, instalar ou atualizar, como o cartão do BarTender e o da Gestão; veja `MainWindow.LojaOnline.cs`, que hoje só atualiza). O instalador (`src/NexusLS.Setup/Instalador.cs`) passa a incluir o programa, com opção para não instalar.
2. Na Gestão, o item "Editor do catálogo" vira "Abrir o Nexus Catálogo" (abre o app; se não estiver instalado, avisa e manda abrir o Hub). **Não apague** a tela "Catálogo online" nem nada dela.
- Pronto quando: o Hub abre o Catálogo, o instalador novo instala o programa, a Gestão abre o app, e as três suítes passam.
- Etapa 3 (mover a tela "Catálogo online" para o app) é grande e mexe em ViewModels compartilhados: **não faça** sem combinar com o Lucas e comigo.

### 6. Fica para depois, não comece
- App Android (o `.apk` instalado por fora da Play Store). Deve fazer quase o mesmo que o Nexus e ter as etiquetas embutidas.
- Estúdio de artes.

## Ao terminar (obrigatório)

Quando acabar **cada tarefa** (ou quando parar por qualquer motivo), **atualize `docs/PLANO_UNICO.md`**:

1. Na seção 1 ("O que já está feito"), acrescente uma linha com o que você fez e em qual versão (ou "ainda não publicado").
2. Nas seções 2 a 7, **risque ou apague** o que ficou pronto e deixe só o que falta.
3. Acrescente embaixo, numa seção nova chamada **"Relatório do Antigravity"**, com a data:
   - o que foi feito, arquivo por arquivo, em poucas linhas;
   - o que **não** foi feito e por quê;
   - o que o Lucas precisa testar na loja (passo a passo curto);
   - qualquer problema que você achou e não resolveu.
4. Faça o commit **só** desse arquivo e dos seus (`git add docs/PLANO_UNICO.md ...`), envie com `git push` e avise o Lucas.

Se alguma tarefa for maior do que parece, ou se faltar uma decisão do Lucas, **pare e pergunte**; não invente textos, preços nem regras.
