# Funzioni comuni agli script di Collaudo (host e VM). Da includere con:
#   . (Join-Path $PSScriptRoot "..\comune.ps1")

function Read-Json([string]$Path) {
    [IO.File]::ReadAllText($Path, [Text.Encoding]::UTF8) | ConvertFrom-Json
}

# Legge un file persona: intestazione tra due righe "---" (chiave: valore) e corpo Markdown.
function Read-Persona([string]$Path) {
    $testo = [IO.File]::ReadAllText($Path, [Text.Encoding]::UTF8)
    $meta = @{}
    $corpo = $testo
    $m = [regex]::Match($testo, '\A\s*---\r?\n(.*?)\r?\n---\r?\n(.*)\z', [Text.RegularExpressions.RegexOptions]::Singleline)
    if ($m.Success) {
        foreach ($riga in ($m.Groups[1].Value -split "\r?\n")) {
            if ($riga -match '^\s*([\w-]+)\s*:\s*(.*?)\s*$') { $meta[$Matches[1].ToLowerInvariant()] = $Matches[2] }
        }
        $corpo = $m.Groups[2].Value
    }
    $nomeFile = [IO.Path]::GetFileNameWithoutExtension($Path)
    [pscustomobject]@{
        Id          = $nomeFile
        Nome        = if ($meta["nome"]) { $meta["nome"] } else { $nomeFile }
        Descrizione = [string]$meta["descrizione"]
        MaxTurni    = if ($meta["max-turni"] -as [int]) { [int]$meta["max-turni"] } else { 0 }
        Costo       = [string]$meta["costo"]
        Corpo       = $corpo.Trim()
    }
}

# Trova un file di configurazione per nome ("demo") o percorso ("C:\...\demo.json").
function Resolve-Config([string]$Base, [string]$Valore, [string]$Cartella, [string]$Estensione) {
    if (-not $Valore) { return $null }
    if ([IO.Path]::IsPathRooted($Valore) -and (Test-Path $Valore)) { return $Valore }
    $nome = $Valore -replace ([regex]::Escape($Estensione) + '$'), ''
    Join-Path (Join-Path $Base $Cartella) ($nome + $Estensione)
}

# Elenco dei file di una cartella di configurazione, esclusi i modelli che iniziano con "_".
function Get-Elenco([string]$Cartella, [string]$Filtro) {
    if (-not (Test-Path $Cartella)) { return @() }
    Get-ChildItem $Cartella -Filter $Filtro -File |
        Where-Object { -not $_.BaseName.StartsWith("_") } |
        Sort-Object Name
}

# Un endpoint è "locale" se punta a localhost, a un nome senza dominio o a un indirizzo di rete privata.
function Test-EndpointLocale([string]$Url) {
    if (-not $Url) { return $false }
    try { $h = ([Uri]$Url).Host } catch { return $false }
    return $h -eq "localhost" -or $h -notmatch "\." -or $h -match "\.local$" -or
           $h -match "^(127\.|10\.|192\.168\.|172\.(1[6-9]|2[0-9]|3[01])\.)"
}

# Nome adatto a una cartella (lettere, cifre, - e _).
function ConvertTo-NomeCartella([string]$Testo) {
    ($Testo -replace '[^\w\-]+', '-').Trim('-')
}
