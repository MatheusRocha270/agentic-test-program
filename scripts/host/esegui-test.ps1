# Collaudo - esegue una sessione di test dall'host Windows.
# Da lanciare in PowerShell come amministratore (serve Hyper-V). Di solito lo avvia la finestra Collaudo.
#
#   1. ripristina la VM dal checkpoint pulito
#   2. copia nella VM configurazione, istruzioni e script dell'host (i programmi in bin restano quelli del checkpoint)
#   3. avvia la sessione nel desktop dell'utente di test
#   4. aspetta la fine e copia il report sull'host
#
# Esempi:
#   .\esegui-test.ps1 -Profilo demo -Missione 01-giro-completo -Persona frettoloso
#   .\esegui-test.ps1 -Profilo demo -Missione 03-salvataggio-ed-export -Persona scrupoloso -Modello ollama-qwen -Screenshot locale
param(
    [Parameter(Mandatory)] [string]$Profilo,
    [Parameter(Mandatory)] [string]$Missione,
    [string]$Persona       = "",   # vuoto = quella del profilo
    [string]$Modello       = "",   # vuoto = quello del profilo
    [string]$Screenshot    = "",   # invia | locale; vuoto = come da profilo
    [int]$MaxTurni         = 0,    # 0 = quello della persona
    [pscredential]$Credential,
    [string]$VMName        = "",
    [string]$Checkpoint    = "",
    [string]$Destinazione  = "",
    [switch]$SenzaRipristino,      # non ripristina il checkpoint (prove rapide)
    [int]$TimeoutMinuti    = 240,
    [string]$Kit           = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
)
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "..\comune.ps1")
if ($Screenshot -and $Screenshot -notin @("invia", "locale")) { throw "-Screenshot deve essere invia o locale." }

# Impostazioni dell'host (scritte da Installa-Host.ps1), con valori predefiniti.
$impostazioniPath = Join-Path $Kit "collaudo-host.json"
$imp = if (Test-Path $impostazioniPath) { Read-Json $impostazioniPath } else { [pscustomobject]@{} }
if (-not $VMName)       { $VMName       = if ($imp.VMName)       { $imp.VMName }       else { "Collaudo" } }
if (-not $Checkpoint)   { $Checkpoint   = if ($imp.Checkpoint)   { $imp.Checkpoint }   else { "pulito" } }
if (-not $Destinazione) { $Destinazione = if ($imp.Destinazione) { $imp.Destinazione } else { Join-Path $Kit "report" } }
$baseVM = if ($imp.BaseVM) { $imp.BaseVM } else { "C:\Collaudo" }

if (-not $Credential) { $Credential = Get-Credential -Message "Utente di test della VM $VMName" }
if (-not $Credential) { throw "Credenziali della VM non fornite." }

if (-not $SenzaRipristino) {
    Write-Host "Ripristino del checkpoint '$Checkpoint' su $VMName..."
    Restore-VMCheckpoint -VMName $VMName -Name $Checkpoint -Confirm:$false
}
if ((Get-VM -Name $VMName).State -ne "Running") { Start-VM -Name $VMName }

# Attende che PowerShell Direct risponda.
$session = $null
$deadline = (Get-Date).AddMinutes(5)
while (-not $session -and (Get-Date) -lt $deadline) {
    Start-Sleep -Seconds 5
    try { $session = New-PSSession -VMName $VMName -Credential $Credential -ErrorAction Stop } catch { }
}
if (-not $session) { throw "La VM non risponde a PowerShell Direct (credenziali giuste? VM accesa?)." }

try {
    # Configurazione: quella dell'host vince. Si uniscono le cartelle, così i file presenti solo
    # nella VM (es. backup del database) restano dove sono.
    Write-Host "Copio la configurazione nella VM..."
    foreach ($cartella in @("config", "agente", "scripts")) {
        Copy-Item -ToSession $session -Path (Join-Path $Kit $cartella) -Destination $baseVM -Recurse -Force
    }

    $json = @{
        profilo = $Profilo; missione = $Missione; persona = $Persona; modello = $Modello
        screenshot = $Screenshot; maxTurni = $MaxTurni
    } | ConvertTo-Json

    Invoke-Command -Session $session -ArgumentList $json, $baseVM -ScriptBlock {
        param($j, $base)
        [IO.File]::WriteAllText((Join-Path $base "sessione-corrente.json"), $j)
        Remove-Item (Join-Path $base "report\FATTO.txt") -ErrorAction SilentlyContinue
        w32tm /resync /nowait | Out-Null   # l'orologio può essere indietro dopo il ripristino
        Start-ScheduledTask -TaskName "Collaudo"
    }

    $descr = "profilo $Profilo, missione $Missione"
    if ($Persona) { $descr += ", persona $Persona" }
    if ($Modello) { $descr += ", modello $Modello" }
    Write-Host "Sessione avviata ($descr). Attendo la fine (max $TimeoutMinuti minuti)..."

    $fatto = $null
    $inizio = Get-Date
    $deadline = $inizio.AddMinutes($TimeoutMinuti)
    while (-not $fatto -and (Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 30
        $fatto = Invoke-Command -Session $session -ArgumentList $baseVM -ScriptBlock {
            param($base)
            $f = Join-Path $base "report\FATTO.txt"
            if (Test-Path $f) { (Get-Content $f -Raw).Trim() }
        }
        Write-Host ("  ... {0:N0} minuti" -f ((Get-Date) - $inizio).TotalMinutes)
    }

    New-Item -ItemType Directory -Force -Path $Destinazione | Out-Null
    if ($fatto) {
        Copy-Item -FromSession $session -Path (Join-Path $baseVM "report\$fatto") -Destination $Destinazione -Recurse -Force
        $dir = Join-Path $Destinazione $fatto
        Write-Host "Fatto. Report in $dir" -ForegroundColor Green
        if (Test-Path "$dir\report.md") { Invoke-Item "$dir\report.md" } else { Invoke-Item $dir }
    }
    else {
        Write-Warning "Timeout: copio comunque tutto quello che c'è nella cartella report della VM."
        Copy-Item -FromSession $session -Path (Join-Path $baseVM "report\*") -Destination $Destinazione -Recurse -Force
    }
}
finally {
    Remove-PSSession $session
}
