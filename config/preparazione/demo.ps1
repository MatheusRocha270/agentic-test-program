# Preparazione del profilo "demo": riparte da un archivio vuoto a ogni sessione.
# Gli script di preparazione girano nella VM, prima dell'agente, con l'utente di test.
$archivio = Join-Path $env:LOCALAPPDATA "DemoGestionale\archivio.json"
if (Test-Path $archivio) { Remove-Item $archivio -Force }
Write-Host "Archivio di Demo Gestionale azzerato."
