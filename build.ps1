# Collaudo - compila, esegue i test e crea il pacchetto di rilascio.
#
#   .\build.ps1                 # compila in Release, esegue i test, crea dist\Collaudo-<versione>.zip
#   .\build.ps1 -SaltaTest      # senza test
#
# Requisiti: Windows, .NET SDK 8 o successivo (scarica i pacchetti NuGet alla prima compilazione).
param(
    [string]$Configurazione = "Release",
    [switch]$SaltaTest
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot

[xml]$props = Get-Content (Join-Path $root "Directory.Build.props")
$versione = ($props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
Write-Host "Collaudo $versione - build $Configurazione" -ForegroundColor Cyan

dotnet build (Join-Path $root "Collaudo.sln") -c $Configurazione
if ($LASTEXITCODE -ne 0) { throw "Compilazione fallita." }

if (-not $SaltaTest) {
    dotnet test (Join-Path $root "tests\Collaudo.Tests\Collaudo.Tests.csproj") -c $Configurazione --no-build
    if ($LASTEXITCODE -ne 0) { throw "Test falliti." }
}

# ---------------------------------------------------------------- pacchetto
$nome = "Collaudo-$versione"
$distRoot = Join-Path $root "dist"
$dist = Join-Path $distRoot $nome
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory -Force -Path $dist | Out-Null

$binari = @{
    "mcp"    = "src\Collaudo.Mcp\bin\$Configurazione\net48"
    "runner" = "src\Collaudo.Runner\bin\$Configurazione\net48"
    "demo"   = "src\DemoGestionale\bin\$Configurazione\net48"
}
foreach ($k in $binari.Keys) {
    $dest = Join-Path $dist "bin\$k"
    New-Item -ItemType Directory -Force -Path $dest | Out-Null
    Copy-Item (Join-Path $root "$($binari[$k])\*") $dest -Recurse -Force -Exclude "*.pdb"
}

foreach ($cartella in @("config", "agente", "scripts", "installa", "docs")) {
    Copy-Item (Join-Path $root $cartella) $dist -Recurse -Force
}
foreach ($file in @("README.md", "LICENSE", "CHANGELOG.md")) {
    Copy-Item (Join-Path $root $file) $dist -Force
}

$zip = Join-Path $distRoot "$nome.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $dist -DestinationPath $zip
Write-Host "Pacchetto pronto: $zip" -ForegroundColor Green
