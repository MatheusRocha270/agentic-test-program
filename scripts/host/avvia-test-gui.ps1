# Collaudo - finestra di avvio dei test (sull'host, in PowerShell come amministratore).
# Di solito si apre con il collegamento "Collaudo" creato da Installa-Host.ps1.
param(
    [string]$Kit = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
)
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "..\comune.ps1")
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

$config   = Join-Path $Kit "config"
$script   = Join-Path $PSScriptRoot "esegui-test.ps1"
$impPath  = Join-Path $Kit "collaudo-host.json"
$imp      = if (Test-Path $impPath) { Read-Json $impPath } else { [pscustomobject]@{} }
$cartellaReport = if ($imp.Destinazione) { $imp.Destinazione } else { Join-Path $Kit "report" }

# ---------------------------------------------------------------- finestra
$form = New-Object Windows.Forms.Form -Property @{
    Text = "Collaudo - test dei gestionali con AI"; Name = "frmCollaudo"; StartPosition = "CenterScreen"
    FormBorderStyle = "FixedDialog"; MaximizeBox = $false; ClientSize = New-Object Drawing.Size(560, 470)
    Font = New-Object Drawing.Font("Segoe UI", 9)
}
$tip = New-Object Windows.Forms.ToolTip

function Add-Label($testo, $y) {
    $form.Controls.Add((New-Object Windows.Forms.Label -Property @{ Text = $testo; Location = New-Object Drawing.Point(16, ($y + 3)); AutoSize = $true }))
}
function New-Combo($nome, $nomeAccessibile, $y) {
    $c = New-Object Windows.Forms.ComboBox -Property @{
        Name = $nome; AccessibleName = $nomeAccessibile; DropDownStyle = "DropDownList"
        Location = New-Object Drawing.Point(140, $y); Width = 400
    }
    $form.Controls.Add($c)
    $c
}
function New-Nota($nome, $y, $altezza) {
    $l = New-Object Windows.Forms.Label -Property @{
        Name = $nome; Location = New-Object Drawing.Point(140, $y); Size = New-Object Drawing.Size(400, $altezza)
        ForeColor = [Drawing.Color]::DimGray
    }
    $form.Controls.Add($l)
    $l
}

Add-Label "App (profilo)" 16
$cboProfilo = New-Combo "cboProfilo" "Profilo dell'app" 16
Add-Label "Missione" 50
$cboMissione = New-Combo "cboMissione" "Missione" 50
Add-Label "Persona" 84
$cboPersona = New-Combo "cboPersona" "Persona che fa il test" 84
$lblPersona = New-Nota "lblPersona" 110 44
Add-Label "Modello AI" 160
$cboModello = New-Combo "cboModello" "Modello AI" 160
$lblModello = New-Nota "lblModello" 186 44

$chkScreenshot = New-Object Windows.Forms.CheckBox -Property @{
    Name = "chkScreenshot"; Text = "Invia gli screenshot al modello"; Checked = $true
    Location = New-Object Drawing.Point(140, 236); AutoSize = $true
}
$chkRipristino = New-Object Windows.Forms.CheckBox -Property @{
    Name = "chkRipristino"; Text = "Ripristina la VM pulita prima del test (consigliato)"; Checked = $true
    Location = New-Object Drawing.Point(140, 262); AutoSize = $true
}
$tip.SetToolTip($chkRipristino, "Senza ripristino il test parte più in fretta, ma la VM conserva i dati delle sessioni precedenti.")
$form.Controls.AddRange(@($chkScreenshot, $chkRipristino))

Add-Label "Azioni max" 292
$numTurni = New-Object Windows.Forms.NumericUpDown -Property @{
    Name = "numTurni"; AccessibleName = "Numero massimo di azioni"; Location = New-Object Drawing.Point(140, 292)
    Width = 80; Minimum = 10; Maximum = 2000; Increment = 10
}
$form.Controls.Add($numTurni)
$lblTurni = New-Nota "lblTurni" 295 20
$lblTurni.Location = New-Object Drawing.Point(230, 295)
$lblTurni.Size = New-Object Drawing.Size(310, 20)

$lblRiepilogo = New-Nota "lblRiepilogo" 326 80
$lblRiepilogo.ForeColor = [Drawing.Color]::Black

$btnReport = New-Object Windows.Forms.Button -Property @{ Name = "btnReport"; Text = "Cartella report"; Location = New-Object Drawing.Point(16, 420); Size = New-Object Drawing.Size(120, 32) }
$btnAvvia  = New-Object Windows.Forms.Button -Property @{ Name = "btnAvvia"; Text = "Avvia test"; Location = New-Object Drawing.Point(344, 420); Size = New-Object Drawing.Size(96, 32) }
$btnChiudi = New-Object Windows.Forms.Button -Property @{ Name = "btnChiudi"; Text = "Chiudi"; Location = New-Object Drawing.Point(446, 420); Size = New-Object Drawing.Size(94, 32) }
$form.Controls.AddRange(@($btnReport, $btnAvvia, $btnChiudi))

# ---------------------------------------------------------------- dati
$persone = @{}
foreach ($f in Get-Elenco (Join-Path $config "persone") "*.md") {
    $pp = Read-Persona $f.FullName
    $persone[$pp.Id] = $pp
    [void]$cboPersona.Items.Add($pp.Id)
}
foreach ($f in Get-Elenco (Join-Path $config "profili") "*.json")  { [void]$cboProfilo.Items.Add($f.BaseName) }
foreach ($f in Get-Elenco (Join-Path $config "missioni") "*.md")   { [void]$cboMissione.Items.Add($f.BaseName) }
foreach ($f in Get-Elenco (Join-Path $config "modelli") "*.json")  { [void]$cboModello.Items.Add($f.BaseName) }

function Get-Modello { if ($cboModello.SelectedItem) { Read-Json (Join-Path $config "modelli\$($cboModello.SelectedItem).json") } }

function Update-Info {
    # Persona
    $pp = if ($cboPersona.SelectedItem) { $persone[[string]$cboPersona.SelectedItem] } else { $null }
    $lblPersona.Text = if ($pp) { "$($pp.Descrizione)  [costo: $($pp.Costo)]" } else { "" }
    $lblTurni.Text = if ($pp -and $pp.MaxTurni) { "predefinito per questa persona: $($pp.MaxTurni)" } else { "" }

    # Modello
    $m = Get-Modello
    $righe = @()
    if ($m) {
        $chkScreenshot.Enabled = [bool]$m.Immagini
        if (-not $m.Immagini) { $righe += "Non legge immagini: lavora solo sul testo." }
        if ($m.Tipo -eq "claude-code") { $righe += "I dati che l'agente vede vanno ad Anthropic." }
        elseif (Test-EndpointLocale $m.BaseUrl) { $righe += "Modello nella tua rete: nessun dato esce verso servizi esterni." }
        else { $righe += "I dati che l'agente vede vanno a $(([Uri]$m.BaseUrl).Host)." }
        if ($m.Modello -and $m.Modello -like "NOME-DEL-MODELLO*") { $righe += "Attenzione: indica il nome del modello in config\modelli\$($cboModello.SelectedItem).json" }
    }
    $lblModello.Text = $righe -join "  "

    # Riepilogo
    $immagini = if ($chkScreenshot.Enabled -and $chkScreenshot.Checked) { "vede gli screenshot" } else { "non vede immagini (screenshot solo nel report)" }
    $lblRiepilogo.Text = "Il test: $($cboPersona.SelectedItem) prova $($cboProfilo.SelectedItem) seguendo la missione $($cboMissione.SelectedItem), " +
                         "con il modello $($cboModello.SelectedItem), che $immagini. Al massimo $($numTurni.Value) azioni."
}

function Select-Se($combo, $valore) { if ($valore -and $combo.Items.Contains($valore)) { $combo.SelectedItem = $valore } }

# ---------------------------------------------------------------- eventi
$cboProfilo.Add_SelectedIndexChanged({
    try {
        $p = Read-Json (Join-Path $config "profili\$($cboProfilo.SelectedItem).json")
        $chkScreenshot.Checked = $p.Screenshot -ne "locale"
        Select-Se $cboModello $p.Modello
        Select-Se $cboPersona $p.Persona
    } catch { }
    Update-Info
})
$cboPersona.Add_SelectedIndexChanged({
    $pp = $persone[[string]$cboPersona.SelectedItem]
    if ($pp -and $pp.MaxTurni) { $numTurni.Value = [Math]::Min([Math]::Max($pp.MaxTurni, 10), 2000) }
    Update-Info
})
foreach ($c in @($cboMissione, $cboModello)) { $c.Add_SelectedIndexChanged({ Update-Info }) }
$chkScreenshot.Add_CheckedChanged({ Update-Info })
$numTurni.Add_ValueChanged({ Update-Info })

$btnReport.Add_Click({
    New-Item -ItemType Directory -Force -Path $cartellaReport | Out-Null
    Invoke-Item $cartellaReport
})
$btnChiudi.Add_Click({ $form.Close() })
$btnAvvia.Add_Click({
    foreach ($c in @($cboProfilo, $cboMissione, $cboPersona, $cboModello)) {
        if (-not $c.SelectedItem) {
            [Windows.Forms.MessageBox]::Show("Scegli app, missione, persona e modello.", "Collaudo", "OK", "Warning") | Out-Null
            return
        }
    }
    $modo = if ($chkScreenshot.Enabled -and $chkScreenshot.Checked) { "invia" } else { "locale" }
    $argomenti = @(
        "-NoExit", "-ExecutionPolicy", "Bypass", "-File", "`"$script`"",
        "-Profilo", "`"$($cboProfilo.SelectedItem)`"",
        "-Missione", "`"$($cboMissione.SelectedItem)`"",
        "-Persona", "`"$($cboPersona.SelectedItem)`"",
        "-Modello", "`"$($cboModello.SelectedItem)`"",
        "-Screenshot", $modo,
        "-MaxTurni", [string][int]$numTurni.Value
    )
    if (-not $chkRipristino.Checked) { $argomenti += "-SenzaRipristino" }
    # Nuova finestra: chiede le credenziali della VM e mostra l'avanzamento.
    Start-Process powershell.exe -ArgumentList $argomenti
})

$form.AcceptButton = $btnAvvia
$form.CancelButton = $btnChiudi

foreach ($c in @($cboMissione, $cboModello, $cboPersona)) { if ($c.Items.Count -gt 0) { $c.SelectedIndex = 0 } }
Select-Se $cboMissione "01-giro-completo"
if ($cboProfilo.Items.Count -gt 0) { $cboProfilo.SelectedIndex = 0 }
Update-Info

[void]$form.ShowDialog()
