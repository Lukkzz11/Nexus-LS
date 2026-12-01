# Testes das regras do Firebase

Rodam as regras de `firebase/*.rules` num emulador local (nada vai para o Firebase real). São 25 casos: catálogo (`firestore.rules`), várias lojas (`firestore.lojas.rules`), nuvem operacional (`firestore.operacional.rules`) e fotos (`storage.rules`). Cada teste troca os e-mails de exemplo das regras por e-mails de teste.

## Uma vez só
1. Instalar o JDK 21: `winget install EclipseAdoptium.Temurin.21.JDK`.
2. Na pasta `tests/regras-firebase`: `npm install`.

## Rodar
```powershell
cd tests\regras-firebase
$env:PATH = "C:\Program Files\Eclipse Adoptium\jdk-21.0.13.10002-hotspot\bin;$env:PATH"
$env:JAVA_TOOL_OPTIONS = "-Djdk.net.unixdomain.tmpdir=C:\nxtmp"   # só se aparecer "Invalid argument: connect"
npm test
```
(Crie a pasta `C:\nxtmp` antes. O nome da pasta do JDK muda com a versão. O erro "Invalid argument: connect" acontece no Windows quando o caminho temporário do usuário tem espaço.)

Passou em 01/12/2026: 25 de 25. Os avisos `PERMISSION_DENIED` no meio da saída são as recusas que os testes esperam.
