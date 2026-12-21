# Gera o pacote do editor/catálogo em JSX e o coloca dentro do programa.
# Rode sempre que mexer em web\catalogo\src, antes de compilar o NexusLS.App:  .\web\construir.ps1
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$web = Join-Path $PSScriptRoot 'catalogo'
$zip = Join-Path $raiz 'src\NexusLS.App\Web\catalogo.zip'

Push-Location $web
try {
    # Avisos do npm/vite saem no stderr: com 'Stop' o PowerShell 5 os trata como erro e derruba a publicação.
    # Quem decide se falhou é o código de saída.
    $antes = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        if (-not (Test-Path 'node_modules')) { npm ci 2>&1 | Out-Host; if ($LASTEXITCODE -ne 0) { throw 'npm ci falhou' } }
        npm run build 2>&1 | Out-Host
        if ($LASTEXITCODE -ne 0) { throw 'npm run build falhou' }
    } finally { $ErrorActionPreference = $antes }
} finally { Pop-Location }

New-Item -ItemType Directory -Force (Split-Path $zip) | Out-Null
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path (Join-Path $web 'dist\*') -DestinationPath $zip
Write-Host "Pacote gerado: $zip"
