# Collaudo - installazione sull'host Windows (il PC con Hyper-V).
#
# Da eseguire sull'HOST, in PowerShell come amministratore, dalla cartella del pacchetto estratto:
#   powershell -ExecutionPolicy Bypass -File .\installa\Installa-Host.ps1 -VMName Collaudo
#
# Cosa fa:
#   1. controlla Hyper-V e la VM
#   2. salva le impostazioni dell'host (collaudo-host.json)
#   3. crea i collegamenti "Collaudo" sul desktop e nel menu Start (si aprono come amministratore)
#   4. con -InstallaNellaVM: copia il pacchetto nella VM ed esegue lì Installa-VM.ps1
param(
    [string]$VMName       = "Collaudo",
    [string]$Checkpoint   = "pulito",
    [string]$Destinazione = "",
    [string]$BaseVM       = "C:\Collaudo",
    [switch]$InstallaNellaVM,
    [string]$UtenteVM     = ""
)
$ErrorActionPreference = "Stop"
$kit = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
if (-not $Destinazione) { $Destinazione = Join-Path $kit "report" }

function Passo($testo) { Write-Host "`n== $testo" -ForegroundColor Cyan }
function Ok($testo)    { Write-Host "   OK  $testo" -ForegroundColor Green }
function Avviso($testo){ Write-Host "   !!  $testo" -ForegroundColor Yellow }

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) { throw "Esegui questo script in PowerShell come amministratore." }

# ---------------------------------------------------------------- 1. Hyper-V
Passo "Hyper-V"
if (-not (Get-Command Get-VM -ErrorAction SilentlyContinue)) {
    throw "Il modulo Hyper-V non è disponibile. Attiva Hyper-V (Windows Pro/Enterprise) e riavvia."
}
Ok "Modulo Hyper-V presente"
$vm = Get-VM -Name $VMName -ErrorAction SilentlyContinue
if ($vm) {
    Ok "VM '$VMName' trovata (stato: $($vm.State))"
    if ($vm.CheckpointType -ne "Standard") {
        Set-VM -Name $VMName -CheckpointType Standard
        Ok "Checkpoint impostati su 'Standard' (salvano anche il desktop aperto)"
    }
    if (Get-VMSnapshot -VMName $VMName -Name $Checkpoint -ErrorAction SilentlyContinue) { Ok "Checkpoint '$Checkpoint' presente" }
    else { Avviso "Checkpoint '$Checkpoint' non ancora creato: lo crei a fine preparazione con installa\Crea-Checkpoint.ps1." }
} else {
    Avviso "VM '$VMName' non trovata. Creala con installa\Nuova-VM.ps1 oppure indica il nome giusto con -VMName."
}

# ---------------------------------------------------------------- 2. impostazioni
Passo "Impostazioni"
@{ VMName = $VMName; Checkpoint = $Checkpoint; Destinazione = $Destinazione; BaseVM = $BaseVM } |
    ConvertTo-Json | Set-Content -Path (Join-Path $kit "collaudo-host.json") -Encoding UTF8
New-Item -ItemType Directory -Force -Path $Destinazione | Out-Null
Get-ChildItem $kit -Recurse -Include *.ps1 | Unblock-File
Ok "collaudo-host.json scritto - report in $Destinazione"

# ---------------------------------------------------------------- 3. collegamenti
Passo "Collegamenti"
$gui = Join-Path $kit "scripts\host\avvia-test-gui.ps1"
$shell = New-Object -ComObject WScript.Shell
$posizioni = @([Environment]::GetFolderPath("Desktop"), [Environment]::GetFolderPath("Programs"))
foreach ($cartella in $posizioni) {
    $lnk = Join-Path $cartella "Collaudo.lnk"
    $s = $shell.CreateShortcut($lnk)
    $s.TargetPath = "powershell.exe"
    $s.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$gui`""
    $s.WorkingDirectory = $kit
    $s.Description = "Collaudo - test dei gestionali con AI"
    $s.IconLocation = "powershell.exe,0"
    $s.Save()
    # Imposta "Esegui come amministratore" (bit 0x20 del byte 0x15 del file .lnk): serve per Hyper-V.
    $bytes = [IO.File]::ReadAllBytes($lnk)
    $bytes[0x15] = $bytes[0x15] -bor 0x20
    [IO.File]::WriteAllBytes($lnk, $bytes)
    Ok $lnk
}

# ---------------------------------------------------------------- 4. installazione nella VM (facoltativa)
if ($InstallaNellaVM) {
    Passo "Installazione nella VM '$VMName'"
    if (-not $vm) { throw "VM '$VMName' non trovata." }
    if ($vm.State -ne "Running") { Start-VM -Name $VMName; Start-Sleep -Seconds 20 }
    $cred = Get-Credential -Message "Amministratore della VM $VMName (di solito l'utente di test)"
    $s = New-PSSession -VMName $VMName -Credential $cred
    try {
        $tmp = "C:\Collaudo-setup"
        Invoke-Command -Session $s -ArgumentList $tmp -ScriptBlock { param($t) if (Test-Path $t) { Remove-Item $t -Recurse -Force }; New-Item -ItemType Directory -Path $t | Out-Null }
        foreach ($cartella in @("bin", "config", "agente", "scripts", "installa")) {
            Copy-Item -ToSession $s -Path (Join-Path $kit $cartella) -Destination $tmp -Recurse -Force
        }
        Ok "Pacchetto copiato in $tmp"
        $utente = if ($UtenteVM) { $UtenteVM } else { $cred.UserName }
        Invoke-Command -Session $s -ArgumentList $tmp, $utente, $BaseVM -ScriptBlock {
            param($t, $u, $b)
            & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $t "installa\Installa-VM.ps1") -Utente $u -Destinazione $b -NonInterattivo
        }
    } finally { Remove-PSSession $s }
}

Passo "Fatto"
Write-Host "   Apri 'Collaudo' dal desktop per lanciare i test. Guida: docs\guida-rapida.md"
