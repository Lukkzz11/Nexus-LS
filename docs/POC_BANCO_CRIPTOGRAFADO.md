# Banco local criptografado: prova de conceito

Feita em 01/12/2026. **Não mexe no programa nem no banco da loja.** O teste está em `ferramentas/poc-banco-criptografado` (um programa à parte, fora da solução) e usa só bancos temporários que ele mesmo apaga.

Para repetir: `dotnet run -c Release --project ferramentas/poc-banco-criptografado`.

## O que foi testado e o resultado

Troca-se o SQLite comum pelo SQLCipher 4.5.2 (pacotes `SQLitePCLRaw.lib.e_sqlcipher` e `SQLitePCLRaw.provider.e_sqlcipher`), com a senha no texto de conexão (`Password=`). O Entity Framework continua igual.

| Teste | Resultado |
|---|---|
| Criar o esquema real do Nexus (todas as migrações) em banco criptografado | Funciona (3,4 s contra 0,7 s sem senha, só na criação) |
| Ler o arquivo no disco | Ilegível: o cabeçalho "SQLite format 3" some |
| Abrir com senha errada ou sem senha | Recusado ("file is not a database") |
| 200 mil linhas, 2.000 consultas por índice e uma soma | Inserir igual; consultas por índice 33 ms → 70 ms; soma da tabela inteira 26 ms → 224 ms; custo total cerca de +17% |
| Tamanho do arquivo | 29,4 MB → 30,2 MB (+3%) |
| Backup (API do SQLite) de criptografado para criptografado | Funciona |
| Backup de criptografado para arquivo comum | **Recusado.** O SQLCipher não deixa |
| Converter um banco existente (sem senha) em criptografado | Funciona em 0,8 s no esquema real (`sqlcipher_export`); o EF abre o resultado sem migração pendente |
| Trocar a senha (`PRAGMA rekey`) | Funciona; a antiga deixa de abrir |

Em volume real da loja (poucos milhares de linhas) a diferença de velocidade não aparece.

## O que muda se for ligado

1. **Todos os programas que abrem `nexus.db`** (Nexus, Gestão, BarTender, Móvel, Hub, e as ferramentas) precisam usar o SQLCipher e a mesma chave. O ponto comum é `CaminhoBanco.StringConexao`, então a mudança é concentrada.
2. **Pegadinha técnica:** o `Microsoft.Data.Sqlite` carrega o SQLite comum sozinho. É preciso inicializá-lo e só então trocar o provedor (isso está no programa de teste). Se alguém esquecer, o programa abre o banco criptografado como se fosse comum e dá erro.
3. **Backup:** o `BackupService` copia para um arquivo comum e depois pode proteger com senha. Com o banco criptografado a cópia teria de nascer criptografada (mesma chave) e depois ser tratada. O backup com senha de hoje é outro mecanismo e continuaria existindo, mas o fluxo precisa ser refeito e testado, inclusive restaurar.
4. **Ferramentas que leem o banco por fora** (importação do arquivo do ERP, o teste de captura, qualquer script) passam a precisar da chave.
5. **Instalador:** troca a biblioteca nativa (`e_sqlite3.dll` por `e_sqlcipher.dll`) em todos os programas. O SQLCipher da edição "community" é livre (licença BSD).

## Onde guardar a chave

Opções, da mais simples à mais forte:

| Opção | Como funciona | Protege contra | Não protege contra |
|---|---|---|---|
| **A. DPAPI do Windows (recomendada para começar)** | Gera uma chave aleatória no primeiro uso e a guarda cifrada pelo Windows do usuário (o programa já faz isso com outros segredos: `ProtetorDpapi`) | Copiar o arquivo `nexus.db` ou o backup para outro computador; roubo do disco desligado | Alguém logado como o mesmo usuário do Windows |
| B. Chave + senha do dono | A chave é cifrada com uma senha que o dono digita ao abrir | Também quem usa o computador logado | Esquecer a senha (perde os dados sem a cópia da chave) |
| C. Chave no Drive/papel | Cópia de reserva da chave | Perda do Windows ou do disco | Vazamento da cópia |

**Sem cópia da chave, o banco e os backups criptografados não abrem mais.** Por isso a chave precisa de uma cópia fora do computador (opção C) antes de ligar qualquer coisa. O backup do banco entre computadores só serve junto com a chave.

## Limites honestos

- Protege o **arquivo parado** (disco roubado, cópia, backup perdido). Não protege contra quem usa o programa já aberto, nem contra vírus rodando como o mesmo usuário.
- BitLocker (criptografia do disco inteiro) dá uma proteção parecida para o disco roubado, com muito menos risco e trabalho. Ligar o BitLocker já está na lista do plano (seção 4).
- O custo de implantar é médio/grande: todos os programas, o backup e a restauração, o instalador e a migração do banco que já existe, com testes e um ensaio de restaurar um backup antes de usar na loja.

## Recomendação

1. **Agora:** ligar o BitLocker e a senha do backup (já existe). Cobrem o risco mais comum (disco ou pen drive perdido) sem mexer no código.
2. **Só se houver exigência** (cliente, contrato, auditoria) ou mais de uma loja com dados sensíveis: implantar a opção A, em uma versão própria, com a cópia da chave guardada e um teste de restaurar. Estimativa: M/G.
3. Decisão de ligar fica com o Lucas.
