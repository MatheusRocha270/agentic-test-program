# Collaudo - esegue una sessione di test dentro la VM.
#
# Deve girare nella sessione desktop interattiva dell'utente di test: la avvia l'attività pianificata
# "Collaudo" registrata da Installa-VM.ps1. UI Automation non funziona da una sessione remota senza desktop.
#
# Una sessione è la combinazione di quattro scelte (file in C:\Collaudo\config):
#   profilo   profili\<nome>.json   quale app, cartella di export, database, preparazione
#   missione  missioni\<nome>.md    cosa testare
#   persona   persone\<nome>.md     come testare (scrupoloso, consulente UX, frettoloso...)
#   modello   modelli\<nome>.json   quale AI (Claude Code, OpenAI, Gemini, Qwen locale...)
# Le sceglie l'host scrivendo sessione-corrente.json, oppure le passi come parametri per una prova a mano:
#   .\avvia-sessione.ps1 -Profilo demo -Missione 01-giro-completo -Persona frettoloso -Modello ollama-qwen
param(
    [string]$Profilo    = "",
    [string]$Missione   = "",
    [string]$Persona    = "",
    [string]$Modello    = "",
    [string]$Screenshot = "",   # invia | locale
    [int]$MaxTurni      = 0,    # 0 = quello della persona
    [string]$Base       = "C:\Collaudo"
)
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "..\comune.ps1")
if ($Screenshot -and $Screenshot -notin @("invia", "locale")) { throw "-Screenshot deve essere invia o locale." }

# Testo UTF-8 senza BOM verso i programmi esterni (accenti nei prompt).
$utf8 = New-Object System.Text.UTF8Encoding($false)
$OutputEncoding = $utf8
[Console]::OutputEncoding = $utf8

$config    = Join-Path $Base "config"
$reportDir = Join-Path $Base "report"

# ---------------------------------------------------------------- scelte della sessione
$corrente = Join-Path $Base "sessione-corrente.json"
if (Test-Path $corrente) {
    $s = Read-Json $corrente
    if (-not $Profilo)  { $Profilo  = $s.profilo }
    if (-not $Missione) { $Missione = $s.missione }
    if (-not $Persona)  { $Persona  = $s.persona }
    if (-not $Modello)  { $Modello  = $s.modello }
    if (-not $Screenshot -and $s.screenshot -in @("invia", "locale")) { $Screenshot = $s.screenshot }
    if (-not $MaxTurni -and ($s.maxTurni -as [int])) { $MaxTurni = [int]$s.maxTurni }
}
if (-not $Profilo -or -not $Missione) { throw "Servono almeno un profilo e una missione." }

$profiloPath = Resolve-Config $config $Profilo "profili" ".json"
if (-not (Test-Path $profiloPath)) { throw "Profilo non trovato: $profiloPath" }
$p = Read-Json $profiloPath

if (-not $Persona) { $Persona = if ($p.Persona) { $p.Persona } else { "scrupoloso" } }
if (-not $Modello) { $Modello = if ($p.Modello) { $p.Modello } else { "claude-code" } }

$missionePath = Resolve-Config $config $Missione "missioni" ".md"
$personaPath  = Resolve-Config $config $Persona  "persone"  ".md"
$modelloPath  = Resolve-Config $config $Modello  "modelli"  ".json"
foreach ($f in @($missionePath, $personaPath, $modelloPath)) { if (-not (Test-Path $f)) { throw "File non trovato: $f" } }

$pers = Read-Persona $personaPath
$m = Read-Json $modelloPath
$usaClaudeCode = $m.Tipo -eq "claude-code"

if (-not $MaxTurni) { $MaxTurni = if ($pers.MaxTurni) { $pers.MaxTurni } else { 300 } }

# Screenshot: scelta esplicita > profilo > "invia". Il modello li riceve solo se sa leggere immagini.
if (-not $Screenshot) { $Screenshot = if ($p.Screenshot -eq "locale") { "locale" } else { "invia" } }
$inviaImmagini = ($Screenshot -eq "invia") -and [bool]$m.Immagini

# ---------------------------------------------------------------- cartella della sessione
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$nomeSessione = "$stamp-" + (ConvertTo-NomeCartella ([IO.Path]::GetFileNameWithoutExtension($profiloPath))) + "-" + $pers.Id
$out = Join-Path $reportDir $nomeSessione
New-Item -ItemType Directory -Force -Path (Join-Path $out "screens") | Out-Null
Remove-Item (Join-Path $reportDir "FATTO.txt") -ErrorAction SilentlyContinue

try {
    # 1. Cartella di export pulita, con gli eventuali file di partenza.
    if ($p.ExportDir) {
        if (Test-Path $p.ExportDir) { Get-ChildItem $p.ExportDir -Force | Remove-Item -Recurse -Force }
        New-Item -ItemType Directory -Force -Path $p.ExportDir | Out-Null
        if ($p.FileIniziali -and (Test-Path $p.FileIniziali)) {
            Get-ChildItem $p.FileIniziali -Force | Where-Object { $_.Name -ne ".gitkeep" } |
                Copy-Item -Destination $p.ExportDir -Recurse -Force
        }
    }

    # 2. Database (solo se il profilo ne ha uno) e preparazione specifica dell'app.
    if ($p.Database) {
        & (Join-Path $PSScriptRoot "reset-db.ps1") -Server $p.Database.Server -Database $p.Database.Nome `
            -Backup $p.Database.Backup -SeedScript ([string]$p.Database.Seed)
    }
    if ($p.Preparazione -and (Test-Path $p.Preparazione)) { & $p.Preparazione }

    # 3. Istruzioni per l'agente: generali + persona.
    $istruzioni = [IO.File]::ReadAllText((Join-Path $Base "agente\ISTRUZIONI-AGENTE.md"), [Text.Encoding]::UTF8) +
                  "`n`n---`n`n" + $pers.Corpo + "`n"

    # 4. Argomenti del server MCP (gli strumenti per usare l'app e leggere gli export).
    $mcpExe  = Join-Path $Base "bin\mcp\Collaudo.Mcp.exe"
    $mcpArgs = @("--app", $p.AppPath, "--out", $out, "--screenshots", $(if ($inviaImmagini) { "invia" } else { "locale" }))
    if ($p.AppArgs)   { $mcpArgs += @("--app-args", $p.AppArgs) }
    if ($p.ExportDir) { $mcpArgs += @("--files", $p.ExportDir) }
    $mcpArgs += @("--files", $out)

    # 5. Prompt: missione + contesto.
    $note = if ($p.Note) { "`nNote sull'app: $($p.Note)" } else { "" }
    if (-not $inviaImmagini) {
        $motivo = if ($Screenshot -eq "locale") { "MODALITÀ RISERVATA" } else { "MODELLO SENZA VISIONE" }
        $note += @"

${motivo}: non vedi le immagini. Gli screenshot vengono salvati come prova ma non ti vengono mostrati.
Capisci lo schermo con get_tree, find e read_grid; verifica i PDF con read_file (solo testo) e segnala
nel report che l'aspetto grafico va controllato a mano.
"@
    }
    if ($usaClaudeCode) {
        $note += "`nPer scrivere report.md, dati-inseriti.md e diario.md usa lo strumento Write."
    } else {
        $note += @"

Per scrivere file (report.md, dati-inseriti.md, diario.md) usa write_file; per rileggerli usa read_file.
La conversazione viene accorciata durante la sessione: tieni aggiornati dati-inseriti.md e diario.md
e rileggili se perdi il filo.
"@
    }
    $prompt = [IO.File]::ReadAllText($missionePath, [Text.Encoding]::UTF8) + @"


---
App sotto test: $($p.Nome)$note
Il tuo personaggio: $($pers.Nome). Hai a disposizione circa $MaxTurni azioni.
Cartella in cui salvare ed esportare i file: $($p.ExportDir)
Cartella di questa sessione: $out
Scrivi il report in: $out\report.md
Gli screenshot finiscono da soli in: $out\screens
"@
    [IO.File]::WriteAllText((Join-Path $out "prompt.md"), $prompt, $utf8)

    $immaginiTxt = if ($inviaImmagini) { "inviate al modello" } else { "solo in locale" }
    Set-Content -Path (Join-Path $out "sessione.txt") -Encoding UTF8 -Value @(
        "Inizio:    $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')",
        "Profilo:   $Profilo ($($p.Nome))",
        "Missione:  $Missione",
        "Persona:   $($pers.Id) ($($pers.Nome)) - max $MaxTurni turni",
        "Modello:   $Modello ($($m.Nome))",
        "Immagini:  $immaginiTxt"
    )
    $log = Join-Path $out "log-agente.txt"

    # 6. L'agente al lavoro.
    if ($usaClaudeCode) {
        # Claude Code legge da solo il CLAUDE.md della cartella in cui parte.
        [IO.File]::WriteAllText((Join-Path $out "CLAUDE.md"), $istruzioni, $utf8)
        $mcp = @{ mcpServers = @{ collaudo = @{ command = $mcpExe; args = $mcpArgs } } } | ConvertTo-Json -Depth 5
        $mcpPath = Join-Path $out "mcp.json"
        [IO.File]::WriteAllText($mcpPath, $mcp, $utf8)

        # VM usa e getta: permessi saltati, ma niente shell né web. Senza immagini anche niente Read,
        # che manderebbe al modello le pagine dei PDF come immagini.
        $vietati = @("Bash", "WebFetch", "WebSearch")
        if (-not $inviaImmagini) { $vietati += @("Read", "NotebookEdit") }

        Push-Location $out
        try {
            $prompt | claude -p `
                --mcp-config $mcpPath --strict-mcp-config `
                --dangerously-skip-permissions `
                --disallowedTools @vietati `
                --max-turns $MaxTurni `
                --output-format text *> $log
        }
        finally { Pop-Location }
    }
    else {
        # Qualunque altro modello: runner OpenAI-compatibile.
        $istruzioniPath = Join-Path $out "ISTRUZIONI.md"
        [IO.File]::WriteAllText($istruzioniPath, $istruzioni, $utf8)
        $inv = [Globalization.CultureInfo]::InvariantCulture
        $runnerArgs = @(
            "--base-url", $m.BaseUrl,
            "--model", $m.Modello,
            "--prompt-file", (Join-Path $out "prompt.md"),
            "--system", $istruzioniPath,
            "--workdir", $out,
            "--report", (Join-Path $out "report.md"),
            "--max-turns", [string]$MaxTurni,
            "--vision", $(if ($inviaImmagini) { "true" } else { "false" })
        )
        if ($m.ChiaveApiVariabile)    { $runnerArgs += @("--api-key-env", $m.ChiaveApiVariabile) }
        if ($null -ne $m.Temperatura) { $runnerArgs += @("--temperature", ([double]$m.Temperatura).ToString($inv)) }
        if ($m.ContestoCaratteri)     { $runnerArgs += @("--max-chars", [string]$m.ContestoCaratteri) }
        if ($m.MaxTokens)             { $runnerArgs += @("--max-tokens", [string]$m.MaxTokens) }
        if ($m.TimeoutMinuti)         { $runnerArgs += @("--timeout-minutes", [string]$m.TimeoutMinuti) }
        $runnerArgs += "--"
        $runnerArgs += $mcpExe
        $runnerArgs += $mcpArgs

        & (Join-Path $Base "bin\runner\Collaudo.Runner.exe") @runnerArgs *> $log
    }

    # 7. Verifiche indipendenti da quello che ha visto l'agente.
    if ($p.Database -and $p.Database.Verifica) {
        & sqlcmd -S $p.Database.Server -E -d $p.Database.Nome -i $p.Database.Verifica -o (Join-Path $out "integrita-db.txt")
    }
    if ($p.ExportDir -and (Test-Path $p.ExportDir)) {
        $dest = Join-Path $out "file-esportati"
        New-Item -ItemType Directory -Force -Path $dest | Out-Null
        Copy-Item -Path (Join-Path $p.ExportDir "*") -Destination $dest -Recurse -Force -ErrorAction SilentlyContinue
    }
}
catch {
    $_ | Out-String | Set-Content (Join-Path $out "errore-sessione.txt") -Encoding UTF8
}
finally {
    Add-Content -Path (Join-Path $out "sessione.txt") -Value "Fine:      $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding UTF8
    # Chiude l'app se è rimasta aperta e segnala la fine all'host.
    $proc = if ($p.NomeProcesso) { $p.NomeProcesso } else { [IO.Path]::GetFileNameWithoutExtension($p.AppPath) }
    Get-Process -Name $proc -ErrorAction SilentlyContinue | Stop-Process -Force
    Set-Content -Path (Join-Path $reportDir "FATTO.txt") -Value $nomeSessione -Encoding ASCII
}
