# Collaudo - installazione nella macchina virtuale di test.
#
# Da eseguire NELLA VM, in PowerShell come amministratore, dalla cartella del pacchetto estratto:
#   powershell -ExecutionPolicy Bypass -File .\installa\Installa-VM.ps1 -Utente "COLLAUDO\tester"
#
# Cosa fa:
#   1. controlla i requisiti (.NET Framework 4.8, stampante PDF)
#   2. copia programmi, configurazione e script in C:\Collaudo (la documentazione no: l'agente non deve leggerla)
#   3. registra l'attività pianificata "Collaudo" nel desktop dell'utente di test
#   4. disattiva blocco schermo, screensaver e sospensione (UI Automation ha bisogno del desktop attivo)
#   5. facoltativo: installa Claude Code e memorizza le chiavi API dei modelli
param(
    [string]$Utente       = "$env:USERDOMAIN\$env:USERNAME",
    [string]$Destinazione = "C:\Collaudo",
    [switch]$InstallaClaudeCode,
    [switch]$ChiaviApi,
    [switch]$NonInterattivo
)
$ErrorActionPreference = "Stop"
$pacchetto = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path

function Passo($testo) { Write-Host "`n== $testo" -ForegroundColor Cyan }
function Ok($testo)    { Write-Host "   OK  $testo" -ForegroundColor Green }
function Avviso($testo){ Write-Host "   !!  $testo" -ForegroundColor Yellow }

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) { throw "Esegui questo script in PowerShell come amministratore." }

# ---------------------------------------------------------------- 1. requisiti
Passo "Requisiti"
$rel = (Get-ItemProperty "HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" -ErrorAction SilentlyContinue).Release
if ($rel -ge 528040) { Ok ".NET Framework 4.8 presente" } else { throw ".NET Framework 4.8 non trovato: installalo e riprova." }

if ((Get-Printer -Name "Microsoft Print to PDF" -ErrorAction SilentlyContinue)) { Ok "Stampante Microsoft Print to PDF presente" }
else { Avviso "Stampante 'Microsoft Print to PDF' assente: l'export PDF della demo non funzionerà. Attivala da 'Attiva/disattiva funzionalità di Windows'." }

if (Get-Command sqlcmd -ErrorAction SilentlyContinue) { Ok "sqlcmd presente (serve solo ai profili con database)" }
else { Avviso "sqlcmd non trovato: serve solo se un profilo usa un database SQL Server." }

# ---------------------------------------------------------------- 2. file
Passo "Copia dei file in $Destinazione"
New-Item -ItemType Directory -Force -Path $Destinazione | Out-Null
if ((Resolve-Path $Destinazione).Path.TrimEnd('\') -ne $pacchetto.TrimEnd('\')) {
    foreach ($cartella in @("bin", "config", "agente", "scripts")) {
        $src = Join-Path $pacchetto $cartella
        if (-not (Test-Path $src)) { throw "Cartella mancante nel pacchetto: $src (hai compilato con build.ps1?)" }
        Copy-Item $src $Destinazione -Recurse -Force
    }
}
foreach ($c in @("export", "report")) { New-Item -ItemType Directory -Force -Path (Join-Path $Destinazione $c) | Out-Null }
foreach ($exe in @("bin\mcp\Collaudo.Mcp.exe", "bin\runner\Collaudo.Runner.exe")) {
    if (Test-Path (Join-Path $Destinazione $exe)) { Ok $exe } else { throw "Manca ${exe}: il pacchetto non è completo." }
}
Get-ChildItem $Destinazione -Recurse -Include *.ps1 | Unblock-File
Ok "File copiati e sbloccati"

# ---------------------------------------------------------------- 3. attività pianificata
Passo "Attività pianificata 'Collaudo' per $Utente"
$azione = New-ScheduledTaskAction -Execute "powershell.exe" `
    -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$Destinazione\scripts\vm\avvia-sessione.ps1`" -Base `"$Destinazione`""
# Interactive = gira solo con l'utente connesso, nella sua sessione desktop.
$principale = New-ScheduledTaskPrincipal -UserId $Utente -LogonType Interactive -RunLevel Limited
$impostazioni = New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Hours 6) `
    -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskName "Collaudo" -Action $azione -Principal $principale -Settings $impostazioni -Force | Out-Null
Ok "Registrata (si avvia dall'host o con: Start-ScheduledTask -TaskName Collaudo)"

# ---------------------------------------------------------------- 4. desktop sempre attivo
Passo "Desktop sempre attivo"
foreach ($arg in @("monitor-timeout-ac 0", "monitor-timeout-dc 0", "standby-timeout-ac 0", "standby-timeout-dc 0", "hibernate-timeout-ac 0")) {
    & powercfg /change $arg.Split(" ")[0] $arg.Split(" ")[1] | Out-Null
}
$pers = "HKLM:\SOFTWARE\Policies\Microsoft\Windows\Personalization"
New-Item -Path $pers -Force | Out-Null
Set-ItemProperty -Path $pers -Name "NoLockScreen" -Value 1 -Type DWord
Ok "Sospensione e schermata di blocco disattivate"
if ($Utente -eq "$env:USERDOMAIN\$env:USERNAME") {
    Set-ItemProperty -Path "HKCU:\Control Panel\Desktop" -Name "ScreenSaveActive" -Value "0"
    Ok "Screensaver disattivato per $Utente"
} else {
    Avviso "Disattiva lo screensaver accedendo come $Utente (Impostazioni > Personalizzazione > Schermata di blocco)."
}

# ---------------------------------------------------------------- 5. modelli AI (facoltativo)
if ($InstallaClaudeCode) {
    Passo "Claude Code"
    if (Get-Command claude -ErrorAction SilentlyContinue) { Ok "Già installato" }
    else {
        Invoke-RestMethod https://claude.ai/install.ps1 | Invoke-Expression
        Ok "Installato. Esegui 'claude' una volta come $Utente per il login."
    }
}

if ($ChiaviApi -and -not $NonInterattivo) {
    Passo "Chiavi API (lascia vuoto per saltare)"
    if ($Utente -ne "$env:USERDOMAIN\$env:USERNAME") {
        Avviso "Le chiavi vengono salvate per l'utente corrente ($env:USERNAME). Se l'utente di test è un altro, esegui questo passo come $Utente."
    }
    foreach ($var in @("ANTHROPIC_API_KEY", "OPENAI_API_KEY", "GEMINI_API_KEY", "OPENROUTER_API_KEY")) {
        $sicura = Read-Host "   $var" -AsSecureString
        $chiave = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($sicura))
        if ($chiave) { [Environment]::SetEnvironmentVariable($var, $chiave, "User"); Ok "$var salvata" }
    }
}

# ---------------------------------------------------------------- fine
Passo "Fatto. Prossimi passi"
Write-Host @"
   1. Accedi alla VM come $Utente (console di Hyper-V, sessione di base).
   2. Prova a mano una sessione breve con l'app demo:
        powershell -ExecutionPolicy Bypass -File $Destinazione\scripts\vm\avvia-sessione.ps1 -Profilo demo -Missione 01-giro-completo -Persona frettoloso -Modello <il tuo modello>
      Il report finisce in $Destinazione\report\.
   3. Se funziona: chiudi tutto, resta connesso e dall'host crea il checkpoint "pulito"
      (installa\Crea-Checkpoint.ps1). Da lì in poi i test si lanciano dall'host.
"@
