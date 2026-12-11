# Collaudo - crea (o ricrea) il checkpoint "pulito" da cui ripartono tutti i test.
#
# Sull'HOST, in PowerShell come amministratore, con la VM ACCESA e l'utente di test connesso al desktop,
# senza app aperte:
#   .\Crea-Checkpoint.ps1
param(
    [string]$VMName     = "",
    [string]$Checkpoint = ""
)
$ErrorActionPreference = "Stop"
$kit = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$impPath = Join-Path $kit "collaudo-host.json"
$imp = if (Test-Path $impPath) { Get-Content $impPath -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
if (-not $VMName)     { $VMName     = if ($imp.VMName)     { $imp.VMName }     else { "Collaudo" } }
if (-not $Checkpoint) { $Checkpoint = if ($imp.Checkpoint) { $imp.Checkpoint } else { "pulito" } }

$vm = Get-VM -Name $VMName
if ($vm.State -ne "Running") { throw "Accendi la VM e accedi con l'utente di test prima di creare il checkpoint." }
if ($vm.CheckpointType -ne "Standard") { Set-VM -Name $VMName -CheckpointType Standard }

$vecchio = Get-VMSnapshot -VMName $VMName -Name $Checkpoint -ErrorAction SilentlyContinue
if ($vecchio) {
    Write-Host "Sostituisco il checkpoint '$Checkpoint' esistente."
    $vecchio | Remove-VMSnapshot
}
Checkpoint-VM -Name $VMName -SnapshotName $Checkpoint
Write-Host "Checkpoint '$Checkpoint' creato. Ogni test ripartirà da qui." -ForegroundColor Green
