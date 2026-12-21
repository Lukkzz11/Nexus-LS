<#
.SYNOPSIS
  Compila TODO o Nexus (PDV, Atualizador, Etiquetas, Nexus Móvel) + o instalador Nexus-Setup.exe e publica tudo num release.
  (O License Manager não entra: ele é só do dono.)

.EXAMPLE
  .\publicar-tudo.ps1 -Versao 1.2.4 -Notas "- Instalador Nexus-Setup.exe"
  .\publicar-tudo.ps1 -Versao 1.2.4 -Notas "teste" -SoGerar     # monta tudo, não envia nada
#>
param(
    [Parameter(Mandatory = $true)][string]$Versao,
    [Parameter(Mandatory = $true)][string]$Notas,
    [string]$Repositorio = "Lukkzz11/Nexus-LS---Update",
    [switch]$SoGerar
)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$Versao = $Versao.Trim().TrimStart("v", "V")
if ($Versao -notmatch '^\d+\.\d+\.\d+$') { throw "Versão inválida: $Versao" }
# O catalogo.zip é refeito a cada build do editor (muda só a data dentro do zip): não conta como alteração.
git checkout -q -- src/NexusLS.App/Web/catalogo.zip 2>$null
$sujos = @(git status --porcelain | Where-Object { $_ -notmatch 'src/NexusLS.App/Web/catalogo\.zip' })
if ($sujos.Count -gt 0) { throw "Há alterações sem commit. Commite antes (a versão precisa corresponder ao código).`n$($sujos -join "`n")" }

& (Join-Path $PSScriptRoot "web\construir.ps1")
if ($LASTEXITCODE -ne 0) { throw "Falha ao gerar o editor do catálogo." }

$saida = Join-Path $PSScriptRoot "publicar_release"
if (Test-Path $saida) { Remove-Item $saida -Recurse -Force }
New-Item -ItemType Directory $saida | Out-Null

# Alinhavo (Moldes e costura 3D): compila o app Rust e gera src\NexusLS.Setup\Pacotes\Alinhavo.zip,
# que o Nexus-Setup.exe embute (tambem vai como asset da release: Alinhavo.zip, .sha256 e alinhavo-versao.txt; o outro PC nao precisa de Rust).
& (Join-Path $PSScriptRoot "publicar-alinhavo.ps1")
if (-not $?) { throw "Falha ao gerar o pacote do Alinhavo." }
if (-not (Test-Path (Join-Path $PSScriptRoot "src\NexusLS.Setup\Pacotes\Alinhavo.zip"))) { throw "Pacote do Alinhavo nao foi gerado." }

# projeto, nome do exe final
$projetos = @(
    @{ P = "src/NexusLS.App";        Exe = "NexusLS.exe" },
    @{ P = "src/NexusLS.Atualizador"; Exe = "atualizador.exe" },
    @{ P = "src/NexusLS.BarTender";  Exe = "NexusBarTender.exe" },
    @{ P = "src/NexusLS.Catalogo";   Exe = "NexusLojaOnline.exe" },
    @{ P = "src/NexusLS.Setup";      Exe = "Nexus-Setup.exe" },
    @{ P = "src/NexusLS.Movel";      Exe = "NexusMovel.exe" }
)
foreach ($p in $projetos) {
    Write-Host "==> $($p.Exe) $Versao" -ForegroundColor Cyan
    $tmp = Join-Path $saida ("_" + [IO.Path]::GetFileNameWithoutExtension($p.Exe))
    dotnet publish $p.P -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:Version=$Versao -p:InformationalVersion=$Versao -o $tmp -v q --nologo
    if ($LASTEXITCODE -ne 0) { throw "Falha ao gerar $($p.Exe)" }
    $exe = Join-Path $tmp $p.Exe
    if (-not (Test-Path $exe)) { throw "$($p.Exe) não foi gerado." }
    Move-Item $exe (Join-Path $saida $p.Exe)
    Remove-Item $tmp -Recurse -Force
    $hash = (Get-FileHash (Join-Path $saida $p.Exe) -Algorithm SHA256).Hash.ToLower()
    [IO.File]::WriteAllText((Join-Path $saida ($p.Exe + ".sha256")), "$hash  $($p.Exe)`n", (New-Object Text.UTF8Encoding($false)))
}
# Alinhavo na release (alem de embutido no Setup): o Hub instala/atualiza direto da nuvem por estes 3 arquivos.
$extrasAlinhavo = @("Alinhavo.zip", "Alinhavo.zip.sha256", "alinhavo-versao.txt")
Copy-Item (Join-Path $PSScriptRoot "publicar\Alinhavo.zip") (Join-Path $saida "Alinhavo.zip")
$hashAl = (Get-FileHash (Join-Path $saida "Alinhavo.zip") -Algorithm SHA256).Hash.ToLower()
[IO.File]::WriteAllText((Join-Path $saida "Alinhavo.zip.sha256"), "$hashAl  Alinhavo.zip`n", (New-Object Text.UTF8Encoding($false)))
$versaoAl = (Get-Content (Join-Path $PSScriptRoot "publicar\Alinhavo\versao.txt") -Raw).Trim()
[IO.File]::WriteAllText((Join-Path $saida "alinhavo-versao.txt"), "$versaoAl`n", (New-Object Text.UTF8Encoding($false)))

# Catalogo de apps (pagina "Mais apps" do Hub): a lista e os zips citados nela vao em TODA release.
$catalogo = Get-Content (Join-Path $PSScriptRoot "catalogo\apps.json") -Raw -Encoding UTF8 | ConvertFrom-Json
$extrasCatalogo = @("catalogo-apps.json") + @($catalogo.apps | Where-Object { $_.pacote } | ForEach-Object { $_.pacote })
Copy-Item (Join-Path $PSScriptRoot "catalogo\apps.json") (Join-Path $saida "catalogo-apps.json")
foreach ($nome in $extrasCatalogo) {
    if ($nome -ne "catalogo-apps.json") {
        $origem = Join-Path $PSScriptRoot "catalogo\pacotes\$nome"
        if (-not (Test-Path $origem)) {
            # Os pacotes não vão para o git: numa worktree, usa os da pasta principal do repositório.
            $principal = Split-Path -Parent (git rev-parse --path-format=absolute --git-common-dir)
            $alternativo = Join-Path $principal "catalogo\pacotes\$nome"
            if (Test-Path $alternativo) { $origem = $alternativo }
        }
        if (-not (Test-Path $origem)) { throw "Pacote do catalogo nao encontrado: $origem" }
        Copy-Item $origem (Join-Path $saida $nome)
    }
    $hashCat = (Get-FileHash (Join-Path $saida $nome) -Algorithm SHA256).Hash.ToLower()
    [IO.File]::WriteAllText((Join-Path $saida "$nome.sha256"), "$hashCat  $nome`n", (New-Object Text.UTF8Encoding($false)))
}

# Nexus Mobile (app Android): gera o NexusMobile.apk assinado com a chave fixa (a mesma de sempre, senao o celular recusa a atualizacao).
# A chave e a senha ficam FORA do repositorio, em %LOCALAPPDATA%\NexusLS\chaves. Sem SDK ou sem chave, a release sai sem o APK (aviso).
$extrasMobile = @()
$chaveMobile = Join-Path $env:LOCALAPPDATA "NexusLS\chaves\nexus-mobile.keystore"
$senhaMobile = Join-Path $env:LOCALAPPDATA "NexusLS\chaves\nexus-mobile.senha.txt"
$sdkMobile = if ($env:ANDROID_HOME) { $env:ANDROID_HOME } else { "C:\androidsdk" }
$jdkMobile = Get-ChildItem "C:\Program Files\Eclipse Adoptium" -Directory -Filter "jdk-21*" -ErrorAction SilentlyContinue | Select-Object -First 1
if ((Test-Path $chaveMobile) -and (Test-Path $senhaMobile) -and (Test-Path $sdkMobile) -and $jdkMobile) {
    Write-Host "==> NexusMobile.apk $Versao" -ForegroundColor Cyan
    $pv = $Versao.Split(".")
    $codigo = [int]$pv[0] * 1000000 + [int]$pv[1] * 1000 + [int]$pv[2]
    $env:NEXUS_MOBILE_SENHA = (Get-Content $senhaMobile -Raw).Trim()
    $tmpApk = Join-Path $saida "_mobile"
    dotnet build src/NexusLS.Android -c Release -f net10.0-android "-p:AndroidSdkDirectory=$sdkMobile" "-p:JavaSdkDirectory=$($jdkMobile.FullName)" `
        -p:AndroidPackageFormat=apk "-p:ApplicationDisplayVersion=$Versao" "-p:ApplicationVersion=$codigo" `
        -p:AndroidKeyStore=true "-p:AndroidSigningKeyStore=$chaveMobile" -p:AndroidSigningKeyAlias=nexusmobile `
        "-p:AndroidSigningKeyPass=env:NEXUS_MOBILE_SENHA" "-p:AndroidSigningStorePass=env:NEXUS_MOBILE_SENHA" `
        -o $tmpApk -v q --nologo
    $env:NEXUS_MOBILE_SENHA = $null
    if ($LASTEXITCODE -ne 0) { throw "Falha ao gerar o NexusMobile.apk" }
    $apk = Get-ChildItem $tmpApk -Filter "*-Signed.apk" | Select-Object -First 1
    if (-not $apk) { throw "NexusMobile.apk nao foi gerado." }
    Move-Item $apk.FullName (Join-Path $saida "NexusMobile.apk")
    Remove-Item $tmpApk -Recurse -Force
    $hashApk = (Get-FileHash (Join-Path $saida "NexusMobile.apk") -Algorithm SHA256).Hash.ToLower()
    [IO.File]::WriteAllText((Join-Path $saida "NexusMobile.apk.sha256"), "$hashApk  NexusMobile.apk`n", (New-Object Text.UTF8Encoding($false)))
    $extrasMobile = @("NexusMobile.apk", "NexusMobile.apk.sha256")
} else {
    Write-Warning "Sem Android SDK/JDK ou sem a chave do Nexus Mobile: a release sai SEM o NexusMobile.apk."
}

$arquivoNotas = Join-Path $saida "notas.md"
[IO.File]::WriteAllText($arquivoNotas, $Notas.Trim() + "`n", (New-Object Text.UTF8Encoding($false)))
Get-ChildItem $saida | ForEach-Object { "{0,-34} {1,8:N1} MB" -f $_.Name, ($_.Length / 1MB) }
if ($SoGerar) { Write-Host "Pronto (modo -SoGerar): nada foi enviado. Arquivos em $saida"; exit 0 }

$arquivos = $projetos | ForEach-Object { Join-Path $saida $_.Exe; Join-Path $saida ($_.Exe + ".sha256") }
$arquivos += $extrasMobile | ForEach-Object { Join-Path $saida $_ }
$arquivos += $extrasAlinhavo | ForEach-Object { Join-Path $saida $_ }
$arquivos += $extrasCatalogo | ForEach-Object { Join-Path $saida $_; Join-Path $saida "$_.sha256" }
gh release create "v$Versao" @arquivos --repo $Repositorio --title "Nexus $Versao" --notes-file $arquivoNotas
if ($LASTEXITCODE -ne 0) { throw "O envio ao GitHub falhou." }
git tag -a "v$Versao" -m "Nexus $Versao" 2>$null
Write-Host "Publicado: v$Versao (inclui Nexus-Setup.exe)" -ForegroundColor Green
