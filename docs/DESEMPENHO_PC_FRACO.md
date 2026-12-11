# Desempenho em PC fraco (alvo: 4 GB de RAM)

Pedido do dono em 9/12/2026: o Nexus LS precisa rodar liso num computador de loja simples, com cerca de **4 GB de RAM (DDR3)** e **processador muito antigo** (e disco comum). **Reforçado em 09/12/2026:** o **Modo leve** (seção 4 do `VISUAL_NOVO_NEXUS_LS.md`) tem que deixar o app "liso, liso" nesse tipo de máquina, não só desligar efeitos: vale para o Nexus LS e para o Nexus Etiquetas. **Primeira rodada feita em 09/12/2026 (v1.2.210):** veja o Registro no fim. O que falta (medir num PC fraco de verdade) está listado lá. Este arquivo é a lista de trabalho para quem for ajustar o app. Marque cada item ao concluir e registre o resultado medido.

**11/12/2026 (v1.2.213):** modo **Muito leve** feito e escolha dele no **Nexus Hub** (tela Diagnóstico). **v1.2.214:** fotos em miniatura, sem tela de descanso, tarefas de fundo (sincronização, backup, ERP, licença) esperam a venda (no máximo 30 min), aviso único na 1ª abertura em PC fraco (Hub) e o Etiquetas lê a escolha. Falta só medir num PC fraco de verdade.

## Meta

| Medida | Meta |
|---|---|
| Memória do programa (Gerenciador de Tarefas, "Conjunto de trabalho") ao ficar parado no PDV | abaixo de 250 MB |
| Memória após 1 hora de vendas, trocando de tela | cresce menos de 50 MB (sem vazamento) |
| Abrir o programa até o PDV pronto | abaixo de 5 s |
| Buscar produto no PDV (por tecla) | sem travar, abaixo de 50 ms com 20 mil produtos |
| Trocar de tela | abaixo de 300 ms |

Medir sempre no pior caso real: banco com milhares de produtos e vendas, e o programa aberto desde cedo.

## Regra de ouro

Nada de mudança que altere regra de negócio. Valem as regras do `PRESERVAR.md` (dinheiro em centavos, venda e baixa na mesma transação, nada é apagado, trilha de atividades). Depois de cada ajuste: `dotnet build` e `dotnet test` verdes.

## Onde olhar primeiro

1. **Medir antes de mexer.** Abrir o Nexus, anotar a memória parada e depois de navegar por todas as telas. Só otimizar o que aparece nos números.
2. **Listas e tabelas grandes** (produtos, vendas, Caixa, relatórios): usar virtualização (`VirtualizingStackPanel.IsVirtualizing`, `VirtualizationMode="Recycling"`) e nunca carregar tudo de uma vez; paginar ou filtrar no banco.
3. **Consultas ao SQLite** (`NexusLS.Core`): trazer só as colunas necessárias, `AsNoTracking()` nas leituras, índices nos campos de busca (nome, referência, código de barras, data da venda), nada de consulta dentro de laço.
4. **Busca do PDV**: manter o índice de produtos em memória enxuto (só nome, referência, código, preço, estoque), sem guardar fotos nem objetos pesados.
5. **Imagens**: miniaturas pequenas na lista, decodificar com largura limitada (`DecodePixelWidth`), liberar quando a tela fecha. Fotos do catálogo nunca na memória do PDV.
6. **Telas e ViewModels**: não manter todas as telas vivas ao mesmo tempo; criar ao abrir e soltar ao sair. Conferir se há eventos e temporizadores que ficam ligados depois de fechar a tela (principal fonte de vazamento).
7. **Efeitos do visual**: no Windows 10 ou em PC fraco, desligar o que pesa (Mica/transparência, sombras com desfoque, animações longas). Oferecer uma opção "Modo leve" em Configurações, que o app liga sozinho se a máquina tiver pouca RAM.
8. **Inicialização**: adiar o que não é necessário para vender (sincronização, verificação de atualização, catálogo online, impressoras) para depois que o PDV abrir, em segundo plano e com prioridade baixa.
9. **Coleta de lixo e publicação**: conferir `ServerGarbageCollector` desligado e `ConcurrentGarbageCollection` ligado no app de mesa, publicação com `TieredPGO`/ReadyToRun para abrir mais rápido, e sem bibliotecas que não são usadas.
10. **Segundo plano**: sincronização, backups e geração de PDF sem travar a tela; um trabalho pesado por vez.

## Teste final

- Rodar o programa numa máquina (ou máquina virtual) limitada a **4 GB de RAM e 2 núcleos**, com o Windows e o navegador abertos ao lado.
- Fazer 100 vendas seguidas pelo teclado, abrir Relatórios, Caixa e Estoque, trocar de tela 50 vezes, e conferir que não houve travada nem aumento contínuo de memória.
- Registrar abaixo os números antes e depois.

## Registro

| Data | O que foi feito | Memória parado | Memória após uso | Abertura |
|---|---|---|---|---|
| | (medição inicial) | | | |
| 09/12/2026 | Medição inicial neste PC (rápido), versão publicada sem as mudanças abaixo, modo Simulação | cerca de 232 MB | não medido | cerca de 3 s com o programa já em cache do disco; cerca de 7 s na primeira vez |
| 09/12/2026 | **Rodada 1 (v1.2.210):** pacote com código pré-compilado (ReadyToRun) no Nexus LS e no Nexus Etiquetas; coleta de lixo sem a thread de segundo plano; sem o perfilamento do JIT (TieredPGO); `ConserveMemory`; só o idioma pt-BR nos arquivos auxiliares. Já valia: modo leve automático abaixo de 6 GB de RAM ou até 2 núcleos. | não medido depois | não medido depois | não medido depois |

**Honesto sobre o resultado:** a publicação com ReadyToRun foi feita e abre sem erro, mas **não medi o ganho** (o teste abria e fechava o programa na tela do dono, então foi interrompido). Pelo que se sabe do .NET, o pré-compilado é o ajuste que mais reduz o tempo de abertura em processador antigo, e a coleta sem thread extra poupa memória. **Falta:** medir antes e depois num PC fraco real (ou máquina virtual com 4 GB e 2 núcleos), conferir listas grandes sem virtualização (Mais vendidos e Mensagens a clientes usam lista simples dentro de rolagem) e a memória após 1 hora de uso.
