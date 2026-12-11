# Collaudo - crea la macchina virtuale Hyper-V di test da un'immagine ISO di Windows.
#
# Sull'HOST, in PowerShell come amministratore:
#   .\Nuova-VM.ps1 -Iso "D:\ISO\Win11_IT_x64.iso"
#
# Poi installa Windows nella VM (si apre la console), crea l'utente di test e prosegui con
# installa\Installa-Host.ps1 -InstallaNellaVM.
param(
    [Parameter(Mandatory)] [string]$Iso,
    [string]$Nome      = "Collaudo",
    [int]$MemoriaGB    = 8,
    [int]$DiscoGB      = 80,
    [int]$Processori   = 4,
    [string]$Switch    = "Default Switch",
    [string]$Cartella  = ""
)
$ErrorActionPreference = "Stop"
if (-not (Test-Path $Iso)) { throw "ISO non trovata: $Iso" }
if (Get-VM -Name $Nome -ErrorAction SilentlyContinue) { throw "Esiste già una VM chiamata '$Nome'." }
if (-not $Cartella) { $Cartella = (Get-VMHost).VirtualHardDiskPath }

$vhd = Join-Path $Cartella "$Nome.vhdx"
New-VM -Name $Nome -Generation 2 -MemoryStartupBytes ([int64]$MemoriaGB * 1GB) `
    -NewVHDPath $vhd -NewVHDSizeBytes ([int64]$DiscoGB * 1GB) -SwitchName $Switch | Out-Null

Set-VMProcessor -VMName $Nome -Count $Processori
Set-VMMemory -VMName $Nome -DynamicMemoryEnabled $false
# Checkpoint "Standard": salvano anche la memoria, così il ripristino riparte con il desktop già aperto.
Set-VM -Name $Nome -CheckpointType Standard -AutomaticCheckpointsEnabled $false
Enable-VMIntegrationService -VMName $Nome -Name "Guest Service Interface"

# Windows 11 richiede TPM e avvio protetto.
Set-VMKeyProtector -VMName $Nome -NewLocalKeyProtector
Enable-VMTPM -VMName $Nome

$dvd = Add-VMDvdDrive -VMName $Nome -Path $Iso -Passthru
Set-VMFirmware -VMName $Nome -FirstBootDevice $dvd

Write-Host "VM '$Nome' creata. Avvio della console per l'installazione di Windows..." -ForegroundColor Green
Start-VM -Name $Nome
Start-Process vmconnect.exe -ArgumentList "localhost", $Nome
