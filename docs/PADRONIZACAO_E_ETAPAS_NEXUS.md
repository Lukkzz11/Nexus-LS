# Plano de Etapas e Padronização Visual — Suíte Nexus

> **Handoff atualizado em 02/12/2026** — Pronto para continuação (Fase 2: `NexusLS.Setup` e Fase 3: demais aplicativos).

Este documento define o **padrão visual e de experiência (Design System)** para toda a suíte Nexus e registra o andamento real de cada fase.

---

## 1. Modos de Padronização (Obrigatório para Todos os Apps)

Todos os aplicativos da suíte devem seguir as mesmas regras visuais e de interação para formar um único ecossistema coeso:

### 1.1 Identidade e Paleta de Cores
- **Barra lateral (Navigation Rail / Sidebar):** Fundo escuro corporativo `#0D1526`, borda `#1E293B`, item ativo com destaque azul `#2563EB` (pilar esquerdo `3px` em `#3B82F6` + fundo `#3D2563EB`) e texto branco `#FFFFFF`.
- **Área de trabalho (Canvas):** Fundo claro `#F3F6FB` com cartões em branco `#FFFFFF` e bordas sutis `#E2E8F0` (`CornerRadius="14"`).
- **Tipografia:** `Segoe UI` (WPF) com hierarquia clara:
  - Título de página: `20px` ExtraBold (`#0F172A`)
  - Título de seção: `17px–18px` ExtraBold (`#0F172A`)
  - Texto padrão: `13px–14px` (`#475569`)
  - Metadados / legendas: `10.5px–12px` (`#64748B`)
- **Gradientes oficiais por aplicativo (Capas e Destaques):**
  - **Nexus LS (PDV):** `#1E3A8A` → `#2563EB` → `#38BDF8` (`GradNexusLS`)
  - **Nexus Gestão:** `#0F172A` → `#1E293B` → `#0EA5E9` (`GradGestao`)
  - **Nexus BarTender:** `#92400E` → `#D97706` → `#FBBF24` (`GradBarTender`)
  - **Nexus Catálogo:** `#065F46` → `#059669` → `#34D399` (`GradCatalogo`)
  - **Alinhavo:** `#4C1D95` → `#7C3AED` → `#A78BFA` (`GradAlinhavo`)
  - **Nexus Móvel:** azul-marinho e amarelo — `#001D3D` → `#003566` com destaque `#FFC300`

### 1.2 Ícones Oficiais e Marca
- **NÃO trocar nem reinventar ícones:** utilizar exclusivamente as geometrias oficiais de `src/NexusLS.Atualizador/Resources/Icones.xaml` e o emblema oficial `Assets/emblema.png`.
- **Consistência:** o mesmo ícone do aplicativo na barra lateral deve aparecer no cartão da grade e na página individual do app.

### 1.3 Semântica de Status (Padrão Único)
- **Verde (`#16A34A` / `#22C55E`):** Aberto agora / Servidor Online / Licença Ativa / Tudo íntegro.
- **Âmbar (`#D97706` / `#F59E0B`):** Atualização disponível / Atenção.
- **Neutro (`#0F172A` sobre `#FFFFFF`):** Instalado / Pronto para uso.
- **Vermelho (`#DC2626`):** Erro crítico / Serviço parado com falha.

### 1.4 Padrão de Cartões e Ações (Sem "Cara de Executável")
- **Remover tamanho em MB, caminhos de pasta e botões técnicos** dos cartões principais.
- **Estrutura do card estilo Launcher:**
  1. Capa visual `16:9` (`Height="168"`, `CornerRadius="14"`) com gradiente do app, marca d'água do ícone oficial, título + subtítulo curto, botão pílula de ação (`Abrir` / `Instalar` / `Atualizar`) e faixa inferior translúcida de status + versão limpa (`v1.2.129`).
  2. Abaixo da capa: apenas `[Ícone oficial] + Nome do aplicativo`.
- **Ações técnicas** (abrir pasta de instalação, diagnósticos, logs) ficam recolhidas na página individual do app (`PageDetalheApp`) ou na aba **Diagnóstico**.

### 1.5 Navegação Lateral Minimizável
- Toda janela principal com menu lateral deve suportar **modo expandido (`228px`)** e **modo compacto apenas ícones (`74px`)**, com tooltips nos ícones quando recolhido.

---

## 2. Etapas de Execução e Status Atual

### Fase 1 — Nexus Hub (`src/NexusLS.Atualizador`) — ✅ Concluída (em working tree local)
Refatoração completa da interface do Hub para o modelo de Launcher aprovado:
- [x] **Barra lateral escura minimizável (`228px` ⇄ `74px`):** botão `‹ / ›` no topo, abas **Início**, **Aplicativos**, **Mais apps**, seção **Meus Apps** (acesso direto aos 5 módulos desktop com ícones oficiais) e rodapé (**Atualizações**, **Licença**, **Diagnóstico**, **Sobre** + status/HWID).
- [x] **Aba `Início`:** Hero Banner interativo com 3 slides (*Nexus Gestão*, *Nexus LS*, *Nexus Catálogo*), painel glass de ambiente da loja, grade **Notas de Atualização mais recentes** e resumo compacto da estação.
- [x] **Aba `Aplicativos`:** grade de 3 colunas com filtros (`Todos`, `Instalados`, `Com atualização`), capas `16:9` com gradientes oficiais, faixa inferior de status/versão limpa (sem MB nem botão de pasta) e `[Ícone oficial] + Nome` abaixo.
- [x] **Página Individual do App (`PageDetalheApp`):** banner do app, situação, versão, módulo, botão principal (`Abrir` / `Instalar` / `Atualizar`) e opção discreta `Abrir pasta de instalação`.
- [x] **Arquivos alterados/criados na Fase 1:**
  - `src/NexusLS.Atualizador/MainWindow.xaml` (novo layout Launcher, sidebar minimizável, `PageInicio`, `PageAplicativos`, `PageDetalheApp`, mantendo 100% dos `x:Name` existentes).
  - `src/NexusLS.Atualizador/MainWindow.Launcher.cs` (novo partial: collapse da sidebar, carrossel Hero, filtros de aplicativos e `PageDetalheApp`).
  - `src/NexusLS.Atualizador/MainWindow.xaml.cs` (integração de `aplicativos` e `detalhe` em `NavegarPara`; remoção de `MB` em `TxtVersaoDetalheNexus` e `TxtVersaoDetalheBarTender`).
  - `src/NexusLS.Atualizador/MainWindow.LojaOnline.cs` (remoção de `MB` em `TxtVersaoDetalheCatalogo`).
  - `src/NexusLS.Atualizador/MainWindow.Alinhavo.cs` (remoção de `MB` em `TxtVersaoDetalheAlinhavo`).
- [x] **Validação executada:**
  - `dotnet build src/NexusLS.Atualizador/NexusLS.Atualizador.csproj`: **0 avisos, 0 erros**.
  - `NexusLS.Tests`: **1739/1739 aprovados (0 falhas)**.
  - Testes do Hub em `NexusLS.App.Tests` (`AlinhavoNuvemTests`, `GestaoPeloHubTests`, `NexusCatalogoHubTests`): **33/33 aprovados**.
  - Publicado localmente para teste no atalho da Área de Trabalho: `C:\NexusLS\publicar\atualizador.exe` (`v1.2.130`).
- [x] **Refinamento de fluidez (pós-Fase 1):**
  - Barra lateral recolhe/expande com animação; no modo recolhido o botão fica abaixo do logo e a seção "Meus apps" vira uma linha.
  - Troca de páginas com entrada suave; cartões com elevação, zoom e sombra ao passar o mouse; feedback "Abrindo…" nos botões de abrir.
  - Hero gira sozinho a cada 7 s (pausa com o mouse em cima) com transição de cores e texto.
  - "O que há de novo" lido das notas da release (linhas `- App: texto`), também na página de cada app; filtros usam o estado real dos apps.
  - Tela **Atualizações** refeita: uma linha por app, selo de versão (verde em dia / âmbar com atualização), menu `⋯`, botão "Atualizar tudo" e aviso claro quando a nuvem não responde (inclusive limite do GitHub).
  - Corrigido: a verificação em segundo plano lia a tela fora da thread da interface e sempre falhava em silêncio.
  - Notas das próximas releases: com acentos e no formato `- App: texto`. Próxima versão publicada: **≥ 1.2.130**.
- [x] **Ajustes pedidos depois da revisão (02/12/2026):**
  - Banner do Início troca a cada 45 s; "Licença ativa" com texto escuro/branco e pontinho de cor (antes verde, ruim de ler).
  - Barra lateral fica só com ícones e abre por cima do conteúdo ao encostar o mouse; fecha ao clicar em qualquer lugar. A seta ficou sem contorno.
  - Passar o mouse num item do menu (inclusive Meus apps) já mostra a tela dele.
  - Aplicativos: cartão cresce e fica por cima dos outros no hover; selos com texto escuro e pontinho de cor; filtro "Não instalados".
  - "Mais apps" virou **Plugins**.
  - Atualizações: banner de resumo, linhas para Nexus LS, Nexus Gestão, BarTender, Nexus Catálogo, Alinhavo e Nexus Hub, e a lista "O que veio na última versão".
  - Licença, Diagnóstico e Sobre no mesmo visual (banner + cartões). O Diagnóstico mostra "Não verificado" até ser executado.
- [ ] **Pendente antes de publicar na nuvem:** revisar ajustes finais pedidos pelo usuário (se houver), fazer commit seletivo dos arquivos de `src/NexusLS.Atualizador` e publicar release oficial quando autorizado.

---

### Fase 2 — Apps de Instalação (`src/NexusLS.Setup`) — ✅ Concluída (em working tree local)
Alinhamento completo do instalador e do diálogo ao Design System do Nexus Hub:
- [x] **Identidade Visual Unificada (`JanelaSetup.xaml`, `JanelaSetup.xaml.cs`, `JanelaDialogo.xaml`):**
  - Sidebar escura `#0D1526` com o ícone oficial `Assets/app-hub.png`, timeline conectada (`#2563EB` ativo / `#16A34A` concluído / `#1E293B` pendente) e cartão de HWID.
  - Área direita `#F3F6FB` com cartões brancos (`CornerRadius="14"`), bordas `#E2E8F0`, campos arredondados (`CornerRadius="10"`) e botões pílula (`CornerRadius="18"`).
  - Diálogo `JanelaDialogo.xaml` atualizado com barra `#0D1526`, ícone `app-hub.png`, bordas `14px` e botões pílula.
- [x] **Seleção de Módulos Estilo Launcher (Passo 4):**
  - Cartões limpos com os ícones e gradientes oficiais de cada aplicativo (`app-pdv.png`, `app-etiquetas.png`, `IconeAlinhavo`, `IconeCatalogo`, `app-hub.png`).
- [x] **Progresso e Conclusão Limpos (Passos 5 e 6):**
  - Cartões centralizados (`CornerRadius="16"`), barra de progresso `#2563EB` e opção direta **"Abrir o Nexus Hub ao concluir"**.
- [x] **Validação:** `dotnet build src/NexusLS.Setup/NexusLS.Setup.csproj` com **0 avisos, 0 erros**.
- [ ] **Pendente:** revisão visual pelo usuário, commit seletivo de `src/NexusLS.Setup` e geração/publicação do `Nexus-Setup.exe` quando autorizado.

---

### Fase 3 — Demais Aplicativos da Suíte (Futuro) — 📋 Planejada
Aplicar gradualmente o Design System Nexus nos módulos operacionais:
- [ ] **`src/NexusLS.App` (Nexus LS / PDV, Nexus Gestão e Alinhavo):** unificar tokens de cores, botões pílula/arredondados, cartões e barra lateral minimizável (preservando atalhos de teclado e agilidade do balcão no PDV).
- [ ] **`src/NexusLS.BarTender`:** adotar cabeçalho limpo, cartões de modelos de etiqueta e paleta âmbar/clara padronizada.
- [ ] **`src/NexusLS.LojaOnline` (Nexus Catálogo):** alinhar cabeçalho do editor WebView e ações de sincronização ao padrão esmeralda/claro.
- [ ] **`src/NexusLS.Movel`:** alinhar interface mobile/web às mesmas cores de status, tipografia e cartões limpos do ecossistema.
